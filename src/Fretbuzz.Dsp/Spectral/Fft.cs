using System.Numerics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Dsp.Spectral;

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

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeMemory.Free(_cos);
        NativeMemory.Free(_sin);
        NativeMemory.Free(_bitReverse);
    }
}
