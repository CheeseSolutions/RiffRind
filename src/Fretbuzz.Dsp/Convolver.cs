using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Fretbuzz.Dsp;

/// <summary>In-place iterative radix-2 complex FFT on split real/imaginary arrays (precomputed tables, no allocation).</summary>
public sealed unsafe class Fft : IDisposable
{
    public int Size { get; }
    private readonly float* _cos, _sin;
    private readonly int* _bitReverse;

    public Fft(int size)
    {
        if (!BitOperations.IsPow2(size) || size < 4) throw new ArgumentOutOfRangeException(nameof(size));
        Size = size;
        _cos = (float*)NativeMemory.Alloc((nuint)(size / 2 * sizeof(float)));
        _sin = (float*)NativeMemory.Alloc((nuint)(size / 2 * sizeof(float)));
        _bitReverse = (int*)NativeMemory.Alloc((nuint)(size * sizeof(int)));
        for (var i = 0; i < size / 2; i++)
        {
            _cos[i] = (float)Math.Cos(2 * Math.PI * i / size);
            _sin[i] = (float)-Math.Sin(2 * Math.PI * i / size);
        }
        var bits = BitOperations.Log2((uint)size);
        for (var i = 0; i < size; i++) _bitReverse[i] = (int)(ReverseBits((uint)i) >> (32 - bits));
    }

    private static uint ReverseBits(uint v)
    {
        v = ((v >> 1) & 0x55555555) | ((v & 0x55555555) << 1);
        v = ((v >> 2) & 0x33333333) | ((v & 0x33333333) << 2);
        v = ((v >> 4) & 0x0F0F0F0F) | ((v & 0x0F0F0F0F) << 4);
        v = ((v >> 8) & 0x00FF00FF) | ((v & 0x00FF00FF) << 8);
        return (v >> 16) | (v << 16);
    }

    /// <summary>Forward transform (e^−iωt); <paramref name="inverse"/> uses e^+iωt and does not scale.</summary>
    public void Transform(float* re, float* im, bool inverse = false)
    {
        var n = Size;
        for (var i = 0; i < n; i++)
        {
            var j = _bitReverse[i];
            if (j <= i) continue;
            (re[i], re[j]) = (re[j], re[i]);
            (im[i], im[j]) = (im[j], im[i]);
        }
        var sign = inverse ? -1f : 1f;
        for (var len = 2; len <= n; len <<= 1)
        {
            var half = len >> 1;
            var step = n / len;
            for (var start = 0; start < n; start += len)
                for (var k = 0; k < half; k++)
                {
                    var wr = _cos[k * step];
                    var wi = sign * _sin[k * step];
                    var a = start + k;
                    var b = a + half;
                    var tr = re[b] * wr - im[b] * wi;
                    var ti = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                }
        }
    }

    public void Dispose()
    {
        NativeMemory.Free(_cos);
        NativeMemory.Free(_sin);
        NativeMemory.Free(_bitReverse);
    }
}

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
    private readonly Fft _fft;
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
        _fft = new Fft(_n);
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

        // Partition spectra: each IR slice zero-padded to 2B. 1/N for the unscaled inverse is folded in here.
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
            _fft.Transform(_re, _im);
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
        _fft.Transform(_re, _im);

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
        _fft.Transform(_accRe, _accIm, inverse: true);
        Buffer.MemoryCopy(_accRe + b, output, b * sizeof(float), b * sizeof(float));
    }

    private static void ComplexMac(float* xr, float* xi, float* hr, float* hi, float* ar, float* ai, int n)
    {
        var i = 0;
        if (Vector256.IsHardwareAccelerated)
            for (; i + 8 <= n; i += 8)
            {
                var a = Vector256.Load(xr + i); var bb = Vector256.Load(xi + i);
                var c = Vector256.Load(hr + i); var d = Vector256.Load(hi + i);
                Vector256.FusedMultiplyAdd(a, c, Vector256.FusedMultiplyAdd(-bb, d, Vector256.Load(ar + i))).Store(ar + i);
                Vector256.FusedMultiplyAdd(a, d, Vector256.FusedMultiplyAdd(bb, c, Vector256.Load(ai + i))).Store(ai + i);
            }
        else if (Vector128.IsHardwareAccelerated)
            for (; i + 4 <= n; i += 4)
            {
                var a = Vector128.Load(xr + i); var bb = Vector128.Load(xi + i);
                var c = Vector128.Load(hr + i); var d = Vector128.Load(hi + i);
                (Vector128.Load(ar + i) + a * c - bb * d).Store(ar + i);
                (Vector128.Load(ai + i) + a * d + bb * c).Store(ai + i);
            }
        for (; i < n; i++)
        {
            ar[i] += xr[i] * hr[i] - xi[i] * hi[i];
            ai[i] += xr[i] * hi[i] + xi[i] * hr[i];
        }
    }

    public void Dispose()
    {
        _fft.Dispose();
        foreach (var p in new[] { (nint)_irRe, (nint)_irIm, (nint)_fdlRe, (nint)_fdlIm, (nint)_re, (nint)_im, (nint)_accRe, (nint)_accIm, (nint)_last })
            NativeMemory.AlignedFree((void*)p);
    }
}
