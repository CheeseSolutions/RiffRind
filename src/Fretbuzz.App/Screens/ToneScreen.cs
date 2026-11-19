using Fretbuzz.AppCore;
using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The player's tone: the chain of effects on the left, the selected block's controls on the right, presets below
/// the chain. Confirm on a block moves into its controls, Back returns to the chain. Plucked strings press no
/// buttons here: the guitar is for hearing the tone.
/// </summary>
internal sealed class ToneScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly string[] PluginModes = ["Own thread (+1 buffer, safe)", "In the audio callback (no delay)"];

    private readonly ShellContext _shell;
    private readonly ToneEditor _edit;
    private readonly TextBuffer _presetName = new(64), _paramFilter = new(64);
    private readonly string[] _players;
    private readonly string _openEditor, _closeEditor;

    private ChainSpec? _chainSeen;
    private string[] _titles = [], _resources = [];
    private float _retitle;
    private int _selected;
    private uint _listId;
    private float _load, _peak;
    private string _nameSeen = "\0";
    private IReadOnlyList<Preset>? _userSeen;
    private bool _nameIsUsers;

    // The selected CLAP/VST3 block's parameters as they show.
    private NativeInstance? _nativeSeen;
    private NativeParamInfo[]? _paramsSeen;
    private string _paramFilterSeen = "\0";
    private readonly List<NativeParamInfo> _nativeShown = [];
    private readonly Dictionary<int, string[]> _nativeChoices = [];
    private double[] _nativeValues = [];
    private string?[] _nativeTexts = [];
    private int _nativeVisible;

    public ToneScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        _edit = new ToneEditor(app.Settings, app.Tones, app.Engine.Engine, app.Paths) { Player = app.Settings.ActivePlayer };
        _players = [.. Enumerable.Range(1, EngineAbi.MaxInputs).Select(k => $"{shell.T("tone.input")} {k}")];
        _openEditor = $"{shell.T("tone.editor.open")}##editor";
        _closeEditor = $"{shell.T("tone.editor.close")}##editor";
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true; // the guitar is being played here, not used as a controller
        var players = App.Settings.Players.Count;
        _edit.Player = Math.Clamp(_edit.Player, 0, players - 1);
        var chain = _edit.Chain;
        if (!ReferenceEquals(chain, _chainSeen) || (_retitle += _shell.Dt) > 1) Retitle(chain);
        var count = chain.Blocks.Count;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, count - 1));

        var content = ui.Content.Inset(24, 20);
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.34f, 300, 440));
        var theme = ui.Theme;
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(T("tone.title"), TextStyle.Title);
        DrawLoad(ui);
        if (players > 1)
        {
            var player = _edit.Player;
            if (ui.Choice(T("tone.player"), ref player, new ArraySegment<string>(_players, 0, players))) _edit.Player = player;
        }
        var below = 4 * (theme.RowHeight + theme.Gap) + theme.SmallSize * 1.4f + theme.Gap;
        _listId = ui.Id("blocks");
        var activated = -1;
        if (count == 0)
        {
            ui.Label(T("tone.empty"), TextStyle.Small, dim: true);
            ui.Space(Math.Max(0, ui.Remaining - below));
            ui.FocusByDefault();
        }
        else
        {
            ui.FocusByDefault();
            var range = ui.BeginList("blocks", count, ref _selected, Math.Max(theme.RowHeight * 2, ui.Remaining - below));
            for (var i = range.First; i < range.End; i++)
            {
                if (ui.ListRow(i, out var row)) activated = i;
                var on = chain.Blocks[i].Enabled;
                ui.TextIn(new RectF(row.X, row.Y, row.W - 40, row.H), _titles[i], on ? theme.Text : theme.TextDisabled);
                if (!on) ui.TextIn(new RectF(row.Right - 40, row.Y, 40, row.H), ui.Strings["ui.off"], theme.TextDisabled, TextStyle.Small, Align.Right);
            }
            ui.EndList();
        }
        if (ui.Button(T("tone.add"))) OpenAdd();
        if (ui.Button(T("tone.preset.load"))) OpenPresets();
        ui.TextField(T("tone.preset.name"), _presetName);
        CheckName();
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(_presetName.Length == 0);
        if (ui.Button(T("tone.preset.save"))) _edit.Save(_presetName.ToString());
        ui.EndDisabled();
        ui.BeginDisabled(!_nameIsUsers);
        if (ui.Button(T("tone.preset.delete"))) _edit.Delete(_presetName.ToString());
        ui.EndDisabled();
        ui.EndRow();
        if (App.Tones.Message is { } message) ui.TextIn(ui.Reserve(theme.SmallSize * 1.4f), message, theme.Warn, TextStyle.Small);
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext(); // into the block's controls

        ui.BeginPanel(new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        if (count == 0) ui.Label(T("tone.empty.hint"), dim: true);
        else
        {
            ui.Label(_titles[_selected], TextStyle.Heading);
            ui.BeginScroll("block", ui.Remaining);
            ui.PushId(chain.Blocks[_selected].Id);
            DrawBlock(ui, chain, _selected);
            ui.PopId();
            ui.EndScroll();
        }
        var inBlock = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inBlock && count > 0) ui.Focus = _listId; // back from the controls to the chain
        else _shell.Screens.Pop();
    }

    /// <summary>The texts that only change with the chain (and, for plugins, once they have loaded).</summary>
    private void Retitle(ChainSpec chain)
    {
        _chainSeen = chain;
        _retitle = 0;
        var n = chain.Blocks.Count;
        if (_titles.Length != n) { _titles = new string[n]; _resources = new string[n]; }
        for (var i = 0; i < n; i++)
        {
            var block = chain.Blocks[i];
            var title = $"{i + 1}. {_edit.TitleOf(block)}";
            if (_titles[i] != title) _titles[i] = title;
            var kind = _edit.InfoOf(block)?.Resource ?? ResourceKind.None;
            var resource = kind == ResourceKind.None ? ""
                : $"{T(kind == ResourceKind.NamModel ? "tone.model" : "tone.ir")}: {(block.Resource is null ? T("tone.none") : Path.GetFileNameWithoutExtension(block.Resource))}##file";
            if (_resources[i] != resource) _resources[i] = resource;
        }
    }

    private void CheckName()
    {
        var user = App.Tones.Presets.User;
        if (ReferenceEquals(user, _userSeen) && _presetName.Span.SequenceEqual(_nameSeen)) return;
        _userSeen = user;
        _nameSeen = _presetName.ToString();
        _nameIsUsers = _nameSeen.Trim().Length > 0 && _edit.HasUserPreset(_nameSeen);
    }

    /// <summary>DSP load: the audio callback's time against the cycle, with the worst case as a mark.</summary>
    private void DrawLoad(Ui.Ui ui)
    {
        ref readonly var s = ref App.Engine.Status;
        if (!App.Engine.IsRunning || s.Frames <= 0 || s.SampleRate <= 0)
        {
            ui.Label(T("tone.dsp.off"), TextStyle.Small, dim: true);
            return;
        }
        var period = s.Frames * 1e6f / s.SampleRate;
        _load += 0.1f * (s.CallbackP99Us / period - _load);
        _peak = Math.Max(s.CallbackMaxUs / period, _peak * 0.995f);
        ui.Meter(T("tone.dsp"), _load, warn: 0.5f, bad: 0.7f, hold: _peak);
    }

    // ---- The selected block --------------------------------------------------------------------------------------

    private void DrawBlock(Ui.Ui ui, ChainSpec chain, int index)
    {
        var block = chain.Blocks[index];
        var count = chain.Blocks.Count;
        var on = block.Enabled;
        if (ui.Toggle(T("tone.block.on"), ref on)) _edit.SetEnabled(index, on);
        var moved = false;
        ui.BeginRow([0, 0, 0]);
        ui.BeginDisabled(index == 0);
        if (ui.Button(T("tone.block.up"))) { _selected = _edit.Move(index, index - 1); moved = true; }
        ui.EndDisabled();
        ui.BeginDisabled(index == count - 1);
        if (!moved && ui.Button(T("tone.block.down"))) { _selected = _edit.Move(index, index + 1); moved = true; }
        ui.EndDisabled();
        if (!moved && ui.Button(T("tone.block.remove")))
        {
            _edit.Remove(index);
            moved = true;
            ui.Focus = _listId;
        }
        ui.EndRow();
        if (moved) return; // the chain is another one now: its controls come next frame

        if (block.Type == BlockTypes.Native)
        {
            DrawNative(ui, block, index);
            return;
        }
        if (_edit.InfoOf(block) is not { } info)
        {
            ui.Label(T(block.Type == BlockTypes.Plugin ? "tone.plugin.missing" : "tone.block.unknown"), dim: true);
            return;
        }
        if (info.Resource != ResourceKind.None)
        {
            ui.BeginRow([0, 180]);
            if (ui.Button(_resources[index])) OpenFiles(index, info.Resource, block.Resource);
            if (ui.Button(T("tone.folder"))) App.Tones.Message = Shell.OpenFolder(_edit.Folder(info.Resource));
            ui.EndRow();
            ref readonly var s = ref App.Engine.Status;
            if (info.Resource == ResourceKind.NamModel && App.Engine.IsRunning && s.SampleRate != 48000) ui.Label(T("tone.rate"), TextStyle.Small, dim: true);
        }
        if (block.Type == BlockTypes.Plugin) DrawPlugin(ui, block, index);
        ui.BeginDisabled(!block.Enabled);
        for (var p = 0; p < info.Params.Length; p++)
        {
            ui.PushId(p);
            DrawParam(ui, block, index, p, info.Params[p]);
            ui.PopId();
        }
        ui.EndDisabled();
        if (info.Params.Length > 0 && ui.Button(T("tone.block.defaults"))) _edit.ResetParams(index);
    }

    private void DrawParam(Ui.Ui ui, BlockSpec block, int index, int p, ParamInfo param)
    {
        var value = ToneEditor.Value(block, param);
        switch (param.Curve)
        {
            case ParamCurve.Toggle:
                var on = value >= 0.5f;
                if (ui.Toggle(param.Name, ref on)) _edit.SetParam(index, p, on ? 1 : 0);
                return;
            case ParamCurve.Choice when param.Choices is { Length: > 0 } choices:
                var choice = Math.Clamp((int)MathF.Round(value), 0, choices.Length - 1);
                if (ui.Choice(param.Name, ref choice, choices)) _edit.SetParam(index, p, choice);
                return;
        }
        // A slider over 0..1, so a logarithmic parameter (a frequency, a time) moves evenly.
        var range = param.Max - param.Min;
        if (range <= 0) return;
        var log = param.Curve == ParamCurve.Log && param.Min > 0;
        var t = log ? MathF.Log(value / param.Min) / MathF.Log(param.Max / param.Min) : (value - param.Min) / range;
        Span<char> text = stackalloc char[48];
        value.TryFormat(text, out var n, range >= 100 ? "0" : range >= 10 ? "0.0" : "0.00", System.Globalization.CultureInfo.InvariantCulture);
        if (param.Unit.Length > 0 && n + 1 + param.Unit.Length <= text.Length)
        {
            text[n++] = ' ';
            param.Unit.CopyTo(text[n..]);
            n += param.Unit.Length;
        }
        if (!ui.Slider(param.Name, ref t, 0, 1, 0.001f, 0.02f, text[..n])) return;
        _edit.SetParam(index, p, param.Clamp(log ? param.Min * MathF.Pow(param.Max / param.Min, t) : param.Min + t * range));
    }

    /// <summary>A C# plugin block: how it runs, how long it takes, and its fault if it stopped.</summary>
    private void DrawPlugin(Ui.Ui ui, BlockSpec block, int index)
    {
        if (_edit.PluginOf(block) is not { } instance) return;
        var mode = (int)instance.Mode;
        if (ui.Choice(T("tone.plugin.runs"), ref mode, PluginModes)) _edit.SetPluginMode(index, (BridgeMode)mode);
        Span<char> text = stackalloc char[96];
        text.TryWrite($"{instance.AverageMicros:0} µs avg, {instance.MaxMicros:0} µs max · {instance.Misses} late", out var n);
        ui.Label(text[..n], TextStyle.Small, dim: true);
        if (instance.AllocatedBytes > 0) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), T("tone.plugin.allocates"), ui.Theme.Warn, TextStyle.Small);
        if (instance.Fault is not { } fault) return;
        ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), fault, ui.Theme.Bad, TextStyle.Small);
        if (ui.Button(T("tone.plugin.restart"))) App.Tones.Message = App.Tones.Chains.Plugins.Restart(instance);
    }

    /// <summary>A CLAP/VST3 block: its own editor window and its parameters.</summary>
    private void DrawNative(Ui.Ui ui, BlockSpec block, int index)
    {
        var native = App.Tones.Chains.Native;
        if (_edit.NativeOf(block) is not { } instance)
        {
            ui.Label(T(native.Catalog.Scanning ? "tone.native.scanning" : "tone.plugin.missing"), dim: true);
            return;
        }
        if (instance.HasGui && ui.Button(instance.GuiOpen ? _closeEditor : _openEditor))
        {
            if (instance.GuiOpen) native.CloseEditor(instance);
            else App.Tones.Message = native.OpenEditor(instance);
        }
        ui.Label(instance.Vendor, TextStyle.Small, dim: true);
        if (instance.Fault is { } fault) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), fault, ui.Theme.Bad, TextStyle.Small);

        if (_nativeVisible > 16 && ReferenceEquals(instance, _nativeSeen)) ui.TextField(T("songs.search"), _paramFilter);
        RefreshNative(instance);
        ui.BeginDisabled(!block.Enabled);
        for (var k = 0; k < _nativeShown.Count; k++)
        {
            ui.PushId(_nativeShown[k].Index);
            DrawNativeParam(ui, native, instance, k);
            ui.PopId();
        }
        ui.EndDisabled();
        if (_nativeShown.Count > 0 && ui.Button(T("tone.block.defaults"))) _edit.ResetParams(index);
    }

    private void RefreshNative(NativeInstance instance)
    {
        var filterSame = _paramFilter.Span.SequenceEqual(_paramFilterSeen);
        if (ReferenceEquals(instance, _nativeSeen) && ReferenceEquals(instance.Params, _paramsSeen) && filterSame) return;
        if (!ReferenceEquals(instance, _nativeSeen)) _paramFilter.Set("");
        _nativeSeen = instance;
        _paramsSeen = instance.Params;
        _paramFilterSeen = _paramFilter.ToString();
        _nativeChoices.Clear();
        _nativeShown.Clear();
        _nativeVisible = 0;
        foreach (var p in instance.Params)
        {
            if (p.Hidden) continue;
            _nativeVisible++;
            // A long list shows what the search finds, 40 at most.
            if (_nativeShown.Count < 40 && (_paramFilterSeen.Length == 0 || p.Name.Contains(_paramFilterSeen, StringComparison.OrdinalIgnoreCase))) _nativeShown.Add(p);
        }
        _nativeValues = new double[_nativeShown.Count];
        _nativeTexts = new string?[_nativeShown.Count];
    }

    private void DrawNativeParam(Ui.Ui ui, NativeHost native, NativeInstance instance, int k)
    {
        var p = _nativeShown[k];
        var value = native.GetParam(instance, p.Index);
        if (_nativeTexts[k] is null || value != _nativeValues[k])
        {
            _nativeValues[k] = value;
            _nativeTexts[k] = native.ParamText(instance, p.Index, value);
        }
        var text = _nativeTexts[k]!;
        if (p.ReadOnly)
        {
            var row = ui.Reserve(ui.Theme.SmallSize * 1.6f);
            ui.TextIn(row with { W = row.W * 0.5f }, p.Name, ui.Theme.TextDim, TextStyle.Small);
            ui.TextIn(new RectF(row.X + row.W * 0.5f, row.Y, row.W * 0.5f, row.H), text, ui.Theme.TextDim, TextStyle.Small, Align.Right);
            return;
        }
        var range = p.Max - p.Min;
        if (range <= 0) return;
        var steps = p.Stepped ? (int)Math.Round(range) : p.Steps;
        if (steps is > 0 and <= 32)
        {
            if (!_nativeChoices.TryGetValue(p.Index, out var options))
            {
                options = new string[steps + 1];
                for (var c = 0; c <= steps; c++) options[c] = native.ParamText(instance, p.Index, p.Min + c * range / steps);
                _nativeChoices[p.Index] = options;
            }
            var choice = Math.Clamp((int)Math.Round((value - p.Min) / range * steps), 0, steps);
            if (ui.Choice(p.Name, ref choice, options)) native.SetParam(instance, p.Index, p.Min + choice * range / steps);
            return;
        }
        var v = (float)value;
        if (ui.Slider(p.Name, ref v, (float)p.Min, (float)p.Max, (float)range / 1000, (float)range / 50, text)) native.SetParam(instance, p.Index, v);
    }

    // ---- Pickers -------------------------------------------------------------------------------------------------

    private void OpenAdd()
    {
        var effects = EffectCatalog.All;
        var plugins = App.Tones.Chains.Plugins.Library.Types.ToList();
        var natives = App.Tones.Chains.Native.Catalog.Plugins.Where(p => p.IsEffect).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        PickItem[] items =
        [
            .. effects.Select(e => new PickItem(e.Name, e.Category)),
            .. plugins.Select(p => new PickItem(p.Info.Name, $"{T("tone.add.plugin")} · {p.Assembly}")),
            .. natives.Select(p => new PickItem(p.Name, $"{p.Format.ToUpperInvariant()} · {p.Vendor}")),
        ];
        _shell.Screens.Push(new PickerScreen(_shell, T("tone.add"), items, (i, _) =>
        {
            if (i < 0) return;
            _selected = i < effects.Count ? _edit.Add(effects[i])
                : i < effects.Count + plugins.Count ? _edit.Add(plugins[i - effects.Count])
                : _edit.Add(natives[i - effects.Count - plugins.Count]);
        }));
    }

    private void OpenPresets()
    {
        var user = App.Tones.Presets.User;
        Preset[] presets = [.. user, .. PresetStore.Factory];
        PickItem[] items = [.. presets.Select((p, i) => new PickItem(p.Name, T(i < user.Count ? "tone.preset.yours" : "tone.preset.factory")))];
        _shell.Screens.Push(new PickerScreen(_shell, T("tone.preset.load"), items, (i, _) =>
        {
            if (i < 0) return;
            _edit.Load(presets[i]);
            _presetName.Set(presets[i].Name);
            _selected = 0;
        }));
    }

    /// <summary>The amp models or IRs of the library folder; a path typed into the search picks any other file.</summary>
    private void OpenFiles(int index, ResourceKind kind, string? current)
    {
        var files = _edit.Files(kind);
        var folder = _edit.Folder(kind);
        var extension = ToneEditor.Extension(kind);
        PickItem[] items =
        [
            new(T("tone.none"), files.Count == 0 ? $"{T("tone.files.none")} {folder}" : ""),
            .. files.Select(f => new PickItem(Path.GetFileNameWithoutExtension(f), Path.GetDirectoryName(Path.GetRelativePath(folder, f)) ?? "")),
        ];
        var block = _edit.Chain.Blocks[index].Id;
        _shell.Screens.Push(new PickerScreen(_shell, T(kind == ResourceKind.NamModel ? "tone.model" : "tone.ir"), items, (i, typed) =>
        {
            // The chain may have changed while the list showed: find the block again.
            var at = _edit.Chain.Blocks.FindIndex(b => b.Id == block);
            if (at >= 0) _edit.SetResource(at, i < 0 ? TypedPath(typed) : i == 0 ? null : files[i - 1]);
        }, typed =>
        {
            var path = TypedPath(typed);
            return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? new PickItem(T("tone.files.use"), path) : null;
        }, selected: current is null ? 0 : Math.Max(0, files.ToList().IndexOf(current) + 1)));
    }

    /// <summary>A path as typed or pasted: quotes off, ~ as the home folder.</summary>
    private static string TypedPath(string typed)
    {
        var path = typed.Trim().Trim('"');
        return path.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path;
    }
}
