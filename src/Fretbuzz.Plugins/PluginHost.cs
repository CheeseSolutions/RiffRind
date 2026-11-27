using System.Runtime.InteropServices;
using Fretbuzz.Engine;

namespace Fretbuzz.Plugins;

/// <summary>
/// Runs C# plugins for the engine (ADR 0007). Turns the plugin blocks of a chain into engine blocks with a bridge
/// (<see cref="Prepare"/>), owns the instances, runs the isolated worker thread and answers inline calls, and swaps
/// plugin objects on hot reload. Control-thread API: call it from one thread (the UI's).
/// </summary>
public sealed unsafe class PluginHost : IDisposable
{
    /// <summary>Instances by bridge id, read by the worker and the inline callback (one host per process).</summary>
    private static readonly PluginInstance?[] ByBridge = new PluginInstance?[EngineAbi.MaxBridges];

    private readonly IEnginePluginBridges _engine;
    private readonly PluginLibrary _library;
    private readonly Dictionary<(int Input, string Block), PluginInstance> _instances = [];
    private readonly HashSet<(int, string)>[] _used = [.. Enumerable.Range(0, EngineAbi.MaxInputs).Select(_ => new HashSet<(int, string)>())];
    private readonly List<PluginInstance> _orphans = [];
    private readonly Thread _worker;
    private volatile bool _stop;
    private long _workerPasses;
    private float _rate = 48000;

    public PluginHost(IEnginePluginBridges engine, PluginLibrary library)
    {
        _engine = engine;
        _library = library;
        _library.Reloaded += OnReloaded;
        engine.SetPluginCallback((nint)(delegate* unmanaged<int, float*, float*, int, int>)&Inline);
        _worker = new Thread(Work) { IsBackground = true, Name = "Fretbuzz plugins" };
        _worker.Start();
    }

    public PluginLibrary Library => _library;

    /// <summary>Null if the worker got real-time priority, else why not (isolated plugins then miss more often).</summary>
    public string? RealtimeNote { get; private set; } = "starting";

    public IEnumerable<PluginInstance> Instances => _instances.Values;

    public PluginInstance? Find(int input, string blockId) => _instances.GetValueOrDefault((input, blockId));

    /// <summary>
    /// The engine's version of an input's chain: plugin blocks get their bridge (instances are created or kept by
    /// block id and plugin), missing plugins are left out and reported in <paramref name="errors"/>. Call
    /// <see cref="Release"/> after the engine installed it.
    /// </summary>
    public ChainSpec Prepare(int input, ChainSpec chain, List<string> errors)
    {
        var used = _used[input];
        used.Clear();
        var result = new ChainSpec();
        foreach (var block in chain.Blocks)
        {
            if (block.Type != BlockTypes.Plugin) { result.Blocks.Add(block); continue; }
            var key = (input, block.Id ?? "");
            var type = block.Plugin is null ? null : _library.Find(block.Plugin);
            // A block that can't run is still sent (without a bridge): the engine keeps its place with a silent stand-in.
            if (type is null) { errors.Add($"{block.Id}: plugin \"{block.Plugin}\" isn't installed"); result.Blocks.Add(block with { Wiring = null }); continue; }
            if (_instances.TryGetValue(key, out var instance) && instance.Type.Key != type.Key)
            {
                _instances.Remove(key);
                _orphans.Add(instance);
                instance = null;
            }
            if (instance is null)
            {
                instance = Create(type, errors, block.Id ?? "");
                if (instance is null) { result.Blocks.Add(block with { Wiring = null }); continue; }
                instance.Input = input;
                instance.BlockId = block.Id ?? "";
                _instances[key] = instance;
            }
            var ps = type.Info.Params;
            for (var p = 0; p < ps.Count; p++)
                instance.SetParam(p, block.Params is not null && block.Params.TryGetValue(ps[p].Id, out var v) ? v : ps[p].Default);
            instance.Mode = block.Inline == true ? BridgeMode.Inline : BridgeMode.Isolated;
            used.Add(key);
            result.Blocks.Add(block with { Wiring = new BlockWiring(Bridge: instance.BridgeId, Stereo: type.Info.MakesStereo) });
        }
        return result;
    }

    /// <summary>After the engine installed the chains: frees instances no chain uses anymore.</summary>
    public void Release()
    {
        foreach (var (key, instance) in _instances.ToList())
            if (!_used.Any(u => u.Contains(key)))
            {
                _instances.Remove(key);
                _orphans.Add(instance);
            }
        if (_orphans.Count == 0) return;
        foreach (var instance in _orphans) Volatile.Write(ref ByBridge[instance.BridgeId], null);
        WaitForWorker();
        foreach (var instance in _orphans)
        {
            _engine.DestroyBridge(instance.BridgeId); // waits until no callback can still run its block
            instance.DisposeAll();
        }
        _orphans.Clear();
    }

    private PluginInstance? Create(PluginType type, List<string> errors, string blockId)
    {
        var id = _engine.CreateBridge();
        if (id < 0) { errors.Add($"{blockId}: too many plugin blocks (at most {EngineAbi.MaxBridges})"); return null; }
        var effect = NewEffect(type, null, errors, blockId);
        if (effect is null) { _engine.DestroyBridge(id); return null; }
        var instance = new PluginInstance(type, id, _engine.GetBridge(id), effect) { PreparedRate = _rate };
        Volatile.Write(ref ByBridge[id], instance);
        return instance;
    }

