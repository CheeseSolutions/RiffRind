using RiffRind.Analysis.Timing;

namespace RiffRind.Analysis.Tests;

public class TimingTests
{
    /// <summary>Plucked-string bursts (a pick click, then decaying 110 Hz + harmonics) over noise at known sample positions.</summary>
    private static float[] Strums(int rate, int seconds, int[] at, float noise = 0.003f)
    {
        var x = new float[rate * seconds];
        var random = new Random(7);
        for (var i = 0; i < x.Length; i++) x[i] = (float)(random.NextDouble() * 2 - 1) * noise;
        foreach (var start in at)
        {
            for (var i = 0; i < rate * 0.6 && start + i < x.Length; i++)
            {
                var t = i / (double)rate;
                x[start + i] += (float)(Math.Exp(-t * 4) * 0.4 * (Math.Sin(2 * Math.PI * 110 * t) + 0.5 * Math.Sin(2 * Math.PI * 220 * t + 1))
                                        + (i < rate / 500 ? (random.NextDouble() * 2 - 1) * 0.25 * Math.Exp(-t * 2000) : 0));   // pick click
            }
        }

        return x;
    }

    [Fact]
    public void Detects_strums_within_a_millisecond_and_ignores_the_ring_out()
    {
        const int rate = 48000;
        int[] at = [24000, 48000, 60000, 96000, 130000];
        var x = Strums(rate, 3, at);
        var detector = new OnsetDetector(rate);
        var onsets = new List<long>();
        // Feed in odd-sized blocks, as a UI poll would.
        for (var i = 0; i < x.Length; i += 777) detector.Process(x.AsSpan(i, Math.Min(777, x.Length - i)), i, onsets);
        Assert.Equal(at.Length, onsets.Count);
        for (var k = 0; k < at.Length; k++) Assert.InRange(onsets[k] - at[k], 0, rate / 1000);
    }

    [Fact]
    public void Silence_and_noise_give_no_onsets()
    {
        var detector = new OnsetDetector(48000);
        var onsets = new List<long>();
        detector.Process(Strums(48000, 2, [], noise: 0.004f), 0, onsets);
        Assert.Empty(onsets);
    }

    [Fact]
    public void Aligner_takes_the_median_and_ignores_warm_up_and_stray_taps()
    {
        var a = new TapAligner(firstPulse: 1.0, period: 0.5, skipPulses: 2);
        Assert.False(a.Add(1.01));                 // pulse 0: warm-up
        Assert.False(a.Add(1.52));                 // pulse 1: warm-up
        double[] errors = [0.030, 0.035, 0.025, 0.040, 0.032, -0.150];   // one bad tap
        for (var k = 0; k < errors.Length; k++) Assert.True(a.Add(2.0 + k * 0.5 + errors[k]));
        Assert.False(a.Add(5.25));                 // halfway between pulses
        Assert.False(a.Add(2.0 + 5 * 0.5 + 0.03)); // a second tap on the same pulse
        Assert.Equal(0.031, a.Offset, 3);
        Assert.InRange(a.Spread, 0.002, 0.01);
    }
}
