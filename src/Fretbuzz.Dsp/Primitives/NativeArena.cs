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
/// and is gone the moment the old chain is disposed (ADR 0005).
/// </summary>
public sealed unsafe class NativeArena : IDisposable
{
    private readonly List<nint> _blocks = [];

    /// <summary><paramref name="count"/> zeroed floats, valid until <see cref="Dispose"/>.</summary>
    public float* Floats(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var bytes = (nuint)Math.Max(1, count) * sizeof(float);
        var p = NativeMemory.AlignedAlloc(bytes, 64);
        NativeMemory.Clear(p, bytes);
        _blocks.Add((nint)p);
        return (float*)p;
    }

    public void Dispose()
    {
        foreach (var p in _blocks) NativeMemory.AlignedFree((void*)p);
        _blocks.Clear();
    }
}
