using RiffRind.Dsp.Effects;
using Xunit.Abstractions;
using static RiffRind.Dsp.Tests.EffectTests;

namespace RiffRind.Dsp.Tests;

/// <summary>Each effect does what it says, measured.</summary>
public class BehaviourTests(ITestOutputHelper output)
{
    private const double Rate = 48000;

    private static double GainDb(Effect e, double hz, double amplitude = 0.1)
    {
        var x = Measure.Sine(hz, Rate, 24000, amplitude);
        var (l, _) = Run(e, x);
        return Measure.Db(Measure.Amplitude(l.AsSpan(12000), hz, Rate) / amplitude);
    }

    [Fact]
    public void Eq_bands_hit_their_gains()
    {
        Assert.InRange(GainDb(Make("eq", ("midfreq", 1000), ("midgain", 12)), 1000), 11.8, 12.2);
        Assert.InRange(GainDb(Make("eq", ("midfreq", 1000), ("midgain", -9)), 1000), -9.2, -8.8);
        Assert.InRange(GainDb(Make("eq", ("lowfreq", 200), ("lowgain", 10)), 40), 9.5, 10.2);
        Assert.InRange(GainDb(Make("eq", ("highfreq", 3000), ("highgain", -10)), 15000), -10.2, -9.5);
        Assert.InRange(GainDb(Make("eq", ("lowcut", 200)), 50), -30, -20);   // 12 dB/oct, two octaves
        Assert.InRange(GainDb(Make("eq", ("highcut", 4000)), 16000), -40, -20); // steeper than analog near Nyquist (bilinear)
        Assert.InRange(GainDb(Make("eq"), 1000), -0.01, 0.01);                // flat by default
    }

    [Fact]
    public void Compressor_follows_its_static_curve()
    {
        // −10 dBFS sine, threshold −20, ratio 4, hard knee: 10 dB over → 7.5 dB of reduction (peak detector).
        var e = Make("compressor", ("threshold", -20), ("ratio", 4), ("knee", 0), ("attack", 1), ("release", 50));
        var gain = GainDb(e, 1000, Math.Pow(10, -10 / 20.0));
        output.WriteLine($"gain {gain:F2} dB");
        Assert.InRange(gain, -8.3, -6.8); // peak follower ripple on a sine
        Assert.InRange(GainDb(Make("compressor", ("threshold", -20)), 1000, 0.01), -0.05, 0.05); // below threshold: untouched
        Assert.Equal(7.5f, Compressor.Reduction(-10, -20, 4, 0), 3);
        Assert.Equal(0f, Compressor.Reduction(-26, -20, 4, 6), 3);           // below the knee
    }

    [Fact]
    public void Gate_opens_above_and_closes_below_the_threshold()
    {
        Assert.InRange(GainDb(Make("gate", ("threshold", -40)), 440, 0.1), -0.5, 0.1);   // −20 dBFS: open
        Assert.True(GainDb(Make("gate", ("threshold", -40)), 440, 0.001) < -80);          // −60 dBFS: closed
        Assert.InRange(GainDb(Make("gate", ("threshold", -40), ("range", -20)), 440, 0.001), -20.5, -19.5);
    }

    [Fact]
    public void Volume_pedal_taper()
    {
        Assert.InRange(GainDb(Make("volume", ("expression", 50)), 440), -18.3, -17.8);           // audio: cubic
        Assert.InRange(GainDb(Make("volume", ("expression", 50), ("taper", 1)), 440), -6.1, -5.9); // linear
        Assert.InRange(GainDb(Make("volume", ("volume", -6)), 440), -6.1, -5.9);
    }

    [Fact]
    public void Wah_sweeps_its_peak_with_the_pedal()
    {
        var heel = (Low: GainDb(Make("wah", ("position", 0)), 400), High: GainDb(Make("wah", ("position", 0)), 2000));
        var toe = (Low: GainDb(Make("wah", ("position", 100)), 400), High: GainDb(Make("wah", ("position", 100)), 2000));
        output.WriteLine($"heel {heel}, toe {toe}");
        Assert.True(heel.Low > heel.High + 12);
        Assert.True(toe.High > toe.Low + 12);
    }

