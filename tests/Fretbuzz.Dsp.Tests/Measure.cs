namespace Fretbuzz.Dsp.Tests;

internal static class Measure
{
    /// <summary>Amplitude of the component at <paramref name="hz"/> (Goertzel with a Hann window).</summary>
    public static double Amplitude(ReadOnlySpan<float> x, double hz, double rate)
    {
        double s1 = 0, s2 = 0, wsum = 0;
        var coeff = 2 * Math.Cos(2 * Math.PI * hz / rate);
        for (var i = 0; i < x.Length; i++)
        {
            var w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (x.Length - 1));
            wsum += w;
            var s = x[i] * w + coeff * s1 - s2;
            s2 = s1;
            s1 = s;
        }
        var power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
        return 2 * Math.Sqrt(Math.Max(0, power)) / wsum;
    }

    public static double Db(double amplitude) => 20 * Math.Log10(Math.Max(amplitude, 1e-12));

    public static float[] Sine(double hz, double rate, int n, double amplitude = 0.5)
    {
        var x = new float[n];
        for (var i = 0; i < n; i++) x[i] = (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / rate));
        return x;
    }

    public static double Rms(ReadOnlySpan<float> x)
    {
        double s = 0;
        foreach (var v in x) s += v * v;
        return Math.Sqrt(s / Math.Max(1, x.Length));
    }

    /// <summary>Largest sample-to-sample step (click detector).</summary>
    public static double MaxStep(ReadOnlySpan<float> x)
    {
        double m = 0;
        for (var i = 1; i < x.Length; i++) m = Math.Max(m, Math.Abs(x[i] - x[i - 1]));
        return m;
    }
}
