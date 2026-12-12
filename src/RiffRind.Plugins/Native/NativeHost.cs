using RiffRind.Audio.Engine;

namespace RiffRind.Plugins.Native;

/// <summary>A native plugin block's engine instance.</summary>
public sealed class NativeInstance
{
    public required int Id { get; init; }
    public required string Key { get; init; }
    public required int Input { get; init; }
    public required string BlockId { get; init; }
    public string Name { get; internal set; } = "";
    public string Vendor { get; internal set; } = "";
    public NativeParamInfo[] Params { get; internal set; } = [];
    public bool HasGui { get; internal set; }
    public bool GuiOpen { get; internal set; }
    public int Latency { get; internal set; }
    public string? Fault { get; internal set; }
    internal int ParamsGen, StateGen, SavedGen;
    internal long ChangedAt;
}

/// <summary>
/// The app side of native (CLAP/VST3) plugins, which run inside the engine (ADR 0008). Turns <c>"type": "native"</c>
/// blocks into engine instances (<see cref="Prepare"/>), keeps them activated at the device's rate, runs the plugins'
/// main-thread work every frame and stores their state in the chain when it changes. UI thread only.
/// </summary>
public sealed class NativeHost : IDisposable
{
    private readonly IEngineNativePlugins _engine;
    private readonly NativePluginCatalog _catalog;
    private readonly Action<int, string, string> _saveState;
    private readonly Dictionary<(int Input, string Block), NativeInstance> _instances = [];
    private readonly HashSet<(int, string)>[] _used = [.. Enumerable.Range(0, EngineAbi.MaxInputs).Select(_ => new HashSet<(int, string)>())];
    private double _rate;
    private long _lastStatus;

    /// <param name="saveState">Stores a block's new state: (input, block id, base64 state).</param>
    public NativeHost(IEngineNativePlugins engine, NativePluginCatalog catalog, Action<int, string, string> saveState)
    {
        _engine = engine;
        _catalog = catalog;
        _saveState = saveState;
    }

    public NativePluginCatalog Catalog => _catalog;
    public IEnumerable<NativeInstance> Instances => _instances.Values;
    private const int MaxLogLines = 20;
    /// <summary>The plugins' newest log lines.</summary>
    public List<string> Log { get; } = [];

    public NativeInstance? Find(int input, string? blockId) => _instances.GetValueOrDefault((input, blockId ?? ""));

    /// <summary>The engine's version of a chain: native blocks get their instance; ones that can't load are left out.</summary>
    public ChainSpec Prepare(int input, ChainSpec chain, List<string> errors)
    {
        var used = _used[input];
        used.Clear();
        var result = new ChainSpec();
        foreach (var block in chain.Blocks)
        {
            if (block.Type != BlockTypes.Native) { result.Blocks.Add(block); continue; }
            var key = (input, block.Id ?? "");
            if (_instances.TryGetValue(key, out var existing) && existing.Key != block.Plugin)
            {
                Destroy(existing);
                _instances.Remove(key);
                existing = null;
            }
            var instance = existing ?? Create(input, block, errors);
            // A block that can't run is still sent (without an instance): the engine keeps its place with a silent stand-in.
            if (instance is null) { result.Blocks.Add(block with { Wiring = null, State = null }); continue; }
            _instances[key] = instance;
            used.Add(key);
            result.Blocks.Add(block with { Wiring = new BlockWiring(Instance: instance.Id), State = null });
        }
        return result;
    }

    /// <summary>After the engine installed the chains: destroys instances no chain uses anymore.</summary>
    public void Release()
    {
        foreach (var (key, instance) in _instances.ToList())
        {
            if (!_used.Any(u => u.Contains(key)))
            {
                _instances.Remove(key);
                Destroy(instance);
            }
        }
    }

