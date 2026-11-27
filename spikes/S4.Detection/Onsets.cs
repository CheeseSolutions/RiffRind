using Fretbuzz.Dsp.Spectral;

namespace S4.Detection;

/// <summary>Log spectral flux onset detection over a whole file (offline), with an adaptive threshold.</summary>
public static class Onsets
{
    public const int Hop = 256, Frame = 1024;

    /// <summary>Onset times (seconds) and the novelty curve's peak strength at each.</summary>
    public static (double Time, double Strength)[] Detect(float[] x, int rate, double delta = 0.08)
    {
        var fft = new Fft<double>(Frame);
        var re = new double[Frame];
        var im = new double[Frame];
        var frames = Math.Max(0, (x.Length - Frame) / Hop);
        var prev = new double[Frame / 2];
        var flux = new double[frames];
        for (var f = 0; f < frames; f++)
        {
            Array.Clear(im);
            for (var i = 0; i < Frame; i++) re[i] = x[f * Hop + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Frame - 1)));
            fft.Forward(re, im);
            double s = 0;
            for (var k = 2; k < Frame / 2; k++)
            {
                var mag = Math.Log(1 + 100 * Math.Sqrt(re[k] * re[k] + im[k] * im[k]));
                var d = mag - prev[k];
                if (d > 0) s += d;
                prev[k] = mag;
            }
            flux[f] = s;
        }
        // Normalize, then peaks above a local median + delta.
        var max = flux.Length > 0 ? flux.Max() : 1;
        for (var f = 0; f < frames; f++) flux[f] /= Math.Max(max, 1e-9);
        var result = new List<(double, double)>();
        var w = 8;
        var window = new double[2 * w + 1];
        for (var f = 1; f < frames - 1; f++)
        {
            if (flux[f] < flux[f - 1] || flux[f] < flux[f + 1]) continue;
            var n = 0;
            for (var j = Math.Max(0, f - w); j <= Math.Min(frames - 1, f + w); j++) window[n++] = flux[j];
            Array.Sort(window, 0, n);
            var median = window[n / 2];
            if (flux[f] > median + delta) result.Add(((f * Hop + Frame / 2.0) / rate, flux[f]));
        }
        return [.. result];
    }
}
