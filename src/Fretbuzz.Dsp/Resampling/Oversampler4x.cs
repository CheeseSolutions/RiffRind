
namespace Fretbuzz.Dsp.Resampling;

/// <summary>4× oversampling for one channel (two half-band stages). Latency ≈ 2–3 samples at the base rate.</summary>
internal sealed class Oversampler4x
{
    // Stage 1 (base → 2×): passband to 0.21·2Fs (20 kHz at 48 kHz), ≈ 100 dB rejection.
    // Stage 2 (2× → 4×): only needs to pass the band below the base Nyquist, so a wide transition suffices.
    private static readonly float[] Stage1 = HalfbandDesign.Coefficients(10, 0.04);
    private static readonly float[] Stage2 = HalfbandDesign.Coefficients(6, 0.1);

    private readonly Halfband _a = new(Stage1), _b = new(Stage2);

    public void Reset() { _a.Reset(); _b.Reset(); }

    /// <summary>Upsamples all of <paramref name="input"/>; <paramref name="output"/> receives 4 samples per input sample.</summary>
    public void Up(ReadOnlySpan<float> input, Span<float> output)
    {
        output = output[..(4 * input.Length)];
        for (var i = 0; i < input.Length; i++)
        {
            var o = output.Slice(4 * i, 4);
            _a.Up(input[i], out var m0, out var m1);
            _b.Up(m0, out o[0], out o[1]);
            _b.Up(m1, out o[2], out o[3]);
        }
    }

    /// <summary>Fills all of <paramref name="output"/> from 4 samples of <paramref name="input"/> each.</summary>
    public void Down(ReadOnlySpan<float> input, Span<float> output)
    {
        input = input[..(4 * output.Length)];
        for (var i = 0; i < output.Length; i++)
        {
            var x = input.Slice(4 * i, 4);
            var m0 = _b.Down(x[0], x[1]);
            var m1 = _b.Down(x[2], x[3]);
            output[i] = _a.Down(m0, m1);
        }
    }
}
