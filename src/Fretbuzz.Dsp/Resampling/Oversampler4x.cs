
namespace Fretbuzz.Dsp.Resampling;

/// <summary>4× oversampling for one channel (two half-band stages). Latency ≈ 2–3 samples at the base rate.</summary>
public sealed unsafe class Oversampler4x
{
    // Stage 1 (base → 2×): passband to 0.21·2Fs (20 kHz at 48 kHz), ≈ 100 dB rejection.
    // Stage 2 (2× → 4×): only needs to pass the band below the base Nyquist, so a wide transition suffices.
    private static readonly float[] Stage1 = HalfbandDesign.Coefficients(10, 0.04);
    private static readonly float[] Stage2 = HalfbandDesign.Coefficients(6, 0.1);

    private readonly Halfband _a = new(Stage1), _b = new(Stage2);

    public void Reset() { _a.Reset(); _b.Reset(); }

    /// <summary><paramref name="output"/> receives 4·<paramref name="frames"/> samples.</summary>
    public void Up(float* input, float* output, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            _a.Up(input[i], out var m0, out var m1);
            _b.Up(m0, out output[4 * i], out output[4 * i + 1]);
            _b.Up(m1, out output[4 * i + 2], out output[4 * i + 3]);
        }
    }

    /// <summary>Reads 4·<paramref name="frames"/> samples from <paramref name="input"/>.</summary>
    public void Down(float* input, float* output, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            var m0 = _b.Down(input[4 * i], input[4 * i + 1]);
            var m1 = _b.Down(input[4 * i + 2], input[4 * i + 3]);
            output[i] = _a.Down(m0, m1);
        }
    }
}
