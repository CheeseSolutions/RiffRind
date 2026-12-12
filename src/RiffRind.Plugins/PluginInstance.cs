using System.Diagnostics;
using RiffRind.Audio.Engine;
using RiffRind.Sdk;

namespace RiffRind.Plugins;

/// <summary>
/// One plugin block: the plugin object, its bridge to the engine, parameter values and statistics.
/// <see cref="Run"/> is the processing thread's entry (the audio thread inline, the worker isolated); everything else
/// is control-thread API. The plugin object is swapped (hot reload, rate change) through a pending slot the
/// processing thread picks up, and the replaced one comes back through a retired slot to be disposed here.
/// </summary>
public sealed class PluginInstance
{
    private readonly float[] _targets;    // control → processing
    private readonly float[] _applied;    // processing thread
    private Effect? _current;             // processing thread (control thread before Attach)
    private Effect? _pending;             // control → processing
    private Effect? _retired;             // processing → control
    private int _reset;
    internal long Served = -1;            // worker: newest slot served

    // Statistics (processing thread writes, UI reads).
    private long _blocks, _ticks, _maxTicks, _allocated;
    /// <summary>The current effect hasn't run a block yet: its first block may do the runtime's one-time work (a
    /// collectible assembly's statics, type loading), which is not the plugin allocating, so it isn't counted.</summary>
    private bool _firstBlock = true;
    private string? _fault;               // control thread: why the plugin was taken away
    private Exception? _thrown;           // processing thread: what the plugin threw (worded when asked for)
    private int _running;                 // 1 while a thread is inside Run

    internal PluginInstance(PluginType type, int bridgeId, PluginBridge bridge, Effect effect)
    {
        Type = type;
        BridgeId = bridgeId;
        Bridge = bridge;
        var ps = type.Info.Params;
        _targets = [.. ps.Select(p => p.Default)];
        _applied = [.. ps.Select(_ => float.NaN)];
        _current = effect;
    }

    public PluginType Type { get; private set; }
    public int BridgeId { get; }
    internal PluginBridge Bridge { get; }
    /// <summary>The rate the current plugin object was prepared for.</summary>
    public float PreparedRate { get; internal set; }
    /// <summary>The block's input and id it belongs to (for the UI).</summary>
    public int Input { get; internal set; }
    public string BlockId { get; internal set; } = "";

    public BridgeMode Mode
    {
        get => (BridgeMode)Volatile.Read(ref Bridge.Header.Mode);
        set => Volatile.Write(ref Bridge.Header.Mode, (int)value);
    }

    /// <summary>Why the plugin was stopped (it threw), or null. The block passes its input through meanwhile.</summary>
    public string? Fault => Volatile.Read(ref _fault) ?? (Volatile.Read(ref _thrown) is { } e ? $"{e.GetType().Name}: {e.Message}" : null);
    public long Blocks => Volatile.Read(ref _blocks);
    /// <summary>Isolated blocks whose result came too late (the dry signal was played).</summary>
    public long Misses => Volatile.Read(ref Bridge.Header.Misses);
    public int LatencyFrames => Volatile.Read(ref Bridge.Header.LatencyFrames);
    /// <summary>Average and worst processing time per block, in microseconds.</summary>
    public double AverageMicros => Blocks == 0 ? 0 : Volatile.Read(ref _ticks) * 1e6 / Stopwatch.Frequency / Blocks;
    public double MaxMicros => Volatile.Read(ref _maxTicks) * 1e6 / Stopwatch.Frequency;
    /// <summary>Bytes the plugin allocated while processing (should stay 0).</summary>
    public long AllocatedBytes => Volatile.Read(ref _allocated);

    public float GetParam(int index) => (uint)index < (uint)_targets.Length ? Volatile.Read(ref _targets[index]) : float.NaN;

    public void SetParam(int index, float value)
    {
        // (After a hot reload the plugin may describe fewer parameters than this block was made with.)
        if ((uint)index < (uint)_targets.Length && index < Type.Info.Params.Count) Volatile.Write(ref _targets[index], Type.Info.Params[index].Clamp(value));
    }

