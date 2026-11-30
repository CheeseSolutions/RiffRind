using System.Numerics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Audio.Engine;

/// <summary>
/// Lock-free SPSC ring of floats in <b>native memory</b>, so producer and consumer can live in different
/// runtimes (the NativeAOT engine writes, the host app reads; ADR 0001). The layout is part of the C ABI:
/// <code>
///   0   int64 write index      (own cache line)
///   64  int64 read index       (own cache line)
///   128 int32 capacity (power of two), int32 reserved, int64 dropped samples
///   144 int64 time seq (seqlock)   152 int64 write index at the last block's start
///   160 int64 that block's cycle time (ns, CLOCK_MONOTONIC)   168 int32 sample rate   (ABI v8, engine taps)
///   192 float data[capacity]
/// </code>
/// Indices grow forever; position = index &amp; (capacity - 1). The writer drops what doesn't fit
/// (and counts it) instead of overwriting, so the reader never sees torn data.
/// </summary>
public readonly unsafe struct NativeFloatRing
{
    private const int WriteOffset = 0, ReadOffset = 64, CapacityOffset = 128, DroppedOffset = 136, DataOffset = 192;
    private const int TimeSeqOffset = 144, TimeIndexOffset = 152, TimeCycleOffset = 160, TimeRateOffset = 168;

    private readonly byte* _p;

    public NativeFloatRing(nint pointer) => _p = (byte*)pointer;

    public nint Pointer => (nint)_p;
    public bool IsNull => _p == null;

    /// <summary>Allocates a ring; free it with <see cref="Free"/>. Not for the audio thread.</summary>
    public static NativeFloatRing Allocate(int minimumCapacity)
    {
        var capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(minimumCapacity, 2));
        var p = (byte*)NativeMemory.AlignedAlloc((nuint)(DataOffset + capacity * sizeof(float)), 64);
        new Span<byte>(p, DataOffset).Clear();
        *(int*)(p + CapacityOffset) = capacity;
        return new NativeFloatRing((nint)p);
    }

    public void Free() => NativeMemory.AlignedFree(_p);

    /// <summary>Bytes a ring of <paramref name="capacity"/> (a power of two) samples takes.</summary>
    public static int SizeOf(int capacity) => DataOffset + capacity * sizeof(float);

    /// <summary>Sets up an empty ring in memory the caller owns (64-byte aligned, <see cref="SizeOf"/> bytes).</summary>
    public static NativeFloatRing InitAt(byte* memory, int capacity)
    {
        if (!BitOperations.IsPow2(capacity)) throw new ArgumentOutOfRangeException(nameof(capacity), "power of two");
        new Span<byte>(memory, DataOffset).Clear();
        *(int*)(memory + CapacityOffset) = capacity;
        return new NativeFloatRing((nint)memory);
    }

    private ref long WriteIndex => ref *(long*)(_p + WriteOffset);
    private ref long ReadIndex => ref *(long*)(_p + ReadOffset);
    private float* Data => (float*)(_p + DataOffset);

    public int Capacity => *(int*)(_p + CapacityOffset);
    public long Dropped => Volatile.Read(ref *(long*)(_p + DroppedOffset));
    public int Count => (int)(Volatile.Read(ref WriteIndex) - Volatile.Read(ref ReadIndex));

    /// <summary>Producer. Never blocks or allocates. Returns how many samples were written.</summary>
    public int Write(ReadOnlySpan<float> samples)
    {
        var capacity = Capacity;
        var write = WriteIndex;
        var n = Math.Min(samples.Length, capacity - (int)(write - Volatile.Read(ref ReadIndex)));
        if (n < samples.Length) *(long*)(_p + DroppedOffset) += samples.Length - Math.Max(n, 0);
        if (n <= 0) return 0;
        var start = (int)(write & (capacity - 1));
        var first = Math.Min(n, capacity - start);
        samples[..first].CopyTo(new Span<float>(Data + start, first));
        samples[first..n].CopyTo(new Span<float>(Data, n - first));
        Volatile.Write(ref WriteIndex, write + n);
        return n;
    }

    /// <summary>Producer. Writes all of <paramref name="samples"/> or nothing (keeps interleaved frames whole).</summary>
    public bool TryWriteAll(ReadOnlySpan<float> samples)
    {
        if (Capacity - (int)(WriteIndex - Volatile.Read(ref ReadIndex)) < samples.Length)
        {
            *(long*)(_p + DroppedOffset) += samples.Length;
            return false;
        }
        Write(samples);
        return true;
    }

    /// <summary>Consumer: the index of the next sample <see cref="Read"/> returns (indices grow forever).</summary>
    public long ReadPosition => Volatile.Read(ref ReadIndex);

    /// <summary>
    /// Producer, before writing a block: the block about to be written starts at the current write index and belongs
    /// to the audio cycle at <paramref name="cycleNs"/>. Lets a reader time any sample (see <see cref="ReadTime"/>).
    /// </summary>
    public void PublishTime(long cycleNs, int sampleRate)
    {
        ref var seq = ref *(long*)(_p + TimeSeqOffset);
        Volatile.Write(ref seq, seq + 1); // odd: writing
        *(long*)(_p + TimeIndexOffset) = WriteIndex;
        *(long*)(_p + TimeCycleOffset) = cycleNs;
        *(int*)(_p + TimeRateOffset) = sampleRate;
        Volatile.Write(ref seq, seq + 1);
    }

    /// <summary>Consumer: the last published block start (seqlock read). <c>Rate</c> is 0 until a block was timed.</summary>
    public RingTime ReadTime()
    {
        ref var seq = ref *(long*)(_p + TimeSeqOffset);
        while (true)
        {
            var s1 = Volatile.Read(ref seq);
            if ((s1 & 1) != 0) { Thread.SpinWait(4); continue; }
            var time = new RingTime(Volatile.Read(ref *(long*)(_p + TimeIndexOffset)), Volatile.Read(ref *(long*)(_p + TimeCycleOffset)),
                Volatile.Read(ref *(int*)(_p + TimeRateOffset)));
            if (Volatile.Read(ref seq) == s1) return time;
        }
    }

    /// <summary>Consumer. Reads up to <c>destination.Length</c> samples; returns how many.</summary>
    public int Read(Span<float> destination)
    {
        var capacity = Capacity;
        var read = ReadIndex;
        var n = Math.Min(destination.Length, (int)(Volatile.Read(ref WriteIndex) - read));
        if (n <= 0) return 0;
        var start = (int)(read & (capacity - 1));
        var first = Math.Min(n, capacity - start);
        new ReadOnlySpan<float>(Data + start, first).CopyTo(destination);
        new ReadOnlySpan<float>(Data, n - first).CopyTo(destination[first..]);
        Volatile.Write(ref ReadIndex, read + n);
        return n;
    }

    /// <summary>Consumer. Discards samples so that at most <paramref name="keep"/> remain (catch up after a stall).</summary>
    public void SkipTo(int keep)
    {
        var excess = Count - keep;
        if (excess > 0) Volatile.Write(ref ReadIndex, ReadIndex + excess);
    }

    /// <summary>Consumer: drops up to <paramref name="count"/> of the oldest samples; returns how many were dropped.</summary>
    public int Discard(int count)
    {
        var n = Math.Clamp(count, 0, Count);
        if (n > 0) Volatile.Write(ref ReadIndex, ReadIndex + n);
        return n;
    }
}

/// <summary>
/// A timed block of a ring: the sample at <see cref="SampleIndex"/> starts the block of the audio cycle at
/// <see cref="CycleNs"/>. For a ring of <c>channels</c> interleaved channels, sample index <c>i</c> is frame
/// <c>(i - SampleIndex) / channels</c> of that block (negative: earlier blocks, valid while nothing was dropped).
/// </summary>
public readonly record struct RingTime(long SampleIndex, long CycleNs, int Rate)
{
    /// <summary>The cycle time of the block <paramref name="sampleIndex"/> is in, shifted by its frame offset (ns).</summary>
    public long TimeOf(long sampleIndex, int channels = 1) =>
        Rate <= 0 ? 0 : CycleNs + (long)Math.Round((double)(sampleIndex - SampleIndex) / channels / Rate * 1e9);
}
