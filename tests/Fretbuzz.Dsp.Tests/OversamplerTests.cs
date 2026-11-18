using Fretbuzz.Dsp.Resampling;
using Xunit.Abstractions;

namespace Fretbuzz.Dsp.Tests;

public unsafe class OversamplerTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1000)]
    [InlineData(10000)]
    [InlineData(19000)]
    public void Upsampling_passes_the_band_and_rejects_images(double hz)
    {
        const int n = 8192;
        var x = Measure.Sine(hz, 48000, n);
        var up = new float[4 * n];
        var os = new Oversampler4x();
        fixed (float* px = x, pu = up) os.Up(px, pu, n);
        var tail = up.AsSpan(4 * 1024);
        var pass = Measure.Amplitude(tail, hz, 192000);
        var image1 = Measure.Amplitude(tail, 48000 - hz, 192000);
        var image2 = Measure.Amplitude(tail, 48000 + hz, 192000);
        var image3 = Measure.Amplitude(tail, 96000 - hz, 192000);
        output.WriteLine($"{hz} Hz: pass {Measure.Db(pass / 0.5):F3} dB, images {Measure.Db(image1 / 0.5):F1} / {Measure.Db(image2 / 0.5):F1} / {Measure.Db(image3 / 0.5):F1} dB");
        Assert.InRange(Measure.Db(pass / 0.5), -0.1, 0.1);
        Assert.True(Measure.Db(Math.Max(image1, Math.Max(image2, image3)) / 0.5) < -80);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(18000)]
    public void Down_after_up_returns_the_signal(double hz)
    {
        const int n = 8192;
        var x = Measure.Sine(hz, 48000, n);
        var up = new float[4 * n];
        var back = new float[n];
        var os = new Oversampler4x();
        fixed (float* px = x, pu = up, pb = back) { os.Up(px, pu, n); os.Down(pu, pb, n); }
        var level = Measure.Db(Measure.Amplitude(back.AsSpan(1024), hz, 48000) / 0.5);
        output.WriteLine($"{hz} Hz round trip {level:F3} dB");
        Assert.InRange(level, -0.2, 0.1);
    }

    [Fact]
    public void Downsampling_rejects_content_above_the_base_nyquist()
    {
        // A 30 kHz tone at 192 kHz (what a waveshaper's harmonics look like) must not fold back to 18 kHz.
        const int n = 8192;
        var hi = Measure.Sine(30000, 192000, 4 * n);
        var down = new float[n];
        var os = new Oversampler4x();
        fixed (float* ph = hi, pd = down) os.Down(ph, pd, n);
        var alias = Measure.Db(Measure.Amplitude(down.AsSpan(1024), 18000, 48000) / 0.5);
        output.WriteLine($"30 kHz alias at 18 kHz: {alias:F1} dB");
        Assert.True(alias < -80);
    }
}
