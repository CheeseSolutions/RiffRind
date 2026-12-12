using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RiffRind.Dsp.Spectral;

/// <summary>
/// In-place iterative radix-2 complex FFT on split real/imaginary spans, in <c>float</c> (the convolver on the audio
/// thread) or <c>double</c> (analysis). Twiddles and the bit reversal are computed once; transforms don't allocate
/// and keep no state, so one instance can serve several threads.
/// </summary>
public sealed class Fft<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly T[] _cos, _sin;
    private readonly int[] _bitReverse;
    private readonly T _scale;

    public int Size { get; }

    public Fft(int size)
    {
        if (!BitOperations.IsPow2(size) || size < 4) throw new ArgumentOutOfRangeException(nameof(size), "Size must be a power of two, at least 4.");
        Size = size;
        _scale = T.One / T.CreateChecked(size);
        _cos = new T[size / 2];
        _sin = new T[size / 2];
        for (var i = 0; i < size / 2; i++)
        {
            _cos[i] = T.CreateTruncating(Math.Cos(2 * Math.PI * i / size));
            _sin[i] = T.CreateTruncating(-Math.Sin(2 * Math.PI * i / size));
        }
        _bitReverse = new int[size];
        var bits = BitOperations.Log2((uint)size);
        for (var i = 0; i < size; i++) _bitReverse[i] = (int)(ReverseBits((uint)i) >> (32 - bits));
    }

    /// <summary>Forward transform (e^−iωt).</summary>
    public void Forward(Span<T> re, Span<T> im) => Transform(re, im, T.One);

    /// <summary>
    /// Inverse transform (e^+iωt), scaled by 1/N so that <c>Inverse(Forward(x)) == x</c>. Without
    /// <paramref name="scale"/> the caller folds 1/N in elsewhere (the convolver does, into its IR spectra).
    /// </summary>
    public void Inverse(Span<T> re, Span<T> im, bool scale = true)
    {
        Transform(re, im, T.NegativeOne);
        if (!scale) return;
        TensorPrimitives.Multiply(re, _scale, re);
        TensorPrimitives.Multiply(im, _scale, im);
    }

    private void Transform(Span<T> reSpan, Span<T> imSpan, T sign)
    {
        var n = Size;
        if (reSpan.Length != n || imSpan.Length != n) throw new ArgumentException($"Buffers must hold exactly {n} values.");
        // Checked once above: the butterflies index through refs, without a bounds check per access.
        ref var re = ref MemoryMarshal.GetReference(reSpan);
        ref var im = ref MemoryMarshal.GetReference(imSpan);
        ref var cos = ref MemoryMarshal.GetArrayDataReference(_cos);
        ref var sin = ref MemoryMarshal.GetArrayDataReference(_sin);
        ref var reverse = ref MemoryMarshal.GetArrayDataReference(_bitReverse);
        for (var i = 0; i < n; i++)
        {
            var j = Unsafe.Add(ref reverse, i);
            if (j <= i) continue;
            ref T ri = ref Unsafe.Add(ref re, i), rj = ref Unsafe.Add(ref re, j);
            ref T ii = ref Unsafe.Add(ref im, i), ij = ref Unsafe.Add(ref im, j);
            (ri, rj) = (rj, ri);
            (ii, ij) = (ij, ii);
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var half = len >> 1;
            var step = n / len;
            for (var start = 0; start < n; start += len)
            {
                for (var k = 0; k < half; k++)
                {
                    var wr = Unsafe.Add(ref cos, k * step);
                    var wi = sign * Unsafe.Add(ref sin, k * step);
                    ref var ar = ref Unsafe.Add(ref re, start + k);
                    ref var ai = ref Unsafe.Add(ref im, start + k);
                    ref var br = ref Unsafe.Add(ref ar, half);
                    ref var bi = ref Unsafe.Add(ref ai, half);
                    var tr = br * wr - bi * wi;
                    var ti = br * wi + bi * wr;
                    br = ar - tr;
                    bi = ai - ti;
                    ar += tr;
                    ai += ti;
                }
            }
        }
    }

    private static uint ReverseBits(uint v)
    {
        v = ((v >> 1) & 0x55555555) | ((v & 0x55555555) << 1);
        v = ((v >> 2) & 0x33333333) | ((v & 0x33333333) << 2);
        v = ((v >> 4) & 0x0F0F0F0F) | ((v & 0x0F0F0F0F) << 4);
        v = ((v >> 8) & 0x00FF00FF) | ((v & 0x00FF00FF) << 8);
        return (v >> 16) | (v << 16);
    }
}
