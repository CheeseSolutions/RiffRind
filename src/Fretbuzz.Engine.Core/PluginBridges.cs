using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fretbuzz.Dsp.Effects;

namespace Fretbuzz.Engine.Core;

// The bridge between an engine chain block and a plugin that lives in the host runtime (ADR 0007).
// Engine (NativeAOT) and host (CoreCLR) share these native structures; both sides use this file.

/// <summary>
/// Engine side: the bridges of plugin blocks, the worker signal and the inline callback. Bridges are created and
/// destroyed by the host on control threads; the audio thread only reads the table.
/// </summary>
public static unsafe class PluginBridges
{
    public const int MaxBridges = EngineAbi.MaxBridges;
    private static readonly nint[] Table = new nint[MaxBridges];
    private static readonly Lock TableLock = new();

    /// <summary>The worker's wake word (one for all bridges).</summary>
    public static readonly BridgeSignal* Signal = (BridgeSignal*)NativeMemory.AllocZeroed((nuint)sizeof(BridgeSignal));

    /// <summary>Inline plugins: <c>int callback(bridge, left, right (null: mono), frames)</c>, 0 on success. Host-provided.</summary>
    private static nint _callback;

    public static void SetCallback(nint callback) => Volatile.Write(ref _callback, callback);
    internal static delegate* unmanaged<int, float*, float*, int, int> Callback =>
        (delegate* unmanaged<int, float*, float*, int, int>)Volatile.Read(ref _callback);

    /// <summary>Returns a new bridge's id, or -1 when all are in use.</summary>
    public static int Create()
    {
        lock (TableLock)
        {
            var id = Array.IndexOf(Table, (nint)0);
            if (id < 0) return -1;
            Volatile.Write(ref Table[id], PluginBridge.Allocate().Pointer);
            return id;
        }
    }

    public static PluginBridge Get(int id) => (uint)id < MaxBridges ? new PluginBridge(Volatile.Read(ref Table[id])) : default;

    /// <summary>Frees a bridge. Remove its block from every chain first; waits until no callback can still use it.</summary>
    public static void Destroy(int id)
    {
        if ((uint)id >= MaxBridges) return;
        lock (TableLock)
        {
            var p = Table[id];
            if (p == 0) return;
            Volatile.Write(ref Table[id], 0);
            EngineCore.WaitForCallbackBoundary();
            new PluginBridge(p).Free();
        }
    }

    internal static void Wake()
    {
        var s = Signal;
        Interlocked.Increment(ref s->Counter);
        if (Volatile.Read(ref s->Waiting) != 0) Futex.Wake(&s->Counter);
    }
}

/// <summary>
/// The engine's chain block for a host plugin. Runs whole host blocks. Inline: calls the host on the audio thread.
/// Isolated: hands the block to the host's worker and plays the worker's result for the previous block (or that
/// block's dry input if it isn't ready), so the block adds exactly one cycle of latency and can't stall the engine.
/// </summary>
public sealed unsafe class HostBlock : Effect
{
    public const string TypeId = BlockTypes.Plugin;
    private static readonly EffectInfo MonoInfo = new(TypeId, "Plugin", "Plugin", []);
    private static readonly EffectInfo StereoInfo = new(TypeId, "Plugin", "Plugin", [], MakesStereo: true);

    private readonly PluginBridge _bridge;
    private long _cycle;            // isolated: next sequence number
    private long _lastFed = -2;     // isolated: the cycle whose input was handed over last

    public HostBlock(int bridgeId, bool stereo) : base(stereo ? StereoInfo : MonoInfo)
    {
        BridgeId = bridgeId;
        Stereo = stereo;
        _bridge = PluginBridges.Get(bridgeId);
    }

    public int BridgeId { get; }
    public bool Stereo { get; }

    /// <summary>Makes the engine's chain block for plugin specs (<c>"type": "plugin"</c> with a bridge id).</summary>
    public static HostBlock? TryCreate(BlockSpec spec) =>
        spec.Type == TypeId && spec.Bridge is { } id && !PluginBridges.Get(id).IsNull ? new HostBlock(id, spec.Stereo == true) : null;

    /// <summary>Whether this block can stay in a rebuilt chain for <paramref name="spec"/>.</summary>
    public bool Matches(BlockSpec spec) =>
        spec.Type == TypeId && spec.Bridge == BridgeId && (spec.Stereo == true) == Stereo;

    protected override int MaxProcessFrames => int.MaxValue;

    public override void Reset() => Volatile.Write(ref _bridge.Header.ResetRequested, 1);

    protected override void Process(float* left, float* right, int frames)
    {
        ref var h = ref _bridge.Header;
        if (Volatile.Read(ref h.Faulted) != 0) return; // pass through
        h.Cycles++;
        if (Volatile.Read(ref h.Mode) == (int)BridgeMode.Inline)
        {
            h.LatencyFrames = 0;
            var callback = PluginBridges.Callback;
            if (callback != null) callback(BridgeId, left, right, frames);
            return;
        }
        RunIsolated(ref h, left, right, frames);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RunIsolated(ref BridgeHeader h, float* left, float* right, int frames)
    {
        frames = Math.Min(frames, PluginBridge.MaxFrames);
        var bytes = frames * sizeof(float);
        var c = _cycle++;
        var k = (int)(c % PluginBridge.Slots);
        ref var slot = ref _bridge.Slot(k);

        // Hand this block over.
        Buffer.MemoryCopy(left, _bridge.InL(k), bytes, bytes);
        if (right != null) Buffer.MemoryCopy(right, _bridge.InR(k), bytes, bytes);
        slot.Frames = frames;
        slot.Stereo = right != null ? 1 : 0;
        Volatile.Write(ref slot.InSeq, c);
        Volatile.Write(ref h.Latest, c);
        PluginBridges.Wake();
        h.LatencyFrames = frames;

        // Play the previous block's result (or its dry input).
        var fedPrevious = _lastFed == c - 1;
        _lastFed = c;
        var p = (int)((c - 1 + PluginBridge.Slots) % PluginBridge.Slots);
        ref var prev = ref _bridge.Slot(p);
        if (!fedPrevious || prev.Frames != frames)
        {
            // First block after a start, a re-enable or a block-size change: there is no previous block to play
            // (its input wasn't kept), so one block of silence; the base class fades the block in anyway.
            new Span<float>(left, frames).Clear();
            if (right != null) new Span<float>(right, frames).Clear();
            return;
        }
        var ready = Volatile.Read(ref prev.OutSeq) == c - 1;
        if (!ready) h.Misses++;
        var srcL = ready ? _bridge.OutL(p) : _bridge.InL(p);
        var srcR = ready ? _bridge.OutR(p) : _bridge.InR(p);
        Buffer.MemoryCopy(srcL, left, bytes, bytes);
        if (right != null) Buffer.MemoryCopy(prev.Stereo != 0 ? srcR : srcL, right, bytes, bytes);
    }
}
