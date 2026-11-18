using System.Numerics;
using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine;
using Fretbuzz.Engine.Core;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// The effect chain of each input: add, remove, reorder, bypass, edit parameters, load and save presets.
/// Structural edits rebuild the engine's chain (unchanged blocks keep their state); knob moves and bypass
/// go straight to the running block.
/// </summary>
internal sealed class PedalboardPanel
{
    private readonly IEngine _engine;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly PresetStore _presets = new(PresetStore.DefaultDirectory);
    private int _input;
    private string _presetName = "";
    private string? _message;
    private readonly Func<EngineStatus> _status;
    private readonly Dictionary<ResourceKind, (double At, string[] Files)> _library = [];
    private readonly Dictionary<string, string> _pathEdits = [];
    private float _loadDisplay, _peakDisplay;
    private readonly PluginHost _plugins;
    private readonly NativeHost _native;
    private readonly Dictionary<string, string> _paramFilters = [];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PluginType, EffectInfo> _pluginInfos = new();

    /// <summary>Where amp models and IRs are looked for (scanned recursively).</summary>
    public static string LibraryFolder(ResourceKind kind) => Path.Combine(Settings.ConfigDirectory,
        kind == ResourceKind.NamModel ? "models" : "irs");

    public PedalboardPanel(IEngine engine, Func<Settings> settings, Action<Settings> change, Func<EngineStatus> status, PluginHost plugins,
        NativePluginCatalog catalog)
    {
        _engine = engine;
        _plugins = plugins;
        _native = new NativeHost(engine, catalog, SaveNativeState);
        // A plugin assembly appeared or changed: blocks that were waiting for it can be built now.
        plugins.Library.Reloaded += _ => ApplyAll();
        _settings = settings;
        _change = change;
        _status = status;
        _message = _presets.Refresh();
    }

    private Settings S => _settings();

    /// <summary>Sends every input's chain to the engine (start-up).</summary>
    public void ApplyAll()
    {
        for (var k = 0; k < Fretbuzz.Engine.EngineAbi.MaxInputs; k++) Apply(k, k < S.Inputs.Count ? S.Inputs[k].Effects : new ChainSpec());
    }

    private void Apply(int input, ChainSpec chain)
    {
        // Plugin blocks get their bridge to a host instance; missing plugins are left out of the engine's chain.
        // Native (CLAP/VST3) blocks get their engine instance.
        var errors = new List<string>();
        var engineChain = _plugins.Prepare(input, _native.Prepare(input, chain, errors), errors);
        if (_engine.SetChain(input, engineChain.ToJson()) is { } error) errors.Add(error);
        _plugins.Release();
        _native.Release();
        if (errors.Count > 0) _message = string.Join("; ", errors);
    }

    /// <summary>A block's description: built in, or a loaded plugin's (null: unknown or not installed).</summary>
    private EffectInfo? InfoOf(BlockSpec block)
    {
        if (block.Type != HostBlock.TypeId) return EffectCatalog.Find(block.Type);
        if (block.Plugin is null || _plugins.Library.Find(block.Plugin) is not { } type) return null;
        return _pluginInfos.GetValue(type, static t => new EffectInfo(HostBlock.TypeId, t.Info.Name, t.Info.Category,
            [.. t.Info.Params.Select(p => new ParamInfo(p.Id, p.Name, p.Min, p.Max, p.Default, p.Unit, (ParamCurve)(int)p.Curve, p.Choices))],
            t.Info.MakesStereo));
    }

    /// <summary>Whether the engine's chain contains this block (built-in types, plugins that are running).</summary>
    private bool InEngine(BlockSpec block) => block.Type switch
    {
        HostBlock.TypeId => _plugins.Find(_input, block.Id) is not null,
        NativeHost.TypeId => _native.Find(_input, block.Id) is not null,
        _ => EffectCatalog.Find(block.Type) is not null,
    };

