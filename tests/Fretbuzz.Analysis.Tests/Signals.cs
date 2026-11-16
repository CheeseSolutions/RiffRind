namespace Fretbuzz.Analysis.Tests;

/// <summary>Synthetic test signals.</summary>
internal static class Signals
{
    public const int Rate = 48000;

    public static float[] Sine(double f, int n, double amplitude = 0.5, double phase = 0.3)
    {
        var x = new float[n];
        for (var i = 0; i < n; i++) x[i] = (float)(amplitude * Math.Sin(2 * Math.PI * f * i / Rate + phase));
        return x;
    }

    /// <summary>
    /// String-like tone: 12 partials with 1/k amplitude, slight stiffness inharmonicity
    /// (f_k = k f √(1 + B k²)), a weak fundamental if requested (like a bass through a small pickup), plus noise.
    /// </summary>
    public static float[] Pluck(double f, int n, double b = 1e-4, double fundamentalGain = 1, double noise = 0.002, int seed = 1, double decaySeconds = 0)
    {
        var rng = new Random(seed);
        var x = new float[n];
        for (var k = 1; k <= 12; k++)
        {
            var fk = k * f * Math.Sqrt(1 + b * k * k);
            if (fk > Rate / 2.2) break;
            var a = 0.3 / k * (k == 1 ? fundamentalGain : 1);
            var ph = rng.NextDouble() * 2 * Math.PI;
            for (var i = 0; i < n; i++) x[i] += (float)(a * Math.Sin(2 * Math.PI * fk * i / Rate + ph));
        }
        if (decaySeconds > 0)
            for (var i = 0; i < n; i++) x[i] *= (float)Math.Exp(-i / (decaySeconds * Rate));
        for (var i = 0; i < n; i++) x[i] += (float)(noise * (rng.NextDouble() * 2 - 1));
        return x;
    }
}

internal static class Extensions
{
    /// <summary>Frequency of the first partial in the stiff-string model used by <see cref="Signals.Pluck"/>.</summary>
    public static double FirstPartial(double f, double b = 1e-4) => f * Math.Sqrt(1 + b);
}
