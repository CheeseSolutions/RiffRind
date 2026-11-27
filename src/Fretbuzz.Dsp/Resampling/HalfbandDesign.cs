
namespace Fretbuzz.Dsp.Resampling;

/// <summary>
/// Polyphase IIR half-band filter coefficients (two allpass chains), designed for a given number of coefficients
/// and transition bandwidth, after the elliptic design used by Laurent de Soras' HIIR (WTFPL).
/// Very low latency (a few samples) compared to an FIR of the same attenuation.
/// </summary>
internal static class HalfbandDesign
{
    /// <param name="transition">Transition width relative to the higher sample rate (0..0.5): passband ends at (0.25 − t)·Fs.</param>
    public static float[] Coefficients(int count, double transition)
    {
        var (k, q) = TransitionParam(transition);
        var order = count * 2 + 1;
        var result = new float[count];
        for (var i = 0; i < count; i++) result[i] = (float)Coefficient(i, k, q, order);
        return result;
    }

    private static (double K, double Q) TransitionParam(double transition)
    {
        var k = Math.Tan((1 - transition * 2) * Math.PI / 4);
        k *= k;
        var kksqrt = Math.Pow(1 - k * k, 0.25);
        var e = 0.5 * (1 - kksqrt) / (1 + kksqrt);
        var e2 = e * e;
        var e4 = e2 * e2;
        var q = e * (1 + e4 * (2 + e4 * (15 + 150 * e4)));
        return (k, q);
    }

    private static double Coefficient(int index, double k, double q, int order)
    {
        var c = index + 1;
        var num = AccNum(q, order, c) * Math.Pow(q, 0.25);
        var den = AccDen(q, order, c) + 0.5;
        var ww = num / den;
        var wwsq = ww * ww;
        var x = Math.Sqrt((1 - wwsq * k) * (1 - wwsq / k)) / (1 + wwsq);
        return (1 - x) / (1 + x);
    }

    private static double AccNum(double q, int order, int c)
    {
        double acc = 0, term;
        var i = 0;
        var j = 1;
        do
        {
            term = Math.Pow(q, i * (i + 1)) * Math.Sin((i * 2 + 1) * c * Math.PI / order) * j;
            acc += term;
            j = -j;
            i++;
        } while (Math.Abs(term) > 1e-100 && i < 100);
        return acc;
    }

    private static double AccDen(double q, int order, int c)
    {
        double acc = 0, term;
        var i = 1;
        var j = -1;
        do
        {
            term = Math.Pow(q, i * i) * Math.Cos(i * 2 * c * Math.PI / order) * j;
            acc += term;
            j = -j;
            i++;
        } while (Math.Abs(term) > 1e-100 && i < 100);
        return acc;
    }
}