    public NativeHost Native => _native;

    /// <summary>A native plugin's state changed: store it in its block (no rebuild).</summary>
    private void SaveNativeState(int input, string blockId, string state)
    {
        if (input >= S.Inputs.Count) return;
        var chain = Clone(S.Inputs[input].Effects);
        var i = chain.Blocks.FindIndex(b => b.Id == blockId && b.Type == NativeHost.TypeId);
        if (i < 0 || chain.Blocks[i].State == state) return;
        chain.Blocks[i] = chain.Blocks[i] with { State = state };
        _change(S.WithInput(input, S.Inputs[input] with { Chain = chain }));
    }

    private void SetParam(BlockSpec block, int engineIndex, int param, float value)
    {
        if (block.Type == HostBlock.TypeId) _plugins.Find(_input, block.Id)?.SetParam(param, value);
        else _engine.SetBlockParam(_input, engineIndex, param, value);
    }

    /// <summary>Stores a structurally changed chain and rebuilds it in the engine.</summary>
    private void Replace(ChainSpec chain)
    {
        _message = null;
        _change(S.WithInput(_input, S.Inputs[_input] with { Chain = chain }));
        Apply(_input, chain);
    }

    /// <summary>Stores a changed value without rebuilding (the engine got it directly).</summary>
    private void Store(ChainSpec chain) => _change(S.WithInput(_input, S.Inputs[_input] with { Chain = chain }));

    internal static ChainSpec Clone(ChainSpec chain) => new()
    {
        Blocks = [.. chain.Blocks.Select(b => b with { Params = new Dictionary<string, float>(b.Params) })],
    };

    /// <summary>The block's index in the engine's chain, which skips unknown types and missing plugins.</summary>
    private int EngineIndex(ChainSpec chain, int index) => chain.Blocks.Take(index).Count(InEngine);

    private static string NewId(ChainSpec chain, string type)
    {
        for (var n = 1; ; n++)
        {
            var id = $"{type}{n}";
            if (chain.Blocks.All(b => b.Id != id)) return id;
        }
    }

