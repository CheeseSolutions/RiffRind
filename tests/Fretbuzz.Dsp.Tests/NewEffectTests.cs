using Fretbuzz.Dsp.Effects;
using Xunit.Abstractions;
using static Fretbuzz.Dsp.Tests.EffectTests;

namespace Fretbuzz.Dsp.Tests;

/// <summary>The second batch of effects (rotary, tremolo, vibe, tape echo, spring, pitch, amp and cabinet, filters), measured.</summary>
public class NewEffectTests(ITestOutputHelper output)
{
    private const double Rate = 48000;

    private static double GainDb(Effect e, double hz, double amplitude = 0.1)
    {
        var x = Measure.Sine(hz, Rate, 24000, amplitude);
        var (l, _) = Run(e, x);
        return Measure.Db(Measure.Amplitude(l.AsSpan(12000), hz, Rate) / amplitude);
    }

    /// <summary>The level in 5 ms steps, and the rate (Hz) at which it goes up and down (from its mean crossings).</summary>
    private static (double SwingDb, double Hz) Throb(float[] y, int from)
    {
        const int win = 240;
        var levels = new List<double>();
        for (var o = from; o + win <= y.Length; o += win) levels.Add(Measure.Rms(y.AsSpan(o, win)));
        var mean = levels.Average();
        var crossings = 0;
        for (var i = 1; i < levels.Count; i++)
            if (levels[i - 1] < mean && levels[i] >= mean) crossings++;
        return (Measure.Db(levels.Max() / Math.Max(levels.Min(), 1e-9)), crossings / (levels.Count * win / Rate));
    }

    [Fact]
    public void Tremolo_throbs_at_its_rate_and_depth()
    {
        var x = Measure.Sine(1000, Rate, 96000, 0.3);
        var (half, _) = Run(Make("tremolo", ("rate", 6), ("depth", 50)), x);
        var (full, _) = Run(Make("tremolo", ("rate", 6), ("depth", 100), ("shape", 100)), x);
        var a = Throb(half, 4800);
        var b = Throb(full, 4800);
        output.WriteLine($"depth 50 %: swing {a.SwingDb:F1} dB at {a.Hz:F2} Hz; chopped: {b.SwingDb:F1} dB");
        Assert.InRange(a.SwingDb, 5.5, 6.5);   // 1 → 0.5
        Assert.InRange(a.Hz, 5.5, 6.5);
        Assert.True(b.SwingDb > 40);
        Assert.InRange(half.Max(Math.Abs), 0.29, 0.301); // never louder than the input
    }

    [Fact]
    public void Rotary_turns_at_its_rate_differs_left_and_right_and_takes_time_to_speed_up()
    {
        var x = Measure.Sine(2000, Rate, 4 * 48000, 0.3);
        var e = Make("rotary", ("rate", 6), ("depth", 100), ("balance", 100));
        var (l, r) = Run(e, x);
        var horn = Throb(l, 4800);
        output.WriteLine($"horn: swing {horn.SwingDb:F1} dB at {horn.Hz:F2} Hz");
        Assert.InRange(horn.Hz, 5.6, 6.4);
        Assert.True(horn.SwingDb > 6);
        Assert.True(Measure.Rms(l.Zip(r, (p, q) => p - q).ToArray()) > 0.01, "stereo");

        // The Doppler shift: at 6 Hz the horn's ±0.55 ms move the pitch by about ±2 % (sidebands around 2 kHz).
        var side = Measure.Amplitude(l.AsSpan(48000), 2006, Rate) / Measure.Amplitude(l.AsSpan(48000), 2000, Rate);
        output.WriteLine($"first sideband {Measure.Db(side):F1} dB");
        Assert.True(side > 0.2);

        // Slow → fast: after 0.3 s the horn is still well below the new rate, after 3 s it has arrived; the drum lags behind.
        var slow = Make("rotary", ("rate", 0.8f), ("depth", 100), ("balance", 100));
        var (s, _) = Run(slow, x, o => { if (o == 48000) slow.SetParam(0, 6); });
        var early = Throb(s[48000..(48000 + 24000)], 0).Hz;
        var late = Throb(s, 3 * 48000).Hz;
        output.WriteLine($"speeding up: {early:F1} Hz in the first half second, {late:F1} Hz after 2 s");
        Assert.True(early < 4.5 && late > 5.3);

        // The drum (lows) throbs less and a little slower.
        var (d, _) = Run(Make("rotary", ("rate", 6), ("depth", 100), ("balance", 0)), Measure.Sine(200, Rate, 4 * 48000, 0.3));
        var drum = Throb(d, 4800);
        output.WriteLine($"drum: swing {drum.SwingDb:F1} dB at {drum.Hz:F2} Hz");
        Assert.InRange(drum.Hz, 4.7, 5.6);
        Assert.True(drum.SwingDb > 2 && drum.SwingDb < horn.SwingDb);
    }