    /// <summary>Clears the statistics.</summary>
    public void ResetStats()
    {
        Volatile.Write(ref _blocks, 0);
        Volatile.Write(ref _ticks, 0);
        Volatile.Write(ref _maxTicks, 0);
        Volatile.Write(ref _allocated, 0);
    }

    /// <summary>Hands a new plugin object (already prepared, parameters set) to the processing thread.</summary>
    internal void Replace(PluginType type, Effect effect)
    {
        Type = type;
        Interlocked.Exchange(ref _pending, effect)?.Dispose(); // one that never reached processing
        Volatile.Write(ref _fault, null);
        Volatile.Write(ref _thrown, null);
        Volatile.Write(ref Bridge.Header.Faulted, 0);
    }

    /// <summary>
    /// The plugin's code went away (its assembly was reloaded without this effect): the processing thread lets go of
    /// the old object (so its assembly can unload) and the block passes its input through.
    /// </summary>
    internal void Remove(string reason)
    {
        Interlocked.Exchange(ref _pending, Nothing.Instance)?.Dispose();
        Volatile.Write(ref _fault, reason);
    }

    /// <summary>The placeholder that replaces a removed plugin object.</summary>
    private sealed class Nothing : Effect
    {
        public static readonly Nothing Instance = new();
        public override EffectInfo Info { get; } = new("nothing", "Nothing", "", []);
        public override void Process(Span<float> left, Span<float> right) { }
        public override void Dispose() { }
    }

    /// <summary>Control thread: disposes a plugin object the processing thread let go. True if nothing is outstanding.</summary>
    internal bool Collect()
    {
        Interlocked.Exchange(ref _retired, null)?.Dispose();
        return Volatile.Read(ref _pending) is null;
    }

    /// <summary>Control thread, after the instance left every chain and the processing threads: disposes everything.</summary>
    internal void DisposeAll()
    {
        Interlocked.Exchange(ref _pending, null)?.Dispose();
        Interlocked.Exchange(ref _retired, null)?.Dispose();
        Interlocked.Exchange(ref _current, null)?.Dispose();
    }

    internal void RequestReset() => Volatile.Write(ref _reset, 1);

    /// <summary>
    /// Processing thread: one block in place. Never throws; a plugin exception stops the plugin (the block then passes
    /// its input through) and is shown in the UI.
    /// </summary>
    internal void Run(Span<float> left, Span<float> right)
    {
        // One thread at a time: while the mode changes, the worker and the engine can both come here for a block.
        // The one that comes second passes its input through.
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;
        try { RunOwned(left, right); }
        finally { Volatile.Write(ref _running, 0); }
    }

    private void RunOwned(Span<float> left, Span<float> right)
    {
        // Taken in one step: a second object handed over meanwhile stays pending for the next block.
        if (Volatile.Read(ref _pending) is not null && Interlocked.Exchange(ref _pending, null) is { } pending)
        {
            var old = _current;
            _current = pending;
            _firstBlock = true;
            if (old is not null && Interlocked.CompareExchange(ref _retired, old, null) is not null) { /* leak rather than dispose here */ }
            new Span<float>(_applied).Fill(float.NaN);
        }
        var effect = _current;
        if (effect is null || Volatile.Read(ref _fault) is not null || Volatile.Read(ref _thrown) is not null) return;

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (Bridge.TakeResetRequest() | Interlocked.Exchange(ref _reset, 0) != 0) effect.Reset();
            for (var i = 0; i < _targets.Length; i++)
            {
                var t = Volatile.Read(ref _targets[i]);
                if (t.Equals(_applied[i])) continue;
                _applied[i] = t;
                effect.SetParam(i, t);
            }
            effect.Process(left, right);
        }
        catch (Exception e)
        {
            Volatile.Write(ref _thrown, e); // no words here: this may be the audio thread
            Volatile.Write(ref Bridge.Header.Faulted, 1);
        }
        var ticks = Stopwatch.GetTimestamp() - start;
        _ticks += ticks;
        if (ticks > _maxTicks) _maxTicks = ticks;
        if (_firstBlock) _firstBlock = false;
        else _allocated += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Volatile.Write(ref _blocks, _blocks + 1);
    }
}
