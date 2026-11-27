using System.Numerics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Dsp.Spectral;

/// <summary>
/// Zero-latency uniformly partitioned convolution (overlap-save, frequency-domain delay line), for cabinet IRs.
/// Process blocks of exactly <see cref="BlockSize"/> frames: the output of a block depends on that block's input
/// (no added latency). Cost per block: one forward and one inverse FFT of 2·B, plus P complex multiply-adds per
/// bin for P = ⌈IR / B⌉ partitions. All memory is native and allocated up front.
/// </summary>
public sealed unsafe class Convolver : IDisposable
{
    public int BlockSize { get; }
    public int Partitions { get; }
    private readonly int _n, _bins;            // FFT size 2B; bins stored (the full complex spectrum, padded to 8)
    private readonly Fft<float> _fft;
    private readonly float* _irRe, _irIm;      // [P][bins]
    private readonly float* _fdlRe, _fdlIm;    // [P][bins]: spectra of the last P input frames (ring)
    private readonly float* _re, _im;          // FFT work
    private readonly float* _accRe, _accIm;    // [bins]
    private readonly float* _last;             // the previous input block [B]
    private int _head;                         // FDL slot of the newest spectrum

    public Convolver(ReadOnlySpan<float> impulse, int blockSize)
    {
        if (!BitOperations.IsPow2(blockSize) || blockSize < 4) throw new ArgumentOutOfRangeException(nameof(blockSize));
        BlockSize = blockSize;
        _n = 2 * blockSize;
        _bins = _n;
        Partitions = Math.Max(1, (impulse.Length + blockSize - 1) / blockSize);
        _fft = new Fft<float>(_n);
        float* A(int count)
        {
            var p = (float*)NativeMemory.AlignedAlloc((nuint)(count * sizeof(float)), 64);
            new Span<float>(p, count).Clear();
            return p;
        }
        _irRe = A(Partitions * _bins); _irIm = A(Partitions * _bins);
        _fdlRe = A(Partitions * _bins); _fdlIm = A(Partitions * _bins);
        _re = A(_n); _im = A(_n); _accRe = A(_bins); _accIm = A(_bins);
        _last = A(blockSize);

        // Partition spectra: each IR slice zero-padded to 2B. 1/N of the inverse is folded in here.
        var scale = 1f / _n;
        for (var p = 0; p < Partitions; p++)
        {
            new Span<float>(_re, _n).Clear();
            new Span<float>(_im, _n).Clear();
            for (var i = 0; i < blockSize; i++)
            {
                var k = p * blockSize + i;
                if (k < impulse.Length) _re[i] = impulse[k] * scale;
            }
            _fft.Forward(new Span<float>(_re, _n), new Span<float>(_im, _n));
            Buffer.MemoryCopy(_re, _irRe + p * _bins, _bins * sizeof(float), _bins * sizeof(float));
            Buffer.MemoryCopy(_im, _irIm + p * _bins, _bins * sizeof(float), _bins * sizeof(float));
        }
    }

    public void Reset()
    {
        new Span<float>(_fdlRe, Partitions * _bins).Clear();
        new Span<float>(_fdlIm, Partitions * _bins).Clear();
        new Span<float>(_last, BlockSize).Clear();
    }

    /// <summary>Convolves one block of <see cref="BlockSize"/> frames (may be in place).</summary>
    public void Process(float* input, float* output)
    {
        var b = BlockSize;
        // Overlap-save input: [previous block, this block].
        Buffer.MemoryCopy(_last, _re, b * sizeof(float), b * sizeof(float));
        Buffer.MemoryCopy(input, _re + b, b * sizeof(float), b * sizeof(float));
        Buffer.MemoryCopy(input, _last, b * sizeof(float), b * sizeof(float));
        new Span<float>(_im, _n).Clear();
        _fft.Forward(new Span<float>(_re, _n), new Span<float>(_im, _n));

        // Newest spectrum into the delay line.
        _head = _head == 0 ? Partitions - 1 : _head - 1;
        Buffer.MemoryCopy(_re, _fdlRe + _head * _bins, _bins * sizeof(float), _bins * sizeof(float));
        Buffer.MemoryCopy(_im, _fdlIm + _head * _bins, _bins * sizeof(float), _bins * sizeof(float));

        // acc = Σ_p X[t−p] · H[p]
        new Span<float>(_accRe, _bins).Clear();
        new Span<float>(_accIm, _bins).Clear();
        for (var p = 0; p < Partitions; p++)
        {
            var slot = _head + p;
            if (slot >= Partitions) slot -= Partitions;
            ComplexMac(_fdlRe + slot * _bins, _fdlIm + slot * _bins, _irRe + p * _bins, _irIm + p * _bins, _accRe, _accIm, _bins);
        }

        // Back to time; the second half is the valid (non-aliased) part.
        _fft.Inverse(new Span<float>(_accRe, _n), new Span<float>(_accIm, _n), scale: false);
        Buffer.MemoryCopy(_accRe + b, output, b * sizeof(float), b * sizeof(float));
    }

    /// <summary>a += x · h over split complex arrays. <see cref="Vector{T}"/> is the widest the CPU does (AVX2 or NEON).</summary>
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

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var p in new[] { (nint)_irRe, (nint)_irIm, (nint)_fdlRe, (nint)_fdlIm, (nint)_re, (nint)_im, (nint)_accRe, (nint)_accIm, (nint)_last })
            NativeMemory.AlignedFree((void*)p);
    }
}
