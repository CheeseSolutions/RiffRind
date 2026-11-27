using System.Numerics;
using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Spectral;

/// <summary>
/// Zero-latency uniformly partitioned convolution (overlap-save, frequency-domain delay line), for cabinet IRs.
/// Process blocks of exactly <see cref="BlockSize"/> frames: the output of a block depends on that block's input
/// (no added latency). Cost per block: one forward and one inverse FFT of 2·B, plus P complex multiply-adds per
/// bin for P = ⌈IR / B⌉ partitions. All memory is native (<see cref="NativeArena"/> says why) and allocated up front.
/// </summary>
public sealed unsafe class Convolver : IDisposable
{
    public int BlockSize { get; }
    public int Partitions { get; }
    private readonly int _n, _bins;              // FFT size 2B; bins stored (the full complex spectrum, padded to 8)
    private readonly Fft<float> _fft;
    private readonly NativeBuffer _irRe, _irIm;  // [P][bins]
    private readonly NativeBuffer _fdlRe, _fdlIm; // [P][bins]: spectra of the last P input frames (ring)
    private readonly NativeBuffer _re, _im;      // FFT work
    private readonly NativeBuffer _accRe, _accIm; // [bins]
    private readonly NativeBuffer _last;         // the previous input block [B]
    private int _head;                           // FDL slot of the newest spectrum
    private readonly NativeArena _memory = new();

    public Convolver(ReadOnlySpan<float> impulse, int blockSize)
    {
        if (!BitOperations.IsPow2(blockSize) || blockSize < 4) throw new ArgumentOutOfRangeException(nameof(blockSize));
        BlockSize = blockSize;
        _n = 2 * blockSize;
        _bins = _n;
        Partitions = Math.Max(1, (impulse.Length + blockSize - 1) / blockSize);
        _fft = new Fft<float>(_n);
        _irRe = _memory.Floats(Partitions * _bins); _irIm = _memory.Floats(Partitions * _bins);
        _fdlRe = _memory.Floats(Partitions * _bins); _fdlIm = _memory.Floats(Partitions * _bins);
        _re = _memory.Floats(_n); _im = _memory.Floats(_n); _accRe = _memory.Floats(_bins); _accIm = _memory.Floats(_bins);
        _last = _memory.Floats(blockSize);

        // Partition spectra: each IR slice zero-padded to 2B. 1/N of the inverse is folded in here.
        var scale = 1f / _n;
        Span<float> re = _re, im = _im;
        for (var p = 0; p < Partitions; p++)
        {
            re.Clear();
            im.Clear();
            var slice = impulse[Math.Min(p * blockSize, impulse.Length)..Math.Min((p + 1) * blockSize, impulse.Length)];
            for (var i = 0; i < slice.Length; i++) re[i] = slice[i] * scale;
            _fft.Forward(re, im);
            re[.._bins].CopyTo(Spectrum(_irRe, p));
            im[.._bins].CopyTo(Spectrum(_irIm, p));
        }
    }

    /// <summary>Partition (or FDL slot) <paramref name="p"/> of a [P][bins] buffer.</summary>
    private Span<float> Spectrum(NativeBuffer buffer, int p) => buffer.Slice(p * _bins, _bins);

    public void Reset()
    {
        _fdlRe.Span.Clear();
        _fdlIm.Span.Clear();
        _last.Span.Clear();
    }

    /// <summary>Convolves one block of <see cref="BlockSize"/> frames (may be in place).</summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var b = BlockSize;
        if (input.Length != b || output.Length != b) throw new ArgumentException($"Blocks are {b} frames.");
        Span<float> re = _re, im = _im, accRe = _accRe, accIm = _accIm;

        // Overlap-save input: [previous block, this block].
        _last.Span.CopyTo(re);
        input.CopyTo(re[b..]);
        input.CopyTo(_last);
        im.Clear();
        _fft.Forward(re, im);

        // Newest spectrum into the delay line.
        _head = _head == 0 ? Partitions - 1 : _head - 1;
        re[.._bins].CopyTo(Spectrum(_fdlRe, _head));
        im[.._bins].CopyTo(Spectrum(_fdlIm, _head));

        // acc = Σ_p X[t−p] · H[p]
        accRe.Clear();
        accIm.Clear();
        float* xr = _fdlRe.Pointer, xi = _fdlIm.Pointer, hr = _irRe.Pointer, hi = _irIm.Pointer, ar = _accRe.Pointer, ai = _accIm.Pointer;
        for (var p = 0; p < Partitions; p++)
        {
            var slot = _head + p;
            if (slot >= Partitions) slot -= Partitions;
            var x = slot * _bins;
            var h = p * _bins;
            ComplexMac(xr + x, xi + x, hr + h, hi + h, ar, ai, _bins);
        }

        // Back to time; the second half is the valid (non-aliased) part.
        _fft.Inverse(accRe, accIm, scale: false);
        accRe.Slice(b, b).CopyTo(output);
    }

    /// <summary>
    /// a += x · h over <paramref name="n"/> bins of split complex arrays. <see cref="Vector{T}"/> is the widest the CPU
    /// does (AVX2 or NEON). Pointers into the arena's buffers: spans (per-partition slices) and refs measured 5–8 %
    /// slower with long IRs (fbbench conv 500).
    /// </summary>
    private static void ComplexMac(float* xr, float* xi, float* hr, float* hi, float* ar, float* ai, int n)
    {
        var i = 0;
        var w = Vector<float>.Count;
        for (; i + w <= n; i += w)
        {
            var a = Vector.Load(xr + i); var b = Vector.Load(xi + i);
            var c = Vector.Load(hr + i); var d = Vector.Load(hi + i);
            Vector.FusedMultiplyAdd(a, c, Vector.FusedMultiplyAdd(-b, d, Vector.Load(ar + i))).Store(ar + i);
            Vector.FusedMultiplyAdd(a, d, Vector.FusedMultiplyAdd(b, c, Vector.Load(ai + i))).Store(ai + i);
        }
        for (; i < n; i++)
        {
            ar[i] += xr[i] * hr[i] - xi[i] * hi[i];
            ai[i] += xr[i] * hi[i] + xi[i] * hr[i];
        }
    }

    public void Dispose() => _memory.Dispose();
}