    [Fact]
    public void Vibe_throbs_in_chorus_mode_and_only_bends_the_pitch_in_vibrato_mode()
    {
        var x = Measure.Sine(700, Rate, 2 * 48000, 0.3);
        var (chorus, _) = Run(Make("vibe", ("rate", 3), ("depth", 100)), x);
        var (vibrato, _) = Run(Make("vibe", ("rate", 3), ("depth", 100), ("mode", 1)), x);
        var c = Throb(chorus, 4800);
        var v = Throb(vibrato, 4800);
        var side = Measure.Amplitude(vibrato.AsSpan(4800), 703, Rate) / Measure.Amplitude(vibrato.AsSpan(4800), 700, Rate);
        output.WriteLine($"chorus: swing {c.SwingDb:F1} dB at {c.Hz:F1} Hz; vibrato: swing {v.SwingDb:F2} dB, sideband {Measure.Db(side):F1} dB");
        Assert.True(c.SwingDb > 3);
        Assert.True(v.SwingDb < 0.5);   // allpasses: the level stays
        Assert.True(side > 0.05);       // but the phase moves
    }

    [Fact]
    public void Tape_echo_repeats_at_its_time_each_repeat_duller_and_wobbling()
    {
        var x = new float[2 * 48000];
        for (var i = 0; i < 2400; i++) x[i] = (float)(0.4 * Math.Sin(2 * Math.PI * 300 * i / Rate) + 0.4 * Math.Sin(2 * Math.PI * 5000 * i / Rate));
        var (l, _) = Run(Make("tape", ("time", 250), ("feedback", 70), ("mix", 100), ("wobble", 0), ("drive", 0)), x);
        double Low(int repeat) => Measure.Amplitude(l.AsSpan(repeat * 12000, 2400), 300, Rate);
        double High(int repeat) => Measure.Amplitude(l.AsSpan(repeat * 12000, 2400), 5000, Rate);
        output.WriteLine($"repeat 1: 300 Hz {Measure.Db(Low(1) / Low(0)):F1} dB, 5 kHz {Measure.Db(High(1) / High(0)):F1} dB; " +
                         $"repeat 2 vs 1: {Measure.Db(Low(2) / Low(1)):F1} dB and {Measure.Db(High(2) / High(1)):F1} dB");
        Assert.InRange(Measure.Db(Low(1) / Low(0)), -1.5, 0.5);          // the first repeat at full level (mix 100 %)
        Assert.InRange(Measure.Db(Low(2) / Low(1)), -4.5, -2.5);         // feedback 70 % = −3.1 dB
        Assert.True(Measure.Db(High(2) / High(1)) < Measure.Db(Low(2) / Low(1)) - 6); // the highs go first

        // Saturation: a loud input comes back compressed.
        var loud = Measure.Sine(300, Rate, 48000, 0.9);
        var (clean, _) = Run(Make("tape", ("time", 100), ("feedback", 0), ("mix", 100), ("wobble", 0), ("drive", 0)), loud);
        var (hot, _) = Run(Make("tape", ("time", 100), ("feedback", 0), ("mix", 100), ("wobble", 0), ("drive", 100)), loud);
        Assert.True(Measure.Rms(hot.AsSpan(24000)) < Measure.Rms(clean.AsSpan(24000)) * 0.8);

        // Wow and flutter: the repeat of a steady tone drifts in pitch, so it beats against the dry tone.
        var tone = Measure.Sine(1000, Rate, 4 * 48000, 0.2);
        var (steady, _) = Run(Make("tape", ("time", 250), ("feedback", 0), ("mix", 100), ("wobble", 0)), tone);
        var (wobbly, _) = Run(Make("tape", ("time", 250), ("feedback", 0), ("mix", 100), ("wobble", 100)), tone);
        output.WriteLine($"level swing: steady {Throb(steady, 24000).SwingDb:F2} dB, wobbling {Throb(wobbly, 24000).SwingDb:F1} dB");
        Assert.True(Throb(steady, 24000).SwingDb < 0.2);
        Assert.True(Throb(wobbly, 24000).SwingDb > 6);
    }