    /// <summary>A prepared plugin object with the instance's parameter values. Null (and an error) if the plugin throws.</summary>
    private Fretbuzz.Sdk.Effect? NewEffect(PluginType type, PluginInstance? values, List<string> errors, string blockId)
    {
        Fretbuzz.Sdk.Effect? effect = null;
        try
        {
            effect = type.Create();
            effect.Prepare(_rate, PluginBridge.MaxFrames);
            if (values is not null)
                for (var p = 0; p < type.Info.Params.Count; p++) effect.SetParam(p, values.GetParam(p));
            return effect;
        }
        catch (Exception e)
        {
            try { effect?.Dispose(); } catch (Exception) { /* already failing */ }
            errors.Add($"{blockId}: {type.Info.Name} failed to start: {(e is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message)}");
            return null;
        }
    }

    /// <summary>Starts a stopped (faulted) plugin again with a fresh object. Returns an error or null.</summary>
    public string? Restart(PluginInstance instance)
    {
        var errors = new List<string>();
        var effect = NewEffect(instance.Type, instance, errors, instance.BlockId);
        if (effect is null) return errors[0];
        instance.Replace(instance.Type, effect);
        instance.ResetStats();
        return null;
    }

    /// <summary>UI thread, regularly: hot reload, rate changes, disposing replaced plugin objects.</summary>
    public void Update(int sampleRate)
    {
        _library.Update();
        if (sampleRate > 0 && sampleRate != _rate)
        {
            _rate = sampleRate;
            foreach (var instance in _instances.Values) Restart(instance);
        }
        foreach (var instance in _instances.Values) instance.Collect();
    }

    /// <summary>Messages from the last reload (plugins that failed to start or disappeared).</summary>
    public List<string> ReloadErrors { get; } = [];

    private void OnReloaded(IReadOnlyCollection<string> assemblies)
    {
        ReloadErrors.Clear();
        foreach (var instance in _instances.Values)
        {
            if (!assemblies.Contains(instance.Type.Assembly)) continue;
            var type = _library.Find(instance.Type.Key);
            if (type is null)
            {
                var reason = $"{instance.Type.Key} is no longer in its assembly; the block passes its input through";
                ReloadErrors.Add($"{instance.BlockId}: {reason}");
                instance.Remove(reason); // drops the old object so its assembly can unload
                continue;
            }
            var effect = NewEffect(type, instance, ReloadErrors, instance.BlockId);
            if (effect is not null) instance.Replace(type, effect);
        }
    }

    // ---------------- processing ----------------

    [UnmanagedCallersOnly]
    private static int Inline(int bridge, float* left, float* right, int frames)
    {
        if ((uint)bridge < (uint)ByBridge.Length)
            Volatile.Read(ref ByBridge[bridge])?.Run(new Span<float>(left, frames), right == null ? default : new Span<float>(right, frames));
        return 0;
    }

    private struct Processor(PluginInstance instance) : IBridgeProcessor
    {
        public readonly void Process(Span<float> left, Span<float> right) => instance.Run(left, right);
        public readonly void Reset() => instance.RequestReset();
    }

    private void Work()
    {
        RealtimeNote = RealtimeThread.TryPromote();
        var signal = (BridgeSignal*)_engine.BridgeSignal;
        while (!_stop)
        {
            var seen = Volatile.Read(ref signal->Counter);
            var served = false;
            for (var id = 0; id < ByBridge.Length; id++)
            {
                var instance = Volatile.Read(ref ByBridge[id]);
                if (instance is null || instance.Mode != BridgeMode.Isolated) continue;
                var processor = new Processor(instance);
                served |= instance.Bridge.ServeLatest(ref instance.Served, ref processor);
            }
            Interlocked.Increment(ref _workerPasses);
            if (served) continue;
            Interlocked.Exchange(ref signal->Waiting, 1);
            if (Volatile.Read(ref signal->Counter) == seen) Futex.Wait(&signal->Counter, seen, 50);
            Volatile.Write(ref signal->Waiting, 0);
        }
    }

    /// <summary>Returns once the worker finished any pass that may have seen a removed instance.</summary>
    private void WaitForWorker()
    {
        var start = Interlocked.Read(ref _workerPasses);
        var deadline = Environment.TickCount64 + 500;
        while (Interlocked.Read(ref _workerPasses) < start + 2 && _worker.IsAlive && Environment.TickCount64 < deadline) Thread.Sleep(1);
    }

    public void Dispose()
    {
        _stop = true;
        Futex.Wake(&((BridgeSignal*)_engine.BridgeSignal)->Counter);
        _worker.Join(1000);
        _engine.SetPluginCallback(0);
        _library.Reloaded -= OnReloaded;
        foreach (var instance in _instances.Values) _orphans.Add(instance);
        _instances.Clear();
        foreach (var u in _used) u.Clear();
        foreach (var instance in _orphans)
        {
            Volatile.Write(ref ByBridge[instance.BridgeId], null);
            _engine.DestroyBridge(instance.BridgeId);
            instance.DisposeAll();
        }
        _orphans.Clear();
    }
}
