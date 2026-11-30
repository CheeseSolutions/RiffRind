using Fretbuzz.Analysis.Detection;

namespace Fretbuzz.Analysis.Tests;

public class NoteVerifierTests
{
    private const int Rate = 48000;

    /// <summary>A plucked string: a pick click and 14 decaying, slightly inharmonic partials.</summary>
    internal static void Pluck(float[] x, double time, int midi, double amplitude = 0.3, double cents = 0)
    {
        var f0 = Fretbuzz.Music.Notes.Frequency(midi + cents / 100);
        var start = (int)(time * Rate);
        var random = new Random(midi);
        for (var i = 0; start + i < x.Length && i < Rate * 1.5; i++)
        {
            var t = i / (double)Rate;
            double v = 0;
            for (var h = 1; h <= 14; h++)
            {
                var f = h * f0 * Math.Sqrt(1 + 0.00008 * h * h);
                if (f > 8000) break;
                v += Math.Exp(-t * (2 + 0.8 * h)) * Math.Sin(2 * Math.PI * f * t + h) / h;
            }
            var click = i < Rate / 400 ? (random.NextDouble() * 2 - 1) * Math.Exp(-t * 3000) : 0;
            x[start + i] += (float)(amplitude * v + 0.3 * click);
        }
    }

    private static List<Verdict> Run(float[] audio, params ExpectedGroup[] groups)
    {
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Normal };
        foreach (var g in groups) verifier.Expect(g);
        var verdicts = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), verdicts);
        return verdicts;
    }

    private static ExpectedGroup At(long id, double time, params int[] midis) => new(id, (long)(time * Rate), (long)(time * Rate), long.MaxValue, midis);

    [Theory]
    [InlineData(0.3, true)]     // played: ~45 dB over the noise
    [InlineData(0.004, false)]  // the string brushed: it sounds, in tune, but ~10 dB over the noise
    public void A_note_played_on_purpose_must_be_struck_and_loud(double amplitude, bool accepted)
    {
        var audio = new float[Rate * 2];
        var random = new Random(3);
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)((random.NextDouble() * 2 - 1) * 0.001);
        Pluck(audio, 0.5, 52, amplitude);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient, KnownNoiseFloor = 0.001 / Math.Sqrt(3) };
        verifier.Expect(At(1, 0.5, 52) with { Deliberate = true });
        verifier.Expect(At(2, 0.5, 52));
        var v = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), v);
        var deliberate = v.Single(x => x.GroupId == 1);
        Assert.True(accepted == deliberate.Hit, deliberate.Features.ToString());
        // In a song the lenient rules take the brushed string: what the practice mode's waiting used to accept.
        Assert.True(v.Single(x => x.GroupId == 2).Hit, v.Single(x => x.GroupId == 2).Features.ToString());
    }

    [Theory]
    [InlineData(0.08)]
    [InlineData(0.3)]
    [InlineData(0.6)]
    public void A_note_still_ringing_is_not_played_again_by_a_click(double after)
    {
        // Practice waiting for the note: the note rings from before, and a little fret noise lands where it's asked
        // for again (Hurricane's lead: the song ran past notes that weren't played).
        var audio = new float[Rate * 3];
        var random = new Random(3);
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)((random.NextDouble() * 2 - 1) * 0.0005);
        Pluck(audio, 0.5, 66);
        var click = (int)((0.5 + after) * Rate);
        for (var i = 0; i < Rate / 200; i++) audio[click + i] += (float)(0.05 * (random.NextDouble() * 2 - 1) * Math.Exp(-i / (double)Rate * 800));
        Pluck(audio, 2.2, 66);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient, KnownNoiseFloor = 0.0005 / Math.Sqrt(3) };
        long S(double t) => (long)(t * Rate);
        verifier.Expect(new ExpectedGroup(1, S(0.5), S(0.5), S(0.5 + after), [66]) { Deliberate = true });
        verifier.Expect(new ExpectedGroup(2, S(0.5 + after), S(0.5 + after), S(2.2), [66]) { Deliberate = true });
        verifier.Expect(new ExpectedGroup(3, S(2.2), S(2.2), long.MaxValue, [66]) { Deliberate = true });
        var v = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), v);
        Assert.True(v.Single(x => x.GroupId == 1).Hit, v.Single(x => x.GroupId == 1).Features.ToString());
        Assert.False(v.Single(x => x.GroupId == 2).Hit, v.Single(x => x.GroupId == 2).Features.ToString());
        Assert.True(v.Single(x => x.GroupId == 3).Hit, v.Single(x => x.GroupId == 3).Features.ToString()); // played again: it counts
    }

    private static List<Verdict> Lenient(float[] audio, params ExpectedGroup[] groups)
    {
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient };
        foreach (var g in groups) verifier.Expect(g);
        var verdicts = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), verdicts);
        return verdicts;
    }

    [Fact]
    public void Even_the_lenient_rules_refuse_another_note_and_the_overtones_of_the_one_played()
    {
        // What the user's noodling take did: a low D struck where the chart wants other notes.
        var audio = new float[Rate * 2];
        Pluck(audio, 0.5, 50);
        var v = Lenient(audio, At(1, 0.5, 50), At(2, 0.5, 62), At(3, 0.5, 69), At(4, 0.5, 77), At(5, 0.5, 55), At(6, 0.5, 64));
        Assert.True(v.Single(x => x.GroupId == 1).Hit, v.Single(x => x.GroupId == 1).Features.ToString());
        // D4 and A4 are the D3's second and third partial; F5, G3 and E4 are not in it at all.
        Assert.All(v.Where(x => x.GroupId != 1), x => Assert.False(x.Hit, $"{Fretbuzz.Music.Notes.Name(x.Midi)}: {x.Features}"));
    }

    [Fact]
    public void A_note_struck_over_a_ringing_lower_string_is_accepted()
    {
        // The song the take was of: A4 picked while the open D rings on (A4 is among the D's overtones).
        var audio = new float[Rate * 2];
        Pluck(audio, 0.2, 50);
        Pluck(audio, 0.9, 69);
        var v = Lenient(audio, At(1, 0.9, 69));
        Assert.True(v.Single().Hit, v.Single().Features.ToString());
    }

    [Fact]
    public void The_lenient_rules_want_an_attack_too()
    {
        var audio = new float[Rate * 2];
        Pluck(audio, 0.2, 57);
        var v = Lenient(audio, At(1, 0.2, 57), At(2, 0.8, 57)); // struck once, expected twice
        Assert.True(v.Single(x => x.GroupId == 1).Hit);
        Assert.False(v.Single(x => x.GroupId == 2).Hit, v.Single(x => x.GroupId == 2).Features.ToString());
    }

    [Fact]
    public void A_note_played_on_purpose_needs_its_own_attack()
    {
        // Ringing since long before the expected time: in tune and loud, but nothing was struck.
        var audio = new float[Rate * 3];
        Pluck(audio, 0.2, 52, 0.3);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient, KnownNoiseFloor = 0.0005 };
        verifier.Expect(At(1, 0.9, 52) with { Deliberate = true });
        var v = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), v);
        Assert.False(v.Single().Hit, v.Single().Features.ToString());
    }

    [Fact]
    public void One_pluck_plays_one_note_played_on_purpose()
    {
        // A quick run, struck once: the second note is 80 ms later, within the first's timing window.
        var audio = new float[Rate * 2];
        Pluck(audio, 0.5, 57, 0.3);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient, KnownNoiseFloor = 0.0005 };
        verifier.Expect(At(1, 0.5, 57) with { Deliberate = true });
        verifier.Expect(At(2, 0.58, 57) with { Deliberate = true });
        var v = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), v);
        Assert.True(v.Single(x => x.GroupId == 1).Hit, v.Single(x => x.GroupId == 1).Features.ToString());
        Assert.False(v.Single(x => x.GroupId == 2).Hit, v.Single(x => x.GroupId == 2).Features.ToString());
    }

    [Theory]
    [InlineData(40)]   // low E
    [InlineData(52)]
    [InlineData(64)]   // high e open
    [InlineData(76)]
    public void Accepts_the_played_note_and_rejects_its_neighbours(int midi)
    {
        var audio = new float[Rate * 2];
        Pluck(audio, 0.5, midi);
        var v = Run(audio, At(1, 0.5, midi), At(2, 0.5, midi + 1), At(3, 0.5, midi - 1), At(4, 0.5, midi + 2));
        Assert.Equal(4, v.Count);
        Assert.True(v.Single(x => x.GroupId == 1).Hit, $"played note: {v.Single(x => x.GroupId == 1).Features}");
        Assert.All(v.Where(x => x.GroupId != 1), x => Assert.False(x.Hit, $"wrong pitch {x.Midi}: {x.Features}"));
    }

    [Fact]
    public void Verifies_a_chord_and_catches_a_wrong_note_in_it()
    {
        var audio = new float[Rate * 2];
        int[] chord = [45, 52, 57, 61, 64];   // A major, open position
        foreach (var m in chord) Pluck(audio, 0.5 + (m - 45) * 0.0008, m, 0.15);
        var v = Run(audio, new ExpectedGroup(1, Rate / 2, Rate / 2 + 20 * 48, long.MaxValue, chord),
            new ExpectedGroup(2, Rate / 2, Rate / 2 + 20 * 48, long.MaxValue, [45, 52, 57, 60, 64]));   // C♮ instead of C♯
        Assert.All(v.Where(x => x.GroupId == 1), x => Assert.True(x.Hit, $"{x.Midi}: {x.Features}"));
        Assert.False(v.Single(x => x.GroupId == 2 && x.Midi == 60).Hit);
    }

    [Fact]
    public void A_ringing_note_that_is_not_struck_again_is_rejected_when_strict()
    {
        var audio = new float[Rate * 2];
        Pluck(audio, 0.3, 57);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Strict };
        verifier.Expect(At(1, 0.3, 57));
        verifier.Expect(At(2, 0.8, 57));   // still ringing, no new pluck
        var verdicts = new List<Verdict>();
        verifier.Push(audio, verdicts);
        Assert.True(verdicts.Single(x => x.GroupId == 1).Hit);
        Assert.False(verdicts.Single(x => x.GroupId == 2).Hit);
    }

    [Fact]
    public void Decides_soon_after_an_on_time_attack_and_finds_the_onset()
    {
        var audio = new float[Rate];
        Pluck(audio, 0.25, 50);
        var verifier = new NoteVerifier(Rate);   // 100 ms timing window
        verifier.Expect(At(1, 0.25, 50));
        var verdicts = new List<Verdict>();
        var at = 0;
        while (verdicts.Count == 0 && at < audio.Length) { verifier.Push(audio.AsSpan(at, 240), verdicts); at += 240; }
        Assert.Single(verdicts);
        Assert.InRange((at - 0.25 * Rate) / Rate, 0.06, 0.16);
        Assert.InRange(verdicts[0].TimingError, -0.015, 0.015);
    }

    [Fact]
    public void Without_an_attack_it_waits_out_the_timing_window()
    {
        var audio = new float[Rate];
        var verifier = new NoteVerifier(Rate);
        verifier.Expect(At(1, 0.25, 50));
        var verdicts = new List<Verdict>();
        verifier.Push(audio.AsSpan(0, (int)(0.47 * Rate)), verdicts);
        Assert.Empty(verdicts);
        verifier.Push(audio.AsSpan((int)(0.47 * Rate), (int)(0.02 * Rate)), verdicts);
        Assert.False(Assert.Single(verdicts).Hit);
    }

    [Theory]
    [InlineData(0.06)]
    [InlineData(-0.05)]
    public void A_late_or_early_note_is_judged_at_the_attack_and_its_timing_reported(double offBy)
    {
        var audio = new float[Rate * 2];
        Pluck(audio, 0.5 + offBy, 52);
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Strict };
        verifier.Expect(At(1, 0.5, 52));
        verifier.Expect(At(2, 0.5, 53));
        var verdicts = new List<Verdict>();
        verifier.Push(audio, verdicts);
        var hit = verdicts.Single(v => v.GroupId == 1);
        Assert.True(hit.Hit, $"{hit.Features}");
        Assert.InRange(hit.TimingError, offBy - 0.015, offBy + 0.015);
        Assert.False(verdicts.Single(v => v.GroupId == 2).Hit);
    }

    [Fact]
    public void A_track_tuned_a_quarter_tone_down_is_verified_with_its_cent_offset()
    {
        var audio = new float[Rate * 2];
        Pluck(audio, 0.5, 52, cents: -50);
        var v = Run(audio, At(1, 0.5, 52) with { Cents = -50 }, At(2, 0.5, 51) with { Cents = -50 }, At(3, 0.5, 53) with { Cents = -50 });
        Assert.True(v.Single(x => x.GroupId == 1).Hit, $"{v.Single(x => x.GroupId == 1).Features}");
        Assert.All(v.Where(x => x.GroupId != 1), x => Assert.False(x.Hit, $"{x.Midi}: {x.Features}"));
    }

    [Theory]
    [InlineData(0.0)]      // digital silence
    [InlineData(0.002)]    // pickup hum and hiss, about -54 dBFS
    public void Nothing_played_is_never_a_hit_even_when_lenient(double noise)
    {
        var random = new Random(3);
        var audio = new float[Rate * 3];
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)(noise * (random.NextDouble() * 2 - 1) * 1.7 + noise * Math.Sin(2 * Math.PI * 60 * i / Rate));
        var verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient };
        int[] notes = [40, 45, 50, 55, 59, 64, 52, 57];
        for (var k = 0; k < notes.Length; k++) verifier.Expect(At(k, 1.0 + k * 0.2, notes[k]));
        var verdicts = new List<Verdict>();
        verifier.Push(audio, verdicts);
        Assert.Equal(notes.Length, verdicts.Count);
        Assert.All(verdicts, v => Assert.False(v.Hit, $"{v.Midi}: {v.Features}"));
    }

    [Fact]
    public void Live_detector_times_notes_from_the_tap_clock_and_judges_them_on_its_thread()
    {
        var ring = Fretbuzz.Audio.Engine.NativeFloatRing.Allocate(1 << 18);
        using var live = new LiveDetector();
        try
        {
            const long cycle0 = 10_000_000_000, inputDelay = 3_000_000;   // 3 ms from playing to the engine
            const int block = 480;                                       // 10 ms
            ring.PublishTime(cycle0, Rate);
            live.Start(ring, Rate, inputDelay);
            while (live.SampleAt(cycle0) is null) Thread.Sleep(1);
            // Played at cycle0 + 0.5 s: the sample index must be where the block clock puts it, minus the input delay.
            var played = cycle0 + 500_000_000;
            var index = live.SampleAt(played)!.Value;
            Assert.Equal((long)Math.Round((500_000_000 + inputDelay) / 1e9 * Rate), index);

            var audio = new float[Rate * 2];
            Pluck(audio, index / (double)Rate, 55);
            live.Expect(new ExpectedGroup(7, index, index, long.MaxValue, [55]));
            live.Expect(new ExpectedGroup(8, index, index, long.MaxValue, [56]));
            for (var b = 0; b < audio.Length / block; b++)
            {
                ring.PublishTime(cycle0 + b * 10_000_000L, Rate);
                ring.Write(audio.AsSpan(b * block, block));
            }
            var verdicts = new List<Verdict>();
            var deadline = Environment.TickCount64 + 5000;
            while (verdicts.Count < 2 && Environment.TickCount64 < deadline)
                if (live.TryTake(out var v)) verdicts.Add(v); else Thread.Sleep(5);
            Assert.True(verdicts.Single(v => v.GroupId == 7).Hit);
            Assert.False(verdicts.Single(v => v.GroupId == 8).Hit);
        }
        finally
        {
            live.Stop();
            ring.Free();
        }
    }
}
