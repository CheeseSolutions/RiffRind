using System.Numerics.Tensors;
namespace Fretbuzz.Dsp.Spectral;

/// <summary>
/// In-place iterative radix-2 complex FFT in double precision with precomputed twiddles, on managed arrays (analysis
/// off the audio thread; the audio path uses <see cref="Fft"/>). Allocation-free after construction.
/// </summary>
public sealed class FftDouble
{
    private readonly int _n;
    private readonly int[] _bitReverse;
    private readonly double[] _cos, _sin;

    public FftDouble(int size)
    {
        if (size < 2 || (size & (size - 1)) != 0) throw new ArgumentException("Size must be a power of two.", nameof(size));
        _n = size;
        _bitReverse = new int[size];
        var bits = System.Numerics.BitOperations.Log2((uint)size);
        for (var i = 0; i < size; i++)
        {
            var r = 0;
            for (var b = 0; b < bits; b++) r |= ((i >> b) & 1) << (bits - 1 - b);
            _bitReverse[i] = r;
        }
        _cos = new double[size / 2];
        _sin = new double[size / 2];
        for (var i = 0; i < size / 2; i++)
        {
            _cos[i] = Math.Cos(2 * Math.PI * i / size);
            _sin[i] = -Math.Sin(2 * Math.PI * i / size);
        }
    }

    public int Size => _n;

    /// <summary>Forward transform (e^{-i…}); <paramref name="inverse"/> uses e^{+i…} and scales by 1/N.</summary>
    public void Transform(Span<double> re, Span<double> im, bool inverse = false)
    {
        if (re.Length != _n || im.Length != _n) throw new ArgumentException("Buffer length must equal the FFT size.");
        for (var i = 0; i < _n; i++)
        {
            var j = _bitReverse[i];
            if (j > i)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
        var sign = inverse ? -1.0 : 1.0;
        for (var len = 2; len <= _n; len <<= 1)
        {
            var half = len / 2;
            var step = _n / len;
            for (var start = 0; start < _n; start += len)
            {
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
        if (inverse)
        {
            var scale = 1.0 / _n;
            TensorPrimitives.Multiply(re[.._n], scale, re[.._n]);
            TensorPrimitives.Multiply(im[.._n], scale, im[.._n]);
        }
    }
}
