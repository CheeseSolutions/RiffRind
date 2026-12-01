using System.Numerics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Audio.Engine;

/// <summary>A note event as the engine takes it: a key of <see cref="Pitch"/> (MIDI) went down with
/// <see cref="Velocity"/> (1–127) or up (0), at <see cref="TimeNs"/> (CLOCK_MONOTONIC; kept for scheduling inside a
/// block, unused so far: an event sounds from the start of the next block).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeNote
{
    public int Pitch;
    public int Velocity;
    public long TimeNs;
}

/// <summary>
/// Lock-free SPSC ring of note events in native memory: the host writes what is played, the engine's audio thread
/// reads it at the top of every block (ADR 0023). The layout is part of the C ABI (version 12):
/// <code>
///   0   int64 write index   (own cache line)
///   64  int64 read index    (own cache line)
///   128 int32 capacity (power of two), int32 reserved, int64 dropped events
///   192 NativeNote data[capacity]   (16 bytes each)
/// </code>
/// One producer thread at a time. An event that doesn't fit is dropped and counted.
/// </summary>
public readonly unsafe struct NativeNoteRing
{
    private const int WriteOffset = 0, ReadOffset = 64, CapacityOffset = 128, DroppedOffset = 136, DataOffset = 192;

    private readonly byte* _p;

    public NativeNoteRing(nint pointer) => _p = (byte*)pointer;

    public nint Pointer => (nint)_p;
    public bool IsNull => _p == null;

    /// <summary>Allocates a ring; free it with <see cref="Free"/>. Not for the audio thread.</summary>
    public static NativeNoteRing Allocate(int minimumCapacity)
    {
        var capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(minimumCapacity, 2));
        var p = (byte*)NativeMemory.AlignedAlloc((nuint)(DataOffset + capacity * sizeof(NativeNote)), 64);
        new Span<byte>(p, DataOffset).Clear();
        *(int*)(p + CapacityOffset) = capacity;
        return new NativeNoteRing((nint)p);
    }

    public void Free() => NativeMemory.AlignedFree(_p);

    private ref long WriteIndex => ref *(long*)(_p + WriteOffset);
    private ref long ReadIndex => ref *(long*)(_p + ReadOffset);
    private NativeNote* Data => (NativeNote*)(_p + DataOffset);

    public int Capacity => *(int*)(_p + CapacityOffset);
    public long Dropped => Volatile.Read(ref *(long*)(_p + DroppedOffset));
    public int Count => (int)(Volatile.Read(ref WriteIndex) - Volatile.Read(ref ReadIndex));

    /// <summary>Producer. Never blocks or allocates; false when the ring is full (the event is dropped).</summary>
    public bool Write(in NativeNote note)
    {
        var capacity = Capacity;
        var write = WriteIndex;
        if (write - Volatile.Read(ref ReadIndex) >= capacity)
        {
            *(long*)(_p + DroppedOffset) += 1;
            return false;
        }
        Data[write & (capacity - 1)] = note;
        Volatile.Write(ref WriteIndex, write + 1);
        return true;
    }

    /// <summary>Consumer. The oldest event, if there is one.</summary>
    public bool Read(out NativeNote note)
    {
        var read = ReadIndex;
        if (Volatile.Read(ref WriteIndex) - read <= 0)
        {
            note = default;
            return false;
        }
        note = Data[read & (Capacity - 1)];
        Volatile.Write(ref ReadIndex, read + 1);
        return true;
    }
}