    public void Draw()
    {
        _input = Math.Clamp(_input, 0, S.Inputs.Count - 1);
        if (S.Inputs.Count > 1)
        {
            ImGui.SetNextItemWidth(160);
            if (ImGui.BeginCombo("Input", $"Input {_input + 1}"))
            {
                for (var k = 0; k < S.Inputs.Count; k++)
                    if (ImGui.Selectable($"Input {k + 1}", k == _input)) _input = k;
                ImGui.EndCombo();
            }
        }

        var chain = S.Inputs[_input].Effects;
        DrawLoad(chain);
        DrawPresets(chain);
        if (_message is not null) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), _message);

        ImGui.SeparatorText("Chain");
        if (chain.Blocks.Count == 0) ImGui.TextDisabled("Empty: the input passes through unchanged. Add an effect below.");
        for (var i = 0; i < chain.Blocks.Count; i++)
        {
            ImGui.PushID(chain.Blocks[i].Id + "#" + i);
            var done = DrawBlock(chain, i);
            ImGui.PopID();
            if (done) break; // the chain changed structurally; draw the new one next frame
        }

        ImGui.Spacing();
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("##add", "Add effect..."))
        {
            foreach (var group in EffectCatalog.All.GroupBy(e => e.Category))
            {
                ImGui.SeparatorText(group.Key);
                foreach (var info in group)
                    if (ImGui.Selectable(info.Name))
                    {
                        var next = Clone(chain);
                        next.Blocks.Add(new BlockSpec { Id = NewId(chain, info.Type), Type = info.Type });
                        Replace(next);
                    }
            }
            var plugins = _plugins.Library.Types.ToList();
            ImGui.SeparatorText("Plugins");
            if (plugins.Count == 0) ImGui.TextDisabled("None installed (see Open plugins folder)");
            foreach (var type in plugins)
                if (ImGui.Selectable($"{type.Info.Name}  ({type.Assembly})"))
                {
                    var next = Clone(chain);
                    next.Blocks.Add(new BlockSpec { Id = NewId(chain, type.Info.Id), Type = HostBlock.TypeId, Plugin = type.Key });
                    Replace(next);
                }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.Button("Open plugins folder")) _message = Shell.OpenFolder(_plugins.Library.Folder);
        DrawNativeAdd(chain);
        foreach (var (file, error) in _plugins.Library.Errors)
            ImGui.TextColored(new Vector4(1, 0.5f, 0.3f, 1), $"{Path.GetFileName(file)}: {error}");
        foreach (var error in _plugins.ReloadErrors) ImGui.TextColored(new Vector4(1, 0.5f, 0.3f, 1), error);
        if (_plugins.Instances.Any(i => i.Mode == BridgeMode.Isolated) && _plugins.RealtimeNote is { } note)
            ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), $"The plugin thread runs without real-time priority ({note}): isolated plugins may be late more often.");
    }

    /// <summary>Returns true when the chain was changed structurally.</summary>
    private bool DrawBlock(ChainSpec chain, int index)
    {
        var block = chain.Blocks[index];
        if (block.Type == NativeHost.TypeId) return DrawNativeBlock(chain, index);
        var info = InfoOf(block);
        if (info is null)
        {
            ImGui.TextDisabled(block.Type == HostBlock.TypeId
                ? $"Plugin \"{block.Plugin}\" isn't installed (the block is skipped)"
                : $"Unknown effect \"{block.Type}\" (ignored)");
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove")) { var n = Clone(chain); n.Blocks.RemoveAt(index); Replace(n); return true; }
            return false;
        }

        if (DrawHeader(chain, index, info.Name, out var open)) return true;
        var enabled = block.Enabled;
        if (!open) return false;

        ImGui.Indent();
        if (info.Resource != ResourceKind.None && DrawResource(chain, index, info.Resource)) { ImGui.Unindent(); return true; }
        if (block.Type == HostBlock.TypeId) DrawPluginStatus(chain, index);
        if (!enabled) ImGui.BeginDisabled();
        for (var p = 0; p < info.Params.Length; p++)
        {
            var param = info.Params[p];
            var value = block.Params.TryGetValue(param.Id, out var v) ? param.Clamp(v) : param.Default;
            if (!DrawParam(param, ref value)) continue;
            SetParam(block, EngineIndex(chain, index), p, value);
            var next = Clone(chain);
            next.Blocks[index].Params[param.Id] = value;
            Store(next);
        }
        if (!enabled) ImGui.EndDisabled();
        if (ImGui.SmallButton("Defaults"))
        {
            var next = Clone(chain);
            next.Blocks[index].Params.Clear();
            for (var p = 0; p < info.Params.Length; p++) SetParam(block, EngineIndex(chain, index), p, info.Params[p].Default);
            Store(next);
        }
        ImGui.Unindent();
        return false;
    }

    /// <summary>A block's header: bypass, title, move, remove. Returns true when the chain changed structurally.</summary>
    private bool DrawHeader(ChainSpec chain, int index, string title, out bool open)
    {
        var block = chain.Blocks[index];
        var enabled = block.Enabled;
        if (ImGui.Checkbox("##on", ref enabled))
        {
            _engine.SetBlockEnabled(_input, EngineIndex(chain, index), enabled);
            var next = Clone(chain);
            next.Blocks[index] = next.Blocks[index] with { Enabled = enabled };
            Store(next);
        }
        ImGui.SameLine();
        open = ImGui.CollapsingHeader($"{index + 1}. {title}###header", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.AllowOverlap);
        var right = ImGui.GetCursorScreenPos().X - ImGui.GetWindowPos().X + ImGui.GetContentRegionAvail().X; // the content region's right edge (window-local)
        ImGui.SameLine(right - 90);
        if (ImGui.ArrowButton("up", ImGuiDir.Up) && index > 0) { Move(chain, index, index - 1); return true; }
        ImGui.SameLine();
        if (ImGui.ArrowButton("down", ImGuiDir.Down) && index < chain.Blocks.Count - 1) { Move(chain, index, index + 1); return true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("X")) { var n = Clone(chain); n.Blocks.RemoveAt(index); Replace(n); return true; }
        return false;
    }

    private void Move(ChainSpec chain, int from, int to)
    {
        var next = Clone(chain);
        var block = next.Blocks[from];
        next.Blocks.RemoveAt(from);
        next.Blocks.Insert(to, block);
        Replace(next);
    }

    private static bool DrawParam(ParamInfo param, ref float value)
    {
        ImGui.SetNextItemWidth(260);
        switch (param.Curve)
        {
            case ParamCurve.Toggle:
            {
                var on = value >= 0.5f;
                if (!ImGui.Checkbox(param.Name, ref on)) return false;
                value = on ? 1 : 0;
                return true;
            }
            case ParamCurve.Choice:
            {
                var current = (int)MathF.Round(value);
                var changed = false;
                if (ImGui.BeginCombo(param.Name, param.Choices![Math.Clamp(current, 0, param.Choices.Length - 1)]))
                {
                    for (var c = 0; c < param.Choices.Length; c++)
                        if (ImGui.Selectable(param.Choices[c], c == current)) { value = c; changed = true; }
                    ImGui.EndCombo();
                }
                return changed;
            }
            default:
            {
                var format = (param.Max - param.Min) >= 100 ? "%.0f" : (param.Max - param.Min) >= 10 ? "%.1f" : "%.2f";
                if (param.Unit.Length > 0) format += param.Unit == "%" ? " %%" : " " + param.Unit;
                var flags = param.Curve == ParamCurve.Log ? ImGuiSliderFlags.Logarithmic : ImGuiSliderFlags.None;
                return ImGui.SliderFloat(param.Name, ref value, param.Min, param.Max, format, flags | ImGuiSliderFlags.AlwaysClamp);
            }
        }
    }

    private void DrawPresets(ChainSpec chain)
    {
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("Preset", "Load preset..."))
        {
            ImGui.SeparatorText("Factory");
            foreach (var preset in PresetStore.Factory)
                if (ImGui.Selectable(preset.Name)) Load(preset);
            if (_presets.User.Count > 0)
            {
                ImGui.SeparatorText("Yours");
                foreach (var preset in _presets.User)
                    if (ImGui.Selectable(preset.Name)) Load(preset);
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(160);
        ImGui.InputTextWithHint("##name", "preset name", ref _presetName, 64);
        ImGui.SameLine();
        var name = _presetName.Trim();
        if (name.Length == 0) ImGui.BeginDisabled();
        if (ImGui.Button("Save"))
        {
            try
            {
                _native.FlushStates(); // the newest plugin states into the chain
                _presets.Save(new Preset(name, Clone(S.Inputs[_input].Effects)));
                _message = $"Saved \"{name}\".";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _message = $"Could not save: {e.Message}"; }
        }
        var exists = _presets.User.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        ImGui.SameLine();
        if (!exists && name.Length > 0) ImGui.BeginDisabled();
        if (ImGui.Button("Delete"))
        {
            try
            {
                _presets.Delete(name);
                _message = $"Deleted \"{name}\".";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _message = $"Could not delete: {e.Message}"; }
        }
        if (!exists && name.Length > 0) ImGui.EndDisabled();
        if (name.Length == 0) ImGui.EndDisabled();
    }

    private void Load(Preset preset)
    {
        _presetName = preset.Name;
        Replace(Clone(preset.Chain));
        _message = $"Loaded \"{preset.Name}\".";
    }

    /// <summary>DSP load: callback time against the cycle, smoothed for display.</summary>
    private void DrawLoad(ChainSpec chain)
    {
        var s = _status();
        if (s.State != (int)EngineState.Running || s.Frames <= 0 || s.SampleRate <= 0)
        {
            ImGui.TextDisabled("DSP load: engine stopped");
            return;
        }
        var periodUs = s.Frames * 1e6f / s.SampleRate;
        var load = s.CallbackP99Us / periodUs;
        var peak = s.CallbackMaxUs / periodUs;
        _loadDisplay += 0.1f * (load - _loadDisplay);
        _peakDisplay = Math.Max(peak, _peakDisplay * 0.995f);
        var color = _peakDisplay > 0.7f ? new Vector4(1, 0.4f, 0.3f, 1) : _peakDisplay > 0.5f ? new Vector4(1, 0.75f, 0.3f, 1) : new Vector4(0.45f, 0.8f, 0.5f, 1);
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, color);
        ImGui.ProgressBar(Math.Clamp(_loadDisplay, 0, 1), new Vector2(220, 0), $"DSP {_loadDisplay * 100:F0} %");
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextDisabled($"peak {_peakDisplay * 100:F0} %% of a {periodUs / 1000:F2} ms cycle"); // printf-formatted: %% is a literal %
        if (s.SampleRate != 48000 && chain.Blocks.Any(b => b.Type == "amp"))
            ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), $"The device runs at {s.SampleRate} Hz; amp models are trained at 48 kHz and will sound slightly off.");
    }

    /// <summary>The file picker of an amp/cab block. Returns true when the chain changed.</summary>
    private bool DrawResource(ChainSpec chain, int index, ResourceKind kind)
    {
        var block = chain.Blocks[index];
        var extension = kind == ResourceKind.NamModel ? ".nam" : ".wav";
        var folder = LibraryFolder(kind);
        var current = block.Resource;
        string? chosen = null;

        ImGui.SetNextItemWidth(260);
        if (ImGui.BeginCombo(kind == ResourceKind.NamModel ? "Model" : "IR", current is null ? "(none)" : Path.GetFileNameWithoutExtension(current)))
        {
            var files = Library(kind, folder, extension);
            if (files.Length == 0) ImGui.TextDisabled($"No {extension} files in {folder}");
            foreach (var file in files)
                if (ImGui.Selectable(Path.GetRelativePath(folder, file), file == current)) chosen = file;
            if (current is not null && ImGui.Selectable("(none)")) chosen = "";
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Open folder")) _message = Shell.OpenFolder(folder);

        // Any other path: type or paste it, Enter to load.
        var key = block.Id + "#" + index;
        var edit = _pathEdits.TryGetValue(key, out var e2) ? e2 : current ?? "";
        ImGui.SetNextItemWidth(420);
        if (ImGui.InputTextWithHint("##path", $"or a path to a {extension} file", ref edit, 1024, ImGuiInputTextFlags.EnterReturnsTrue))
            chosen = edit.Trim().Trim('"');
        _pathEdits[key] = edit;

        if (chosen is null || chosen == (current ?? "")) return false;
        _pathEdits.Remove(key);
        var next = Clone(chain);
        next.Blocks[index] = next.Blocks[index] with { Resource = chosen.Length == 0 ? null : Path.GetFullPath(chosen) };
        Replace(next);
        return true;
    }

    private string[] Library(ResourceKind kind, string folder, string extension)
    {
        var now = Environment.TickCount64 / 1000.0;
        if (_library.TryGetValue(kind, out var cached) && now - cached.At < 2) return cached.Files;
        string[] files;
        try
        {
            files = Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*" + extension, SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { files = []; }
        _library[kind] = (now, files);
        return files;
    }

    private static readonly string[] ModeNames = ["Isolated (+1 buffer, safe)", "Inline (no added latency)"];

    /// <summary>A plugin block's mode switch, health and fault.</summary>
    private void DrawPluginStatus(ChainSpec chain, int index)
    {
        var block = chain.Blocks[index];
        if (_plugins.Find(_input, block.Id) is not { } instance) return;
        ImGui.SetNextItemWidth(260);
        var mode = (int)instance.Mode;
        if (ImGui.Combo("Runs", ref mode, ModeNames, ModeNames.Length))
        {
            instance.Mode = (BridgeMode)mode; // the engine follows at its next block
            var next = Clone(chain);
            next.Blocks[index] = next.Blocks[index] with { Inline = mode == (int)BridgeMode.Inline ? true : null };
            Store(next);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Isolated: the plugin runs on its own thread, one buffer later; the app's garbage collection can't glitch the audio.\n" +
                             "Inline: no added latency, but a garbage collection in the app can cause a click.");
        var s = _status();
        var latency = instance.LatencyFrames > 0 && s.SampleRate > 0 ? $"+{instance.LatencyFrames * 1000.0 / s.SampleRate:F2} ms · " : "";
        ImGui.TextDisabled($"{latency}{instance.AverageMicros:F0} µs avg, {instance.MaxMicros:F0} µs max per block · {instance.Misses} late");
        if (instance.AllocatedBytes > 0)
            ImGui.TextColored(new Vector4(1, 0.6f, 0.2f, 1), $"Allocated {instance.AllocatedBytes:N0} bytes while processing (should be 0: it can cause glitches).");
        if (instance.Fault is { } fault)
        {
            ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), $"Stopped: {fault}");
            ImGui.SameLine();
            if (ImGui.SmallButton("Restart")) _message = _plugins.Restart(instance);
        }
    }

    // ---------------- native (CLAP/VST3) plugins ----------------

    private string _nativeFilter = "";

    private void DrawNativeAdd(ChainSpec chain)
    {
        var catalog = _native.Catalog;
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("##addnative", "Add CLAP/VST3..."))
        {
            ImGui.SetNextItemWidth(200);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            ImGui.InputTextWithHint("##filter", "search", ref _nativeFilter, 64);
            var effects = catalog.Plugins.Where(p => p.IsEffect && (_nativeFilter.Length == 0
                || p.Name.Contains(_nativeFilter, StringComparison.OrdinalIgnoreCase) || p.Vendor.Contains(_nativeFilter, StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var group in effects.GroupBy(p => p.Format).OrderBy(g => g.Key))
            {
                ImGui.SeparatorText(group.Key.ToUpperInvariant());
                foreach (var p in group)
                    if (ImGui.Selectable($"{p.Name}  ({p.Vendor})##{p.Key}"))
                    {
                        var next = Clone(chain);
                        next.Blocks.Add(new BlockSpec { Id = NewId(chain, "native"), Type = NativeHost.TypeId, Plugin = p.Key, Resource = p.Path });
                        Replace(next);
                    }
            }
            if (effects.Count == 0) ImGui.TextDisabled(catalog.Scanning ? "Scanning..." : "No CLAP or VST3 effects found");
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (catalog.Scanning)
        {
            var (done, total) = catalog.Progress;
            ImGui.TextDisabled($"Scanning plugins {done}/{total}...");
        }
        else if (ImGui.Button("Rescan")) catalog.Rescan(full: ImGui.GetIO().KeyShift);
        if (ImGui.IsItemHovered() && !catalog.Scanning)
            ImGui.SetTooltip("Looks for new and changed CLAP/VST3 plugins in the standard folders (Shift: scan everything again).");
        var errors = catalog.Errors;
        if (errors.Count > 0 && ImGui.TreeNode($"{errors.Count} plugin file(s) couldn't be loaded###scanerrors"))
        {
            foreach (var (path, error) in errors) ImGui.TextColored(new Vector4(1, 0.5f, 0.3f, 1), $"{Path.GetFileName(path)}: {error}");
            ImGui.TreePop();
        }
        foreach (var line in _native.Log) ImGui.TextDisabled(line);
    }

    private bool DrawNativeBlock(ChainSpec chain, int index)
    {
        var block = chain.Blocks[index];
        var instance = _native.Find(_input, block.Id);
        var entry = _native.Catalog.Find(block.Plugin ?? "");
        var title = instance?.Name ?? entry?.Name ?? block.Plugin ?? "Plugin";
        var format = (block.Plugin ?? "").Split(':')[0].ToUpperInvariant();
        if (DrawHeader(chain, index, $"{title}  [{format}]", out var open)) return true;
        if (!open) return false;
        ImGui.Indent();
        if (instance is null)
        {
            ImGui.TextColored(new Vector4(1, 0.6f, 0.3f, 1), entry is null && _native.Catalog.Scanning
                ? "Waiting for the plugin scan..." : $"\"{block.Plugin}\" isn't installed or failed to load (the block is skipped).");
            ImGui.Unindent();
            return false;
        }
        if (instance.HasGui)
        {
            if (ImGui.Button(instance.GuiOpen ? "Close editor" : "Open editor"))
            {
                if (instance.GuiOpen) _native.CloseEditor(instance);
                else _message = _native.OpenEditor(instance);
            }
            ImGui.SameLine();
        }
        var s = _status();
        var latency = instance.Latency > 0 && s.SampleRate > 0 ? $" · adds {instance.Latency * 1000.0 / s.SampleRate:F2} ms" : "";
        ImGui.TextDisabled($"{instance.Vendor}{latency}");
        if (instance.Fault is { } fault) ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), $"Stopped: {fault}");

        var visible = instance.Params.Where(p => !p.Hidden).ToList();
        if (visible.Count > 16)
        {
            var filter = _paramFilters.GetValueOrDefault(block.Id ?? "", "");
            ImGui.SetNextItemWidth(260);
            if (ImGui.InputTextWithHint("##pfilter", $"search {visible.Count} parameters", ref filter, 64)) _paramFilters[block.Id ?? ""] = filter;
            visible = [.. visible.Where(p => filter.Length == 0 || p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).Take(40)];
        }
        if (!block.Enabled) ImGui.BeginDisabled();
        foreach (var p in visible)
        {
            ImGui.PushID(p.Index);
            DrawNativeParam(instance, p);
            ImGui.PopID();
        }
        if (!block.Enabled) ImGui.EndDisabled();
        if (ImGui.SmallButton("Defaults"))
            foreach (var p in instance.Params.Where(p => !p.ReadOnly && !p.Hidden)) _native.SetParam(instance, p.Index, p.Default);
        ImGui.Unindent();
        return false;
    }

    private void DrawNativeParam(NativeInstance instance, NativeParamInfo p)
    {
        var value = _native.GetParam(instance, p.Index);
        var text = _native.ParamText(instance, p.Index, value);
        if (p.ReadOnly)
        {
            ImGui.TextDisabled($"{p.Name}: {text}");
            return;
        }
        ImGui.SetNextItemWidth(260);
        var steps = p.Stepped ? (int)Math.Round(p.Max - p.Min) : p.Steps;
        if (steps is > 0 and <= 32)
        {
            if (ImGui.BeginCombo(p.Name, text))
            {
                for (var k = 0; k <= steps; k++)
                {
                    var v = p.Min + k * (p.Max - p.Min) / steps;
                    if (ImGui.Selectable(_native.ParamText(instance, p.Index, v), Math.Abs(v - value) < 1e-9)) _native.SetParam(instance, p.Index, v);
                }
                ImGui.EndCombo();
            }
            return;
        }
        var f = (float)value;
        if (ImGui.SliderFloat(p.Name, ref f, (float)p.Min, (float)p.Max, text.Replace("%", "%%"), ImGuiSliderFlags.AlwaysClamp))
            _native.SetParam(instance, p.Index, f);
    }
}