    [Fact]
    public void Spring_reverb_decays_in_its_time_and_its_echoes_chirp()
    {
        foreach (var decay in new[] { 1.5f, 4f })
        {
            var x = new float[(int)(Rate * (decay + 1.5))];
            for (var i = 0; i < 480; i++) x[i] = (float)Math.Sin(i * 0.065) * 0.5f; // 500 Hz: the highs die sooner
            var (l, _) = Run(Make("spring", ("decay", decay), ("mix", 100), ("tone", 6000)), x);
            const int win = 2400;
            var levels = new List<double>();
            for (var o = 4800; o + win <= l.Length; o += win) levels.Add(Measure.Db(Measure.Rms(l.AsSpan(o, win))));
            var t10 = levels.FindIndex(v => v < levels[0] - 10);
            var t40 = levels.FindIndex(v => v < levels[0] - 40);
            var rt60 = (t40 - t10) * win / Rate * 2;
            output.WriteLine($"decay {decay} s: measured RT60 ≈ {rt60:F2} s");
            Assert.InRange(rt60, decay * 0.6, decay * 1.4);
        }

        // An impulse: in the first echoes the highs arrive later than the lows (dispersion).
        var click = new float[48000];
        click[0] = 1;
        var (y, _) = Run(Make("spring", ("mix", 100), ("drip", 100), ("tone", 6000)), click);
        double Arrival(double hz)
        {
            // When a band first reaches half of its loudest level within the first 100 ms.
            var levels = new List<double>();
            for (var o = 0; o + 192 <= 4800; o += 24) levels.Add(Measure.Amplitude(y.AsSpan(o, 192), hz, Rate));
            return (levels.FindIndex(v => v >= 0.5 * levels.Max()) * 24 + 96) / Rate * 1000;
        }
        output.WriteLine($"first echo: 600 Hz after {Arrival(600):F1} ms, 4 kHz after {Arrival(4000):F1} ms");
        Assert.True(Arrival(4000) > Arrival(600) + 3);
    }

    [Theory]
    [InlineData(12, 2.0)]
    [InlineData(-12, 0.5)]
    [InlineData(7, 1.4983)]
    public void Pitch_shifter_shifts(float semitones, double ratio)
    {
        var (l, _) = Run(Make("pitch", ("shift", semitones), ("mix", 100), ("tone", 16000)), Measure.Sine(330, Rate, 48000, 0.3));
        var tail = l.AsSpan(9600);
        var shifted = Measure.Amplitude(tail, 330 * ratio, Rate);
        var original = Measure.Amplitude(tail, 330, Rate);
        output.WriteLine($"{semitones:+0;-0} st: {Measure.Db(shifted / 0.3):F1} dB at {330 * ratio:F0} Hz, {Measure.Db(original / 0.3):F1} dB left at 330 Hz");
        Assert.True(shifted > 0.3 * 0.6);
        Assert.True(original < shifted * 0.1);
    }

    [Fact]
    public void Pitch_shifter_detunes_by_cents_and_mixes()
    {
        // +20 cents at mix 50 %: both tones, 3.8 Hz apart (a slow beat).
        var (l, _) = Run(Make("pitch", ("shift", 0), ("fine", 20), ("mix", 50), ("tone", 16000)), Measure.Sine(330, Rate, 4 * 48000, 0.3));
        var beat = Throb(l, 9600);
        output.WriteLine($"beat {beat.Hz:F1} Hz, swing {beat.SwingDb:F1} dB");
        Assert.InRange(beat.Hz, 3.0, 4.6);
    }

    [Fact]
    public void Graphic_eq_lofi_boost_and_acoustic_shape_the_spectrum()
    {
        Assert.InRange(GainDb(Make("graphiceq", ("b800", 12)), 800), 11.8, 12.2);
        Assert.InRange(GainDb(Make("graphiceq", ("b800", 12)), 100), -0.3, 0.6);
        Assert.InRange(GainDb(Make("graphiceq", ("b100", -10), ("level", 3)), 100), -7.2, -6.8);
        Assert.InRange(GainDb(Make("graphiceq"), 1000), -0.01, 0.01);

        var lofi = (Low: GainDb(Make("lofi", ("drive", 0)), 100, 0.01), Mid: GainDb(Make("lofi", ("drive", 0)), 1100, 0.01), High: GainDb(Make("lofi", ("drive", 0)), 9000, 0.01));
        output.WriteLine($"lo-fi: {lofi}");
        Assert.True(lofi.Mid > -1.5 && lofi.Low < -40 && lofi.High < -30);

        Assert.InRange(GainDb(Make("boost", ("gain", 12)), 1000), 11.9, 12.1);
        var treble = (Low: GainDb(Make("boost", ("gain", 20), ("voice", 1)), 150), High: GainDb(Make("boost", ("gain", 20), ("voice", 1)), 4000));
        var mid = (Low: GainDb(Make("boost", ("gain", 20), ("voice", 2)), 100), Mid: GainDb(Make("boost", ("gain", 20), ("voice", 2)), 1500), High: GainDb(Make("boost", ("gain", 20), ("voice", 2)), 12000));
        output.WriteLine($"treble boost: {treble}; mid boost: {mid}");
        Assert.True(treble.High > 17 && treble.Low < treble.High - 14);
        Assert.True(mid.Mid > 14 && mid.Low < 4 && mid.High < mid.Mid - 6);

        var acoustic = (Body: GainDb(Make("acoustic"), 105), Mid: GainDb(Make("acoustic"), 750), Top: GainDb(Make("acoustic"), 8000));
        output.WriteLine($"acoustic: {acoustic}");
        Assert.True(acoustic.Top > acoustic.Mid + 10 && acoustic.Body > acoustic.Mid + 6);
    }

