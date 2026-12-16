using RiffRind.Audio.Engine;
using RiffRind.Dsp.Effects;
using RiffRind.Plugins;
using RiffRind.Plugins.Native;

namespace RiffRind.AppCore;

/// <summary>
/// Editing a tone of the library without a screen: add, remove, reorder and bypass blocks, change their values and
/// files. Every edit is stored in the library at once. Structural edits rebuild the chains of the inputs playing
/// the tone (unchanged blocks keep their state); values and bypass go straight to the running blocks. One thread (the UI's).
/// </summary>
public sealed class ToneEditor(ToneService tones, IEngineChains engine, AppPaths paths)
{
    private readonly Dictionary<ResourceKind, (double At, string[] Files)> _library = [];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PluginType, EffectInfo> _pluginInfos = new();
    private static readonly ChainSpec Empty = new();

    private PluginHost Plugins => tones.Chains.Plugins;
    private NativeHost Native => tones.Chains.Native;

    /// <summary>The tone being edited (a name in the library). It is heard on the inputs that play it.</summary>
    public string Name
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            // (What was done to another tone isn't this one's to take back.)
            _undo.Clear();
            _redo.Clear();
            _last = "";
        }
    } = "";

    // ---- Undo ----------------------------------------------------------------------------------------------------

    /// <summary>How many steps back are kept for a tone.</summary>
    public const int UndoSteps = 64;
    private readonly List<ChainSpec> _undo = [], _redo = [];
    /// <summary>What the last step changed (a value's block and name), so a knob's whole turn is one step.</summary>
    private string _last = "";

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Takes the last change to the chain back (a block added, removed, moved, switched, a value); false: nothing to take back.</summary>
    public bool Undo() => Step(_undo, _redo);

    /// <summary>Does again what <see cref="Undo"/> took back.</summary>
    public bool Redo() => Step(_redo, _undo);

    private bool Step(List<ChainSpec> from, List<ChainSpec> to)
    {
        if (from.Count == 0 || Name.Length == 0) return false;
        to.Add(Chain);
        var chain = from[^1];
        from.RemoveAt(from.Count - 1);
        _last = "";
        // (The whole chain goes to the engine again: a step can be any of the edits.)
        tones.Store(new Tone(tones.Library.Find(Name)?.Name ?? Name, chain), rebuild: true);
        return true;
    }

    /// <summary>Before a change: the chain as it is goes on the steps back, unless the change continues the last one (<paramref name="what"/>).</summary>
    private void Remember(string what)
    {
        if (what.Length > 0 && what == _last) return;
        _last = what;
        _redo.Clear();
        _undo.Add(Chain);
        if (_undo.Count > UndoSteps) _undo.RemoveAt(0);
    }

    /// <summary>The first input that plays the tone (its plugin instances are the ones shown), or 0.</summary>
    public int Input
    {
        get
        {
            for (var k = 0; k < EngineAbi.MaxInputs; k++) if (Plays(k)) return k;
            return 0;
        }
    }

    private bool Plays(int input) => Name.Length > 0 && string.Equals(tones.Playing(input), Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The tone's chain. Never changed in place: every edit stores a new one.</summary>
    public ChainSpec Chain => tones.Library.Find(Name)?.Chain ?? Empty;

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
            var name = Native.Find(Input, block.Id)?.Name ?? Native.Catalog.Find(block.Plugin ?? "")?.Name ?? block.Plugin ?? "Plugin";
            return $"{name} [{(block.Plugin ?? "").Split(':')[0].ToUpperInvariant()}]";
        }
        return InfoOf(block)?.Name ?? (block.Type == BlockTypes.Plugin ? block.Plugin ?? "Plugin" : block.Type);
    }

    /// <summary>The running C# plugin of a block, if it is one.</summary>
    public PluginInstance? PluginOf(BlockSpec block) => block.Type == BlockTypes.Plugin ? Plugins.Find(Input, block.Id) : null;

    /// <summary>The running CLAP/VST3 plugin of a block, if it is one.</summary>
    public NativeInstance? NativeOf(BlockSpec block) => block.Type == BlockTypes.Native ? Native.Find(Input, block.Id) : null;

    /// <summary>A parameter's value in the tone (its default when the tone doesn't set it).</summary>
    public static float Value(BlockSpec block, ParamInfo param) => block.Params.TryGetValue(param.Id, out var v) ? param.Clamp(v) : param.Default;

    private void Send(ChainSpec chain, int index, int param, float value)
    {
        var block = chain.Blocks[index];
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
        {
            if (!Plays(k)) continue;
            if (block.Type == BlockTypes.Plugin) Plugins.Find(k, block.Id)?.SetParam(param, value);
            else engine.SetBlockParam(k, index, param, value); // the engine's chain keeps the tone's positions (missing blocks stand in)
        }
    }

    private void Replace(ChainSpec chain) => Put(chain, rebuild: true);
    private void Store(ChainSpec chain, string what = "") => Put(chain, rebuild: false, what);

    /// <param name="what">A value's own name when the change is one of a run (a knob being turned): the run is one step back.</param>
    private void Put(ChainSpec chain, bool rebuild, string what = "")
    {
        if (Name.Length > 0) Remember(what);
        if (Name.Length > 0) tones.Store(new Tone(tones.Library.Find(Name)?.Name ?? Name, chain), rebuild);
    }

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
        Store(next, $"{next.Blocks[index].Id}/{info.Params[param].Id}");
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
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
            if (Plays(k)) engine.SetBlockEnabled(k, index, enabled);
        var next = ToneService.Clone(chain);
        next.Blocks[index] = next.Blocks[index] with { Enabled = enabled };
        Store(next);
    }

    /// <summary>The place every new block goes through: at <paramref name="at"/> in the chain (past its end, or negative: at the end). Returns where it is.</summary>
    private int Place(BlockSpec block, int at)
    {
        var next = ToneService.Clone(Chain);
        if (at < 0 || at > next.Blocks.Count) at = next.Blocks.Count;
        next.Blocks.Insert(at, block);
        Replace(next);
        return at;
    }

    /// <summary>Where a new block goes when no place is named: the end of the chain.</summary>
    public const int AtEnd = -1;

    /// <summary>Adds a built-in effect at <paramref name="at"/> (the end by default); returns its position.</summary>
    public int Add(EffectInfo effect, int at = AtEnd) => Place(new BlockSpec { Id = NewId(Chain, effect.Type), Type = effect.Type }, at);

    /// <summary>Adds a C# plugin at <paramref name="at"/> (the end by default); returns its position.</summary>
    public int Add(PluginType plugin, int at = AtEnd) => Place(new BlockSpec { Id = NewId(Chain, plugin.Info.Id), Type = BlockTypes.Plugin, Plugin = plugin.Key }, at);

    /// <summary>Adds a CLAP/VST3 plugin at <paramref name="at"/> (the end by default); returns its position.</summary>
    public int Add(NativeEntry plugin, int at = AtEnd) =>
        Place(new BlockSpec { Id = NewId(Chain, "native"), Type = BlockTypes.Native, Plugin = plugin.Key, Resource = plugin.Path }, at);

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
        if (chain.Blocks[index].Type != BlockTypes.Plugin) return;
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
            if (Plays(k) && Plugins.Find(k, chain.Blocks[index].Id) is { } instance) instance.Mode = mode; // the engine follows at its next block
        var next = ToneService.Clone(chain);
        next.Blocks[index] = next.Blocks[index] with { Inline = mode == BridgeMode.Inline ? true : null };
        Store(next);
    }

    // ---- What can be added, and the running plugins ------------------------------------------------------------------

    /// <summary>The C# plugins that can be added.</summary>
    public IReadOnlyList<PluginType> PluginTypes => [.. Plugins.Library.Types];

    /// <summary>The CLAP/VST3 effects that can be added, by name.</summary>
    public IReadOnlyList<NativeEntry> NativeEffects =>
        [.. Native.Catalog.Plugins.Where(p => p.IsEffect).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The CLAP/VST3 plugins are still being looked for (a missing one may turn up).</summary>
    public bool Scanning => Native.Catalog.Scanning;

    /// <summary>Opens a CLAP/VST3 plugin's own window; a failure lands in <see cref="ToneService.Problem"/>.</summary>
    public void OpenEditor(NativeInstance instance) => PluginFailed(Native.OpenEditor(instance));
    public void CloseEditor(NativeInstance instance) => Native.CloseEditor(instance);

    public double GetParam(NativeInstance instance, int param) => Native.GetParam(instance, param);
    public void SetParam(NativeInstance instance, int param, double value) => Native.SetParam(instance, param, value);
    /// <summary>A CLAP/VST3 parameter's value as the plugin writes it.</summary>
    public string ParamText(NativeInstance instance, int param, double value) => Native.ParamText(instance, param, value);

    /// <summary>Starts a C# plugin again after it faulted; a failure lands in <see cref="ToneService.Problem"/>.</summary>
    public void Restart(PluginInstance instance) => PluginFailed(Plugins.Restart(instance));

    private void PluginFailed(string? error) => tones.Problem = error is null ? null : new Problem(ProblemKind.PluginFailed, error);

    /// <summary>
    /// Whether the tone's amps run at another rate than the one their models are made for (48 kHz): they are
    /// resampled then, which costs time and a little sound.
    /// </summary>
    public bool AmpsResampled(int sampleRate) => sampleRate is > 0 and not 48000 && Chain.Blocks.Any(b => b.Type == "amp");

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
}
