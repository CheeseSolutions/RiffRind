using System.Numerics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Engine.Core;

/// <summary>
/// Lock-free single-producer / single-consumer ring buffer of unmanaged items.
/// One thread may call <see cref="Write"/> and one other thread may call <see cref="Read"/>.
/// Neither call allocates, locks or blocks, so the audio thread can be either side.
/// </summary>
public sealed class SpscRingBuffer<T> where T : unmanaged
{
    private readonly T[] _buffer;
    private readonly int _mask;
    private RingIndices _indices;

    /// <param name="minimumCapacity">Rounded up to the next power of two.</param>
    public SpscRingBuffer(int minimumCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumCapacity, 1);
        var capacity = (int)BitOperations.RoundUpToPowerOf2((uint)minimumCapacity);
        // Pinned so that the producer's view can also be handed to native code if needed.
        _buffer = GC.AllocateArray<T>(capacity, pinned: true);
        _mask = capacity - 1;
    }

    public int Capacity => _buffer.Length;

    /// <summary>Items available to the consumer. Exact on the consumer thread, a lower bound elsewhere.</summary>
    public int Count => (int)(Volatile.Read(ref _indices.Write) - Volatile.Read(ref _indices.Read));

    /// <summary>Free space for the producer. Exact on the producer thread, a lower bound elsewhere.</summary>
    public int Free => Capacity - Count;

    /// <summary>Producer side. Writes as many items as fit and returns how many were written.</summary>
    public int Write(ReadOnlySpan<T> items)
    {
        var write = _indices.Write; // only the producer writes this index
        var read = Volatile.Read(ref _indices.Read);
        var n = Math.Min(items.Length, Capacity - (int)(write - read));
        if (n <= 0) return 0;

        var start = (int)write & _mask;
        var first = Math.Min(n, Capacity - start);
        items[..first].CopyTo(_buffer.AsSpan(start, first));
        items[first..n].CopyTo(_buffer.AsSpan(0, n - first));

        Volatile.Write(ref _indices.Write, write + n); // publish after the copy
        return n;
    }

    /// <summary>Consumer side. Reads up to <c>destination.Length</c> items and returns how many were read.</summary>
    public int Read(Span<T> destination)
    {
        var read = _indices.Read; // only the consumer writes this index
        var write = Volatile.Read(ref _indices.Write);
        var n = Math.Min(destination.Length, (int)(write - read));
        if (n <= 0) return 0;

        var start = (int)read & _mask;
        var first = Math.Min(n, Capacity - start);
        _buffer.AsSpan(start, first).CopyTo(destination);
        _buffer.AsSpan(0, n - first).CopyTo(destination[first..]);

        Volatile.Write(ref _indices.Read, read + n);
        return n;
    }

    /// <summary>Consumer side. Drops up to <paramref name="count"/> items and returns how many were dropped.</summary>
    public int Skip(int count)
    {
        var read = _indices.Read;
        var n = Math.Min(count, (int)(Volatile.Read(ref _indices.Write) - read));
        if (n <= 0) return 0;
        Volatile.Write(ref _indices.Read, read + n);
        return n;
    }
}

// Each index sits on its own cache line so producer and consumer don't false-share.
// (Kept outside the generic class: nested types of generics can't use explicit layout.)
[StructLayout(LayoutKind.Explicit, Size = 192)]
internal struct RingIndices
{
    [FieldOffset(64)] public long Write;
    [FieldOffset(128)] public long Read;
}