    private NativeInstance? Create(int input, BlockSpec block, List<string> errors)
    {
        var plugin = block.Plugin ?? "";
        var entry = _catalog.Find(plugin);
        var path = entry?.Path ?? block.Resource;
        var colon = plugin.IndexOf(':');
        if (path is null || colon < 0)
        {
            errors.Add($"{block.Id}: plugin \"{plugin}\" isn't installed");
            return null;
        }
        var answer = _engine.NativeRequest(NativePluginRequest.Create(plugin[..colon], path, plugin[(colon + 1)..], _rate));
        if (answer.Info is not { } info)
        {
            errors.Add($"{block.Id}: {answer.Error ?? "couldn't load the plugin"}");
            return null;
        }
        var instance = new NativeInstance { Id = info.Instance, Key = plugin, Input = input, BlockId = block.Id ?? "" };
        if (answer.Error is { } activateError) errors.Add($"{block.Id}: {activateError}");
        if (block.State is { Length: > 0 } state)
        {
            if (_engine.NativeRequest(NativePluginRequest.SetState(instance.Id, state)).Error is { } stateError) errors.Add($"{block.Id}: {stateError}");
            info = _engine.NativeRequest(NativePluginRequest.Info(instance.Id)).Info ?? info;
        }
        Apply(instance, info);
        instance.SavedGen = instance.StateGen; // the state it was just loaded from
        return instance;
    }

    private static void Apply(NativeInstance instance, NativeInstanceInfo info)
    {
        instance.Name = info.Name.Length > 0 ? info.Name : instance.Key;
        instance.Vendor = info.Vendor;
        instance.HasGui = info.HasGui;
        instance.GuiOpen = info.GuiOpen;
        instance.Latency = info.Latency;
        instance.Fault = info.Fault;
        instance.ParamsGen = info.ParamsGen;
        instance.StateGen = info.StateGen;
        instance.Params = info.Params;
    }

    private void Destroy(NativeInstance instance) => _engine.NativeRequest(NativePluginRequest.Destroy(instance.Id));

    public double GetParam(NativeInstance instance, int index) => _engine.NativeParam(instance.Id, index);
    public void SetParam(NativeInstance instance, int index, double value) => _engine.SetNativeParam(instance.Id, index, value);
    public string ParamText(NativeInstance instance, int index, double value) => _engine.NativeParamText(instance.Id, index, value);

    public string? OpenEditor(NativeInstance instance)
    {
        var error = _engine.NativeRequest(NativePluginRequest.OpenGui(instance.Id)).Error;
        instance.GuiOpen = error is null;
        return error;
    }

    public void CloseEditor(NativeInstance instance)
    {
        _engine.NativeRequest(NativePluginRequest.CloseGui(instance.Id));
        instance.GuiOpen = false;
    }

    /// <summary>Every UI frame: plugin main-thread work, activation at the device rate, state saving.</summary>
    public void Update(int sampleRate)
    {
        _engine.NativeIdle();
        if (sampleRate > 0 && sampleRate != _rate)
        {
            _rate = sampleRate;
            foreach (var instance in _instances.Values)
                if (_engine.NativeRequest(NativePluginRequest.Activate(instance.Id, _rate)).Error is { } e) instance.Fault = e;
        }
        var now = Environment.TickCount64;
        if (now - _lastStatus < 250 || _instances.Count == 0) return;
        _lastStatus = now;
        var status = _engine.NativeRequest(NativePluginRequest.Status());
        foreach (var line in status.Log ?? [])
        {
            Log.Add(line);
            if (Log.Count > MaxLogLines) Log.RemoveAt(0);
        }
        if (status.Instances is not { } list) return;
        foreach (var instance in _instances.Values)
        {
            var s = list.Find(i => i.Instance == instance.Id);
            if (s is null) continue;
            instance.Latency = s.Latency;
            instance.GuiOpen = s.GuiOpen;
            instance.Fault = s.Fault;
            if (s.ParamsGen != instance.ParamsGen && _engine.NativeRequest(NativePluginRequest.Info(instance.Id)).Info is { } info)
                Apply(instance, info);
            var gen = s.StateGen;
            if (gen != instance.StateGen) { instance.StateGen = gen; instance.ChangedAt = now; }
            // Save once the plugin has been quiet for a second (a knob being turned changes it every frame).
            if (instance.StateGen != instance.SavedGen && now - instance.ChangedAt > 1000) SaveState(instance);
        }
    }

    private void SaveState(NativeInstance instance)
    {
        instance.SavedGen = instance.StateGen;
        if (_engine.NativeRequest(NativePluginRequest.GetState(instance.Id)).State is { } state) _saveState(instance.Input, instance.BlockId, state);
    }

    /// <summary>Saves every changed state now (before presets are saved, on exit).</summary>
    public void FlushStates()
    {
        foreach (var instance in _instances.Values)
            if (instance.StateGen != instance.SavedGen) SaveState(instance);
    }

    /// <summary>The current state of a block's plugin (for presets), or null.</summary>
    public string? CurrentState(int input, string blockId) =>
        Find(input, blockId) is { } i ? _engine.NativeRequest(NativePluginRequest.GetState(i.Id)).State : null;

    public void Dispose()
    {
        foreach (var instance in _instances.Values) Destroy(instance);
        _instances.Clear();
    }
}