    [Fact]
    public void Delay_repeats_at_the_set_time()
    {
        var e = Make("delay", ("time", 250), ("feedback", 50), ("mix", 100), ("modulation", 0), ("tone", 20000));
        var x = new float[48000];
        x[100] = 1;
        var (l, _) = Run(e, x);
        var first = Array.IndexOf(l, l.Skip(200).Max(), 200);
        var second = Array.IndexOf(l, l.Skip(first + 100).Max(), first + 100);
        output.WriteLine($"echoes at {first} ({l[first]:F3}) and {second} ({l[second]:F3})");
        Assert.InRange(first - 100, 11998, 12002);
        Assert.InRange(second - first, 11998, 12002);
        Assert.InRange(l[second] / l[first], 0.45, 0.55); // feedback 50 %
    }

    [Fact]
    public void Reverb_decays_in_the_set_time()
    {
        foreach (var decay in new[] { 1f, 3f })
        {
            var e = Make("reverb", ("decay", decay), ("mix", 100), ("predelay", 0), ("damping", 20000));
            var x = new float[(int)(Rate * (decay + 1))];
            for (var i = 0; i < 480; i++) x[i] = (float)Math.Sin(i * 0.37) * 0.5f; // short burst
            var (l, r) = Run(e, x);
            // RT60 from the slope of the energy envelope between −10 and −40 dB (T30 method).
            var win = 2400;
            var levels = new List<double>();
            for (var o = 4800; o + win <= l.Length; o += win) levels.Add(Measure.Db(Measure.Rms(l.AsSpan(o, win))));
            var start = levels[0];
            var t10 = levels.FindIndex(v => v < start - 10);
            var t40 = levels.FindIndex(v => v < start - 40);
            var rt60 = (t40 - t10) * win / Rate * 2;
            output.WriteLine($"decay {decay} s: measured RT60 ≈ {rt60:F2} s; L≠R: {Measure.Rms(l.Zip(r, (a, b) => a - b).ToArray()) > 0.001}");
            Assert.InRange(rt60, decay * 0.7, decay * 1.3);
            Assert.True(Measure.Rms(l.Zip(r, (a, b) => a - b).ToArray()) > 0.001, "stereo");
        }
    }

    [Theory]
    [InlineData("overdrive")]
    [InlineData("distortion")]
    [InlineData("fuzz")]
    public void Drive_distorts_more_with_more_drive_and_keeps_aliasing_low(string type)
    {
        double Thd(float drive)
        {
            var (l, _) = Run(Make(type, ("drive", drive), ("tone", 100)), Measure.Sine(220, Rate, 24000, 0.2));
            var tail = l.AsSpan(12000);
            var fundamental = Measure.Amplitude(tail, 220, Rate);
            double harmonics = 0;
            for (var h = 2; h <= 10; h++) harmonics += Math.Pow(Measure.Amplitude(tail, 220 * h, Rate), 2);
            return Math.Sqrt(harmonics) / fundamental;
        }
        var low = Thd(6);
        var high = Thd(40);
        // 4.1 kHz at high drive: harmonics above Nyquist must not fold back (aliases at 11.1, 15.2, 19.3 kHz).
        var (y, _) = Run(Make(type, ("drive", 40), ("tone", 100)), Measure.Sine(4100, Rate, 24000, 0.2));
        var tailY = y[12000..];
        var f0 = Measure.Amplitude(tailY, 4100, Rate);
        var alias = new[] { 11100.0, 15200, 19300 }.Max(f => Measure.Amplitude(tailY, f, Rate));
        var aliasDb = Measure.Db(alias / f0);
        output.WriteLine($"{type}: THD {low:P1} → {high:P1}, worst alias {aliasDb:F1} dB");
        Assert.True(high > low * 1.5 && high > 0.1);
        Assert.True(aliasDb < -60, $"alias {aliasDb:F1} dB");
    }

    [Theory]
    [InlineData("chorus")]
    [InlineData("flanger")]
    [InlineData("phaser")]
    public void Modulation_effects_modulate(string type)
    {
        // The output level at a fixed frequency must vary over time (comb/notch sweeping), and stay bounded.
        var (l, r) = Run(Make(type, ("rate", 2), ("mix", 50)), Measure.Sine(1000, Rate, 48000, 0.3));
        var levels = Enumerable.Range(2, 18).Select(k => Measure.Rms(l.AsSpan(k * 2400, 2400))).ToList();
        var swing = Measure.Db(levels.Max() / levels.Min());
        output.WriteLine($"{type}: level swing {swing:F1} dB, peak {l.Max(Math.Abs):F2}");
        Assert.True(swing > 1.5, $"swing {swing:F1} dB");
        Assert.True(l.Max(Math.Abs) < 1.5);
        if (EffectCatalog.Find(type)!.MakesStereo) Assert.True(Measure.Rms(l.Zip(r, (a, b) => a - b).ToArray()) > 0.001);
    }
}
