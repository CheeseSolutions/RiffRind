using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;

namespace Fretbuzz.AppCore;

/// <summary>
/// Editing a player's tone without a screen: add, remove, reorder and bypass blocks, change their values and files,
/// load and save presets. Structural edits rebuild the engine's chain (unchanged blocks keep their state); values
/// and bypass go straight to the running block. One thread (the UI's).
/// </summary>
public sealed class ToneEditor(SettingsStore settings, ToneService tones, IEngine engine, AppPaths paths)
{
    private readonly Dictionary<ResourceKind, (double At, string[] Files)> _library = [];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PluginType, EffectInfo> _pluginInfos = new();

    private PluginHost Plugins => tones.Chains.Plugins;
    private NativeHost Native => tones.Chains.Native;

    /// <summary>Whose tone is edited.</summary>
    public int Player { get; set; }

    /// <summary>The tone being edited. A new object after every edit.</summary>
    public ChainSpec Chain => settings.Players[Math.Clamp(Player, 0, settings.Players.Count - 1)].Tone;

    /// <summary>A block's description: built in, or a loaded C# plugin's (null: unknown, not installed, or a CLAP/VST3 block).</summary>
    public EffectInfo? InfoOf(BlockSpec block)
    {
        if (block.Type == BlockTypes.Native) return null;
        if (block.Type != BlockTypes.Plugin) return EffectCatalog.Find(block.Type);
        if (block.Plugin is null || Plugins.Library.Find(block.Plugin) is not { } type) return null;
        return _pluginInfos.GetValue(type, static t => new EffectInfo(BlockTypes.Plugin, t.Info.Name, t.Info.Category,
            [.. t.Info.Params.Select(p => new ParamInfo(p.Id, p.Name, p.Min, p.Max, p.Default, p.Unit, (ParamCurve)(int)p.Curve, p.Choices))],
            t.Info.MakesStereo));
    }

    /// <summary>What a block is called on screen.</summary>
    public string TitleOf(BlockSpec block)
    {
        if (block.Type == BlockTypes.Native)
        {
            var name = Native.Find(Player, block.Id)?.Name ?? Native.Catalog.Find(block.Plugin ?? "")?.Name ?? block.Plugin ?? "Plugin";
            return $"{name} [{(block.Plugin ?? "").Split(':')[0].ToUpperInvariant()}]";
        }
        return InfoOf(block)?.Name ?? (block.Type == BlockTypes.Plugin ? block.Plugin ?? "Plugin" : block.Type);
    }

    /// <summary>The running C# plugin of a block, if it is one.</summary>
    public PluginInstance? PluginOf(BlockSpec block) => block.Type == BlockTypes.Plugin ? Plugins.Find(Player, block.Id) : null;

    /// <summary>The running CLAP/VST3 plugin of a block, if it is one.</summary>
    public NativeInstance? NativeOf(BlockSpec block) => block.Type == BlockTypes.Native ? Native.Find(Player, block.Id) : null;

    /// <summary>A parameter's value in the tone (its default when the tone doesn't set it).</summary>
    public static float Value(BlockSpec block, ParamInfo param) => block.Params.TryGetValue(param.Id, out var v) ? param.Clamp(v) : param.Default;

    /// <summary>Whether the engine's chain contains this block (built-in types, plugins that are running).</summary>
    private bool InEngine(BlockSpec block) => block.Type is BlockTypes.Plugin or BlockTypes.Native
        ? tones.Chains.IsRunning(Player, block)
        : EffectCatalog.Find(block.Type) is not null;

    /// <summary>The block's index in the engine's chain, which skips unknown types and missing plugins.</summary>
    private int EngineIndex(ChainSpec chain, int index) => chain.Blocks.Take(index).Count(InEngine);

    private void Send(ChainSpec chain, int index, int param, float value)
    {
        var block = chain.Blocks[index];
        if (block.Type == BlockTypes.Plugin) Plugins.Find(Player, block.Id)?.SetParam(param, value);
        else engine.SetBlockParam(Player, EngineIndex(chain, index), param, value);
    }

    private void Replace(ChainSpec chain) => tones.SetTone(Player, chain, rebuild: true);
    private void Store(ChainSpec chain) => tones.SetTone(Player, chain, rebuild: false);

    private static string NewId(ChainSpec chain, string type)
    {
        for (var n = 1; ; n++)
        {
            var id = $"{type}{n}";
            if (chain.Blocks.All(b => b.Id != id)) return id;
        }
    }

    /// <summary>Sets parameter <paramref name="param"/> (its position in the block's description) of block <paramref name="index"/>.</summary>
    public void SetParam(int index, int param, float value)
    {
        var chain = Chain;
        if (InfoOf(chain.Blocks[index]) is not { } info) return;
        Send(chain, index, param, value);
        var next = ToneService.Clone(chain);
        next.Blocks[index].Params[info.Params[param].Id] = value;
        Store(next);
    }

