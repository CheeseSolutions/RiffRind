using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;

namespace RiffRind.Audio.Engine;

/// <summary>What the audio thread published about the song stream (see <see cref="SongStream.ReadClock"/>).</summary>
public readonly record struct SongClock(long CycleNs, long FramesBefore, int BlockFrames, int SampleRate, bool Active, long Underruns)
{
    /// <summary>Song frames played including the last block.</summary>
    public long FramesAfter => FramesBefore + BlockFrames;
}

/// <summary>
/// A song's backing audio on its way into the engine (M8): the app decodes and resamples it to the device rate
/// and writes interleaved stereo into the ring; the audio thread mixes it into the output on the engine's clock
/// and publishes how many frames it has played and when. Lives in <b>native memory</b> shared by both runtimes
/// (ADR 0001); the layout is part of the C ABI:
/// <code>
///   0   int32 magic 'FBS1'    4  int32 playing (app)    8 float gain (app, linear)
///   12  int32 busy            16 float current gain (consumer)
///   64  int64 seq (seqlock)   72 int64 frames before the last block   80 int64 cycle time (ns, CLOCK_MONOTONIC)
///   88  int32 block frames    92 int32 sample rate      96 int32 active   104 int64 underrun frames
///   128 stereo ring (<see cref="NativeFloatRing"/> layout)
/// </code>
/// One consumer at a time owns the ring's read side, taken with a try-only flag (<c>busy</c>): the audio thread
/// (<see cref="Mix"/>) or the app while it flushes (<see cref="Flush"/>). The audio thread never waits; if the
/// app holds the flag for the microseconds a flush takes, the song is silent for that one cycle.
/// </summary>
[SuppressMessage("Naming", "CA1711", Justification = "A stream of song audio to the engine, not a System.IO.Stream; the name is the ABI's.")]
public readonly unsafe struct SongStream
{
    public const int Magic = 0x31534246; // "FBS1"
    private const int PlayingOffset = 4, GainOffset = 8, BusyOffset = 12, CurrentGainOffset = 16;
    private const int SeqOffset = 64, BeforeOffset = 72, CycleOffset = 80, BlockOffset = 88, RateOffset = 92, ActiveOffset = 96, UnderrunOffset = 104;
    private const int RingOffset = 128;
    /// <summary>Largest block the audio thread mixes (larger callbacks mix in pieces).</summary>
    private const int Chunk = 1024;

    private readonly byte* _p;

    public SongStream(nint pointer) => _p = (byte*)pointer;

    public nint Pointer => (nint)_p;
    public bool IsNull => _p == null;
    public NativeFloatRing Ring => new((nint)(_p + RingOffset));

    /// <summary>Allocates a stream holding at least <paramref name="frames"/> stereo frames. Control thread.</summary>
    public static SongStream Allocate(int frames)
    {
        var capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(frames * 2, 4096));
        var p = (byte*)NativeMemory.AlignedAlloc((nuint)(RingOffset + NativeFloatRing.SizeOf(capacity)), 64);
        new Span<byte>(p, RingOffset).Clear();
        *(int*)p = Magic;
        *(float*)(p + GainOffset) = 1f;
        NativeFloatRing.InitAt(p + RingOffset, capacity);
        return new SongStream((nint)p);
    }

    public void Free() => NativeMemory.AlignedFree(_p);

    // ---------------- app side ----------------

    public bool Playing
    {
        get => Volatile.Read(ref *(int*)(_p + PlayingOffset)) != 0;
        set => Volatile.Write(ref *(int*)(_p + PlayingOffset), value ? 1 : 0);
    }

    /// <summary>Linear gain; changes are ramped over one block.</summary>
    public float Gain
    {
        get => Volatile.Read(ref *(float*)(_p + GainOffset));
        set => Volatile.Write(ref *(float*)(_p + GainOffset), value);
    }

    /// <summary>
    /// Drops everything buffered and restarts the frame count at 0 (seeking). Call with <see cref="Playing"/> false
    /// so nothing stale plays; takes the consumer flag for a few microseconds (spins while a callback holds it).
    /// </summary>
    public void Flush()
    {
        ref var busy = ref *(int*)(_p + BusyOffset);
        var spins = 0;
        while (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
            if (++spins > 64) Thread.Yield();
        Ring.Discard(int.MaxValue);
        Publish(cycleNs: 0, before: 0, block: 0, rate: Volatile.Read(ref *(int*)(_p + RateOffset)), active: false);
        *(float*)(_p + CurrentGainOffset) = 0f;
        Volatile.Write(ref busy, 0);
    }

    /// <summary>A consistent snapshot of the audio thread's clock (seqlock read).</summary>
    public SongClock ReadClock()
    {
        ref var seq = ref *(long*)(_p + SeqOffset);
        while (true)
        {
            var stamp = SeqLock.Begin(ref seq);
            var clock = new SongClock(
                Volatile.Read(ref *(long*)(_p + CycleOffset)), Volatile.Read(ref *(long*)(_p + BeforeOffset)),
                Volatile.Read(ref *(int*)(_p + BlockOffset)), Volatile.Read(ref *(int*)(_p + RateOffset)),
                Volatile.Read(ref *(int*)(_p + ActiveOffset)) != 0, Volatile.Read(ref *(long*)(_p + UnderrunOffset)));
            if (SeqLock.Same(ref seq, stamp)) return clock;
        }
    }

    // ---------------- audio thread ----------------

    private void Publish(long cycleNs, long before, int block, int rate, bool active)
    {
        ref var seq = ref *(long*)(_p + SeqOffset);
        SeqLock.Turn(ref seq);
        *(long*)(_p + CycleOffset) = cycleNs;
        *(long*)(_p + BeforeOffset) = before;
        *(int*)(_p + BlockOffset) = block;
        *(int*)(_p + RateOffset) = rate;
        *(int*)(_p + ActiveOffset) = active ? 1 : 0;
        SeqLock.Turn(ref seq);
    }

    /// <summary>
    /// Audio thread: adds the next song frames to the mix, as many as <paramref name="mixL"/> holds (fading on
    /// pause/resume and gain changes), and publishes the clock for this cycle. Never allocates, blocks or waits.
    /// </summary>
    public void Mix(Span<float> mixL, Span<float> mixR, int sampleRate, long cycleNs)
    {
        var frames = mixL.Length;
        mixR = mixR[..frames];
        ref var busy = ref *(int*)(_p + BusyOffset);
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return; // the app is flushing: skip one cycle
        var playing = Volatile.Read(ref *(int*)(_p + PlayingOffset)) != 0;
        var target = playing ? Volatile.Read(ref *(float*)(_p + GainOffset)) : 0f;
        var gain = *(float*)(_p + CurrentGainOffset);
        var before = *(long*)(_p + BeforeOffset) + *(int*)(_p + BlockOffset);
        if (!playing && gain == 0f)
        {
            // Paused: the ring keeps its contents; the clock stays where the last block left it.
            if (*(int*)(_p + ActiveOffset) != 0 || *(int*)(_p + RateOffset) != sampleRate) Publish(cycleNs, before, 0, sampleRate, active: false);
            Volatile.Write(ref busy, 0);
            return;
        }

        var ring = Ring;
        var step = (target - gain) / frames;
        var read = 0;
        Span<float> buffer = stackalloc float[Chunk * 2];
        for (var offset = 0; offset < frames; offset += Chunk)
        {
            var n = Math.Min(Chunk, frames - offset);
            var got = ring.Read(buffer[..(n * 2)]) / 2;
            var l = mixL.Slice(offset, got);
            var r = mixR.Slice(offset, got);
            for (var i = 0; i < l.Length; i++)
            {
                gain += step;
                l[i] += buffer[2 * i] * gain;
                r[i] += buffer[2 * i + 1] * gain;
            }
            gain += step * (n - got);
            read += got;
            if (got < n)
            {
                if (playing) *(long*)(_p + UnderrunOffset) += frames - offset - got;
                break;
            }
        }
        *(float*)(_p + CurrentGainOffset) = target;
        Publish(cycleNs, before, read, sampleRate, active: playing);
        Volatile.Write(ref busy, 0);
    }
}
