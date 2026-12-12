namespace RiffRind.Dsp.Resampling;

/// <summary>Offline band-limited resampling of a whole signal (impulse responses).</summary>
internal static class SincResampler
{
    /// <summary>
    /// Band-limited resampling (Blackman-windowed sinc, 32 zero crossings per side) for offline use, e.g. bringing an
    /// impulse response to the device rate. Returns the input unchanged when the rates match.
    /// </summary>
    public static float[] Resample(ReadOnlySpan<float> input, double fromRate, double toRate)
    {
        if (Math.Abs(fromRate - toRate) < 1e-6 || input.Length == 0) return input.ToArray();
        var ratio = toRate / fromRate;
        var cutoff = Math.Min(1.0, ratio);               // downsampling: low-pass at the new Nyquist
        const int zeros = 32;
        var halfWidth = zeros / cutoff;                  // in input samples
        var output = new float[(int)Math.Ceiling(input.Length * ratio - 1e-9)];
        for (var n = 0; n < output.Length; n++)
        {
            var t = n / ratio;
            var first = (int)Math.Ceiling(t - halfWidth);
            var last = (int)Math.Floor(t + halfWidth);
            double sum = 0;
            for (var k = Math.Max(0, first); k <= Math.Min(input.Length - 1, last); k++)
            {
                var x = t - k;
                var arg = Math.PI * cutoff * x;
                var sinc = Math.Abs(arg) < 1e-12 ? 1 : Math.Sin(arg) / arg;
                var w = 0.42 + 0.5 * Math.Cos(Math.PI * x / halfWidth) + 0.08 * Math.Cos(2 * Math.PI * x / halfWidth); // Blackman
                sum += input[k] * cutoff * sinc * w;
            }
            output[n] = (float)sum;
        }
        return output;
    }
}
