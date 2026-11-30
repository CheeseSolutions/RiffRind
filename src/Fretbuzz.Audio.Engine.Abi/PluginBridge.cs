using System.Runtime.InteropServices;

namespace Fretbuzz.Audio.Engine;

/// <summary>How a plugin block runs.</summary>
public enum BridgeMode
{
    /// <summary>On the host's worker thread, one engine cycle later. A host GC pause can't stall the engine.</summary>
    Isolated = 0,
    /// <summary>Called on the audio thread: no added latency, but a host GC pause stalls the engine.</summary>
    Inline = 1,
}

[StructLayout(LayoutKind.Sequential)]
public struct BridgeHeader
{
    /// <summary>Host → engine: <see cref="BridgeMode"/>.</summary>
    public int Mode;
    /// <summary>Host → engine: the plugin failed; the block passes its input through.</summary>
    public int Faulted;
    /// <summary>Engine → host: clear the plugin's state before the next block (the block was re-enabled).</summary>
    public int ResetRequested;
    /// <summary>Engine → host: latency the block adds now, in frames (0 inline).</summary>
    public int LatencyFrames;
    /// <summary>Engine: sequence number of the newest input slot (-1: none yet).</summary>
    public long Latest;
    /// <summary>Engine: blocks processed, and isolated blocks whose result wasn't ready in time (dry played instead).</summary>
    public long Cycles, Misses;
    private long _reserved0, _reserved1, _reserved2;
}

[StructLayout(LayoutKind.Sequential)]
public struct BridgeSlot
{
    /// <summary>Sequence number of the input in this slot (engine), and of the output (host, -1: none).</summary>
    public long InSeq, OutSeq;
    public int Frames;
    /// <summary>The input has a separate right channel.</summary>
    public int Stereo;
    private long _reserved;
}

/// <summary>Wakes the host's plugin worker. <see cref="Counter"/> changes on every isolated block.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct BridgeSignal
{
    public int Counter;
    /// <summary>The worker is (about to be) asleep: the engine must issue a wake.</summary>
    public int Waiting;
}

/// <summary>
/// One bridge in native memory: a header and <see cref="Slots"/> slots, each with planar input and output buffers of
/// <see cref="MaxFrames"/>. Isolated protocol: the engine fills slot <c>c % Slots</c> with cycle c's input and
/// publishes <c>InSeq = Latest = c</c>; the host processes the newest slot into its output and publishes
/// <c>OutSeq = c</c>; at cycle c + 1 the engine plays slot c's output if it's there, else slot c's input (dry). The
/// host re-checks <c>InSeq</c> after processing, so a slot the engine reused meanwhile is never published.
/// </summary>
public readonly unsafe struct PluginBridge
{
    public const int Slots = 4;
    public const int MaxFrames = 8192;
    private const int SlotsOffset = 64;
    private const int DataOffset = SlotsOffset + Slots * 32;
    private const int Planes = 4; // in L, in R, out L, out R

    private readonly byte* _p;
    public PluginBridge(nint pointer) => _p = (byte*)pointer;
    public nint Pointer => (nint)_p;
    public bool IsNull => _p == null;

    internal static PluginBridge Allocate()
    {
        var bytes = (nuint)(DataOffset + Slots * Planes * MaxFrames * sizeof(float));
        var p = (byte*)NativeMemory.AlignedAlloc(bytes, 64);
        NativeMemory.Clear(p, bytes);
        var bridge = new PluginBridge((nint)p);
        bridge.Header.Latest = -1;
        for (var k = 0; k < Slots; k++) bridge.Slot(k).InSeq = bridge.Slot(k).OutSeq = -1;
        return bridge;
    }

    internal void Free() => NativeMemory.AlignedFree(_p);

    public ref BridgeHeader Header => ref *(BridgeHeader*)_p;
    public ref BridgeSlot Slot(int k) => ref *(BridgeSlot*)(_p + SlotsOffset + k * 32);
    private float* Plane(int k, int plane) => (float*)(_p + DataOffset) + (k * Planes + plane) * MaxFrames;
    public float* InL(int k) => Plane(k, 0);
    public float* InR(int k) => Plane(k, 1);
    public float* OutL(int k) => Plane(k, 2);
    public float* OutR(int k) => Plane(k, 3);

    // ---------------- host side ----------------

    /// <summary>Host: true once if the engine asked for a reset (re-enabled block) since the last call.</summary>
    public bool TakeResetRequest() => Interlocked.Exchange(ref Header.ResetRequested, 0) != 0;

    /// <summary>
    /// Host worker: processes the newest input slot newer than <paramref name="served"/> (older ones are already too
    /// late) and publishes its output. Returns whether a block was published. No allocation.
    /// </summary>
    public bool ServeLatest<T>(ref long served, ref T processor) where T : struct, IBridgeProcessor
    {
        var latest = Volatile.Read(ref Header.Latest);
        if (latest <= served) return false;
        served = latest;
        var k = (int)(latest % Slots);
        ref var slot = ref Slot(k);
        if (Volatile.Read(ref slot.InSeq) != latest) return false;
        var frames = Math.Clamp(slot.Frames, 0, MaxFrames);
        var stereo = slot.Stereo != 0;
        Span<float> left = new(OutL(k), frames), right = stereo ? new(OutR(k), frames) : default;
        new Span<float>(InL(k), frames).CopyTo(left);
        if (stereo) new Span<float>(InR(k), frames).CopyTo(right);
        if (TakeResetRequest()) processor.Reset();
        processor.Process(left, right);
        if (Volatile.Read(ref slot.InSeq) != latest) return false; // the engine reused the slot meanwhile: too late
        Volatile.Write(ref slot.OutSeq, latest);
        return true;
    }
}

/// <summary>What the host runs on a bridge's audio (in place). <c>right</c> is empty for a mono signal.</summary>
public interface IBridgeProcessor
{
    void Process(Span<float> left, Span<float> right);
    void Reset();
}