    [Fact]
    public void Amp_voices_go_from_clean_to_saturated_without_aliasing()
    {
        static double Thd(float[] y)
        {
            var tail = y.AsSpan(12000);
            var fundamental = Measure.Amplitude(tail, 220, Rate);
            double harmonics = 0;
            for (var h = 2; h <= 10; h++) harmonics += Math.Pow(Measure.Amplitude(tail, 220 * h, Rate), 2);
            return Math.Sqrt(harmonics) / fundamental;
        }
        var x = Measure.Sine(220, Rate, 24000, 0.1); // a guitar's level
        for (var voice = 0; voice < AmpSim.Voices.Length; voice++)
        {
            var (low, _) = Run(Make("ampsim", ("voice", voice), ("gain", 2)), x);
            var (mid, _) = Run(Make("ampsim", ("voice", voice), ("gain", 5)), x);
            var (high, _) = Run(Make("ampsim", ("voice", voice), ("gain", 10)), x);
            var (y, _) = Run(Make("ampsim", ("voice", voice), ("gain", 10), ("treble", 10), ("presence", 10)), Measure.Sine(4100, Rate, 24000, 0.1));
            var f0 = Measure.Amplitude(y.AsSpan(12000), 4100, Rate);
            var alias = Measure.Db(new[] { 11100.0, 15200, 19300 }.Max(f => Measure.Amplitude(y.AsSpan(12000), f, Rate)) / f0);
            output.WriteLine($"{AmpSim.Voices[voice],-9}: THD {Thd(low):P1} / {Thd(mid):P1} / {Thd(high):P1} at gain 2 / 5 / 10; " +
                             $"level {Measure.Db(Measure.Rms(mid.AsSpan(12000))):F1} dBFS at 5; worst alias {alias:F1} dB");
            Assert.True(Thd(high) > Thd(low));
            Assert.True(alias < -60, $"alias {alias:F1} dB");
            Assert.InRange(Measure.Db(Measure.Rms(mid.AsSpan(12000))), -32, -10);
        }
        var (clean, _) = Run(Make("ampsim", ("voice", 0), ("gain", 2)), x);
        Assert.True(Thd(clean) < 0.03);
        var (gained, _) = Run(Make("ampsim", ("voice", 5), ("gain", 8)), x);
        Assert.True(Thd(gained) > 0.3);
        // The tone stack.
        Assert.True(GainDb(Make("ampsim", ("gain", 0), ("bass", 10)), 60, 0.01) > GainDb(Make("ampsim", ("gain", 0), ("bass", 0)), 60, 0.01) + 15);
        Assert.True(GainDb(Make("ampsim", ("gain", 0), ("treble", 10)), 8000, 0.01) > GainDb(Make("ampsim", ("gain", 0), ("treble", 0)), 8000, 0.01) + 15);
    }

    [Fact]
    public void Cabinets_roll_off_like_a_speaker()
    {
        for (var kind = 0; kind < CabSim.Cabinets.Length; kind++)
        {
            double At(double hz) => GainDb(Make("cabsim", ("type", kind)), hz);
            output.WriteLine($"{CabSim.Cabinets[kind],-12}: 30 Hz {At(30):F0} dB, 120 Hz {At(120):F1}, 1 kHz {At(1000):F1}, 2.8 kHz {At(2800):F1}, 10 kHz {At(10000):F0}");
            Assert.True(At(10000) < -18);
            Assert.True(At(20) < -8);
            Assert.InRange(At(1000), -3, 3);
        }
        // The microphone towards the cone's middle is brighter.
        Assert.True(GainDb(Make("cabsim", ("mic", 100)), 5000) > GainDb(Make("cabsim", ("mic", 0)), 5000) + 6);
    }
}