    /// <summary>All parameters of a block back to their defaults.</summary>
    public void ResetParams(int index)
    {
        var chain = Chain;
        var block = chain.Blocks[index];
        if (NativeOf(block) is { } native)
        {
            foreach (var p in native.Params)
                if (!p.ReadOnly && !p.Hidden) Native.SetParam(native, p.Index, p.Default);
            return;
        }
        if (InfoOf(block) is not { } info) return;
        for (var p = 0; p < info.Params.Length; p++) Send(chain, index, p, info.Params[p].Default);
        var next = ToneService.Clone(chain);
        next.Blocks[index].Params.Clear();
        Store(next);
    }

    public void SetEnabled(int index, bool enabled)
    {
        var chain = Chain;
        engine.SetBlockEnabled(Player, EngineIndex(chain, index), enabled);
        var next = ToneService.Clone(chain);
        next.Blocks[index] = next.Blocks[index] with { Enabled = enabled };
        Store(next);
    }

    private int Append(BlockSpec block)
    {
        var next = ToneService.Clone(Chain);
        next.Blocks.Add(block);
        Replace(next);
        return next.Blocks.Count - 1;
    }

    /// <summary>Adds a built-in effect at the end; returns its position.</summary>
    public int Add(EffectInfo effect) => Append(new BlockSpec { Id = NewId(Chain, effect.Type), Type = effect.Type });

    /// <summary>Adds a C# plugin at the end; returns its position.</summary>
    public int Add(PluginType plugin) => Append(new BlockSpec { Id = NewId(Chain, plugin.Info.Id), Type = BlockTypes.Plugin, Plugin = plugin.Key });

    /// <summary>Adds a CLAP/VST3 plugin at the end; returns its position.</summary>
    public int Add(NativeEntry plugin) =>
        Append(new BlockSpec { Id = NewId(Chain, "native"), Type = BlockTypes.Native, Plugin = plugin.Key, Resource = plugin.Path });

    public void Remove(int index)
    {
        var next = ToneService.Clone(Chain);
        next.Blocks.RemoveAt(index);
        Replace(next);
    }

    /// <summary>Moves a block; returns where it ended up (unchanged at the ends).</summary>
    public int Move(int from, int to)
    {
        var next = ToneService.Clone(Chain);
        if (to < 0 || to >= next.Blocks.Count || to == from) return from;
        var block = next.Blocks[from];
        next.Blocks.RemoveAt(from);
        next.Blocks.Insert(to, block);
        Replace(next);
        return to;
    }

    /// <summary>The file of an amp or cab block (null: none).</summary>
    public void SetResource(int index, string? path)
    {
        var next = ToneService.Clone(Chain);
        var resource = string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
        if (next.Blocks[index].Resource == resource) return;
        next.Blocks[index] = next.Blocks[index] with { Resource = resource };
        Replace(next);
    }

    /// <summary>How a C# plugin block runs: on its own thread one buffer later, or inside the audio callback.</summary>
    public void SetPluginMode(int index, BridgeMode mode)
    {
        var chain = Chain;
        if (PluginOf(chain.Blocks[index]) is not { } instance) return;
        instance.Mode = mode; // the engine follows at its next block
        var next = ToneService.Clone(chain);
        next.Blocks[index] = next.Blocks[index] with { Inline = mode == BridgeMode.Inline ? true : null };
        Store(next);
    }

    /// <summary>Where amp models or IRs are looked for (scanned recursively).</summary>
    public string Folder(ResourceKind kind) => kind == ResourceKind.NamModel ? paths.ModelsDirectory : paths.IrsDirectory;

    public static string Extension(ResourceKind kind) => kind == ResourceKind.NamModel ? ".nam" : ".wav";

    /// <summary>The files in the library folder of <paramref name="kind"/>, read again at most every two seconds.</summary>
    public IReadOnlyList<string> Files(ResourceKind kind)
    {
        var now = Environment.TickCount64 / 1000.0;
        if (_library.TryGetValue(kind, out var cached) && now - cached.At < 2) return cached.Files;
        var folder = Folder(kind);
        string[] files;
        try
        {
            files = Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*" + Extension(kind), SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { files = []; }
        _library[kind] = (now, files);
        return files;
    }

    // ---- Presets -------------------------------------------------------------------------------------------------

    public void Load(Preset preset)
    {
        Replace(ToneService.Clone(preset.Chain));
        tones.Message = $"Loaded \"{preset.Name}\".";
    }

    /// <summary>Whether the player has a preset of this name (factory presets can't be deleted or overwritten in place).</summary>
    public bool HasUserPreset(string name) => tones.Presets.User.Any(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public void Save(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        try
        {
            Native.FlushStates(); // the newest plugin states into the chain
            tones.Presets.Save(new Preset(name, ToneService.Clone(Chain)));
            tones.Message = $"Saved \"{name}\".";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tones.Message = $"Could not save: {e.Message}"; }
    }

    public void Delete(string name)
    {
        name = name.Trim();
        try
        {
            tones.Presets.Delete(name);
            tones.Message = $"Deleted \"{name}\".";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tones.Message = $"Could not delete: {e.Message}"; }
    }
}
