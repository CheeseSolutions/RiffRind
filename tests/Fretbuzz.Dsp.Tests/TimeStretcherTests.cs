using Fretbuzz.Dsp.Spectral;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Dsp.Tests;

public sealed class TimeStretcherTests
{
    private const int Rate = 48000;

    /// <summary>Stretches a stereo signal made by <paramref name="sample"/> (per frame) and returns the left channel.</summary>
    private static float[] Stretch(int frames, double speed, Func<int, float> sample)
    {
        var stretcher = new TimeStretcher(new Generated(frames, sample), speed);
        var output = new List<float>();
        var chunk = new float[2 * 700];
        int read;
        while ((read = stretcher.Read(chunk)) > 0)
            for (var i = 0; i < read; i++) output.Add(chunk[2 * i]);
        return [.. output];
    }

    /// <summary>The same signal on both channels, <paramref name="frames"/> long.</summary>
    private sealed class Generated(int frames, Func<int, float> sample) : IAudioSource
    {
        private int _at;
        public int Channels => 2;
        public int SampleRate => Rate;

        public int Read(Span<float> buffer)
        {
            var n = Math.Min(buffer.Length / 2, frames - _at);
            for (var i = 0; i < n; i++) buffer[2 * i] = buffer[2 * i + 1] = sample(_at + i);
            _at += n;
            return n;
        }
    }

    /// <summary>The frequency of a steady tone from its zero crossings.</summary>
    private static double Frequency(ReadOnlySpan<float> x)
    {
        var crossings = 0;
        for (var i = 1; i < x.Length; i++) if (x[i - 1] < 0 && x[i] >= 0) crossings++;
        return crossings * (double)Rate / x.Length;
    }

    private static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (var v in x) sum += v * v;
        return Math.Sqrt(sum / x.Length);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.75)]
    [InlineData(0.9)]
    public void A_tone_gets_longer_and_keeps_its_pitch_and_level(double speed)
    {
        const int frames = 2 * Rate;
        var output = Stretch(frames, speed, i => 0.5f * MathF.Sin(2 * MathF.PI * 330 * i / Rate));
        Assert.Equal(Math.Ceiling(frames / speed), output.Length, 0);
        var middle = output.AsSpan(Rate / 2, output.Length - Rate);
        Assert.InRange(Frequency(middle), 329, 331);
        Assert.InRange(Rms(middle), 0.5 / Math.Sqrt(2) * 0.9, 0.5 / Math.Sqrt(2) * 1.1);
    }

    [Fact]
    public void A_chord_keeps_its_notes_apart()
    {
        // Two notes a fifth apart: after stretching, each is still there at its own frequency (a Goertzel bin each).
        var output = Stretch(2 * Rate, 0.6, i => 0.3f * MathF.Sin(2 * MathF.PI * 220 * i / Rate) + 0.3f * MathF.Sin(2 * MathF.PI * 330 * i / Rate));
        var middle = output.AsSpan(Rate / 2, Rate).ToArray();
        double Level(double f)
        {
            double re = 0, im = 0;
            for (var i = 0; i < middle.Length; i++)
            {
                re += middle[i] * Math.Cos(2 * Math.PI * f * i / Rate);
                im += middle[i] * Math.Sin(2 * Math.PI * f * i / Rate);
            }
            return 2 * Math.Sqrt(re * re + im * im) / middle.Length;
        }
        Assert.InRange(Level(220), 0.25, 0.35);
        Assert.InRange(Level(330), 0.25, 0.35);
        Assert.InRange(Level(275), 0, 0.02);
    }

    [Fact]
    public void A_click_stays_where_it_is_in_the_song()
    {
        // A click one second in is heard two seconds in at half speed.
        var output = Stretch(2 * Rate, 0.5, i => i is >= Rate and < Rate + 48 ? 0.9f : 0);
        var peak = 0;
        for (var i = 1; i < output.Length; i++) if (Math.Abs(output[i]) > Math.Abs(output[peak])) peak = i;
        Assert.InRange(peak, 2 * Rate - TimeStretcher.Size / 2, 2 * Rate + TimeStretcher.Size / 2);
    }
}
