namespace RiffRind.Dsp.Resampling;

/// <summary>The window of a <see cref="SincTable"/>.</summary>
public enum SincWindow
{
    /// <summary>4-term Blackman-Harris: about 92 dB of stop band, a wider transition (song audio).</summary>
    BlackmanHarris,
    /// <summary>Kaiser, β = 7: about 70 dB, a narrow transition for a short filter (drift compensation).</summary>
    Kaiser7,
}

/// <summary>
/// The polyphase windowed-sinc table every real-time resampler reads (song audio, drift compensation): phases + 1
/// rows of 2 × halfTaps taps for fractional positions 0..1, each row at unity DC gain. Tap k of phase p weights input
/// sample (index − halfTaps + 1 + k) for the read position index + p / phases; read between two rows linearly.
/// </summary>
public static class SincTable
{
    /// <param name="cutoff">The low-pass edge as a fraction of the input's Nyquist frequency (≤ 1).</param>
    public static float[] Build(int halfTaps, int phases, double cutoff, SincWindow window)
    {
        var taps = 2 * halfTaps;
        var table = new float[(phases + 1) * taps];
        for (var p = 0; p <= phases; p++)
        {
            var frac = (double)p / phases;
            double sum = 0;
            for (var k = 0; k < taps; k++)
            {
                var x = k - (halfTaps - 1) - frac; // distance from the read position to tap k, in input samples
                var arg = Math.PI * cutoff * x;
                var sinc = Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(arg) / arg;
                var value = sinc * Window(window, x / halfTaps);
                table[p * taps + k] = (float)value;
                sum += value;
            }
            for (var k = 0; k < taps; k++) table[p * taps + k] /= (float)sum;
        }
        return table;
    }

    /// <summary>The window at <paramref name="u"/> ∈ [−1, 1] (0 outside).</summary>
    private static double Window(SincWindow window, double u)
    {
        if (Math.Abs(u) > 1) return 0;
        switch (window)
        {
            case SincWindow.BlackmanHarris:
                var w = (u + 1) / 2; // 0..1 across the window
                return 0.35875 - 0.48829 * Math.Cos(2 * Math.PI * w) + 0.14128 * Math.Cos(4 * Math.PI * w) - 0.01168 * Math.Cos(6 * Math.PI * w);
            default:
                const double beta = 7.0;
                return Math.Abs(u) >= 1 ? 0 : BesselI0(beta * Math.Sqrt(1 - u * u)) / BesselI0(beta);
        }
    }

    /// <summary>The modified Bessel function of the first kind, order 0 (the Kaiser window).</summary>
    public static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        for (var k = 1; k < 50; k++)
        {
            term *= x / (2 * k) * (x / (2 * k));
            sum += term;
            if (term < 1e-12 * sum) break;
        }
        return sum;
    }
}
