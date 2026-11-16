using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fretbuzz.Dsp;

namespace Fretbuzz.Audio;

// The bridge between an engine chain block and a plugin that lives in the host runtime (ADR 0007).
// Engine (NativeAOT) and host (CoreCLR) share these native structures; both sides use this file.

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

    public static PluginBridge Allocate()
    {
        var bytes = (nuint)(DataOffset + Slots * Planes * MaxFrames * sizeof(float));
        var p = (byte*)NativeMemory.AlignedAlloc(bytes, 64);
        NativeMemory.Clear(p, bytes);
        var bridge = new PluginBridge((nint)p);
        bridge.Header.Latest = -1;
        for (var k = 0; k < Slots; k++) bridge.Slot(k).InSeq = bridge.Slot(k).OutSeq = -1;
        return bridge;
    }

    public void Free() => NativeMemory.AlignedFree(_p);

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
        var bytes = frames * sizeof(float);
        Buffer.MemoryCopy(InL(k), OutL(k), bytes, bytes);
        if (stereo) Buffer.MemoryCopy(InR(k), OutR(k), bytes, bytes);
        if (TakeResetRequest()) processor.Reset();
        processor.Process(OutL(k), stereo ? OutR(k) : null, frames);
        if (Volatile.Read(ref slot.InSeq) != latest) return false; // the engine reused the slot meanwhile: too late
        Volatile.Write(ref slot.OutSeq, latest);
        return true;
    }
}

/// <summary>What the host runs on a bridge's audio (in place). <c>right</c> is null for a mono signal.</summary>
public unsafe interface IBridgeProcessor
{
    void Process(float* left, float* right, int frames);
    void Reset();
}

/// <summary>Futex-style wait/wake on an int in memory shared by the two runtimes of this process.</summary>
public static unsafe class Futex
{
    [DllImport("libc", EntryPoint = "syscall")]
    private static extern long Syscall(long number, int* address, int op, int value, Timespec* timeout, nint address2, int value3);

    [DllImport("api-ms-win-core-synch-l1-2-0.dll")]
    private static extern int WaitOnAddress(void* address, void* compare, nint size, uint milliseconds);

    [DllImport("api-ms-win-core-synch-l1-2-0.dll")]
    private static extern void WakeByAddressAll(void* address);

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec { public long Seconds, Nanoseconds; }

    private const int FutexWaitPrivate = 128, FutexWakePrivate = 129;
    private static readonly long SysFutex = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 98 : 202;

    /// <summary>Wakes every waiter on <paramref name="address"/>. Doesn't block (fine on the audio thread).</summary>
    public static void Wake(int* address)
    {
        if (OperatingSystem.IsLinux()) Syscall(SysFutex, address, FutexWakePrivate, int.MaxValue, null, 0, 0);
        else if (OperatingSystem.IsWindows()) WakeByAddressAll(address);
    }

    /// <summary>Sleeps while <c>*address == expected</c>, at most <paramref name="timeoutMs"/>. Spurious wakes happen.</summary>
    public static void Wait(int* address, int expected, int timeoutMs)
    {
        if (OperatingSystem.IsLinux())
        {
            var ts = new Timespec { Seconds = timeoutMs / 1000, Nanoseconds = timeoutMs % 1000 * 1_000_000L };
            Syscall(SysFutex, address, FutexWaitPrivate, expected, &ts, 0, 0);
        }
        else if (OperatingSystem.IsWindows()) WaitOnAddress(address, &expected, sizeof(int), (uint)timeoutMs);
        else Thread.Sleep(1); // macOS: stub (polling)
    }
}

/// <summary>
/// Engine side: the bridges of plugin blocks, the worker signal and the inline callback. Bridges are created and
/// destroyed by the host on control threads; the audio thread only reads the table.
/// </summary>
public static unsafe class PluginBridges
{
    public const int MaxBridges = 32;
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

    /// <summary>Makes the engine's chain blocks for plugin specs (<c>"type": "plugin"</c> with a bridge id).</summary>
    public static Effect? CreateBlock(BlockSpec spec) =>
        spec.Type == HostBlock.TypeId && spec.Bridge is { } id && !Get(id).IsNull ? new HostBlock(id, spec.Stereo == true) : null;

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
    public const string TypeId = "plugin";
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

    public override bool CanReuseFor(BlockSpec spec) =>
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
