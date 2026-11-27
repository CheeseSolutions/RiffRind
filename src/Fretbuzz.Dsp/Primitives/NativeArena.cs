using System.Runtime.InteropServices;

namespace Fretbuzz.Dsp.Primitives;

/// <summary>
/// DSP state in native memory: zeroed, 64-byte aligned (a cache line, so no SIMD load straddles two) and freed
/// together in <see cref="Dispose"/>. Allocate while building, never on the audio thread; not thread-safe.
///
/// Why not arrays: the engine runtime (ADR 0001) keeps the audio thread free of GC pauses only while its managed
/// heap stays small. Chains, NAM models and IRs are built inside that runtime whenever the player changes a tone.
/// Their buffers (a cab IR's spectra or a model's history are hundreds of KB) would be large-object-heap arrays, and
/// enough swaps would set off a gen2 collection that suspends the audio thread. Native memory leaves the heap small
/// and is gone the moment the old chain is disposed (ADR 0005). The memory is handed out as <see cref="NativeBuffer"/>s
/// and used through spans; only kernels inside this assembly take the pointer.
/// </summary>
internal sealed unsafe class NativeArena : IDisposable
{
    private readonly List<nint> _blocks = [];

    /// <summary><paramref name="count"/> zeroed floats, valid until <see cref="Dispose"/>.</summary>
    public NativeBuffer Floats(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var bytes = (nuint)Math.Max(1, count) * sizeof(float);
        var p = NativeMemory.AlignedAlloc(bytes, 64);
        NativeMemory.Clear(p, bytes);
        _blocks.Add((nint)p);
        return new NativeBuffer((float*)p, count);
    }

    public void Dispose()
    {
        foreach (var p in _blocks) NativeMemory.AlignedFree((void*)p);
        _blocks.Clear();
    }
}

/// <summary>
/// Floats owned by a <see cref="NativeArena"/>: a span that can live in a field. Valid until the arena is disposed.
/// </summary>
internal readonly unsafe struct NativeBuffer
{
    private readonly float* _p;

    internal NativeBuffer(float* p, int length)
    {
        _p = p;
        Length = length;
    }

    public int Length { get; }

    public Span<float> Span => new(_p, Length);

    public Span<float> Slice(int start, int length) => Span.Slice(start, length);

    public static implicit operator Span<float>(NativeBuffer buffer) => buffer.Span;
    public static implicit operator ReadOnlySpan<float>(NativeBuffer buffer) => buffer.Span;

    /// <summary>For the kernels that index without bounds checks (<c>WaveNet</c>, <c>DelayLine</c>).</summary>
    internal float* Pointer => _p;
}
