using Fretbuzz.Songs.Guitar;
using Fretbuzz.Synth;
using Fretbuzz.Songs;

namespace Fretbuzz.Synth.Tests;

public sealed class PartSynthTests
{
    private const int Rate = 48000;

    private static GuitarPart Guitar(params GuitarNote[] notes)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64] };
        track.Notes.AddRange(notes);
        return track;
    }

    /// <summary>The strongest period in [<paramref name="from"/>, +0.1 s) by autocorrelation, as a MIDI pitch.</summary>
    private static double Pitch(float[] x, double from)
    {
        var start = (int)(from * Rate);
        const int window = 4800;
        int best = 0;
        double bestScore = double.MinValue;
        for (var lag = Rate / 1500; lag < Rate / 60; lag++)
        {
            double sum = 0;
            for (var i = 0; i < window; i++) sum += x[start + i] * x[start + i + lag];
            if (sum > bestScore) (bestScore, best) = (sum, lag);
        }
        // Parabolic peak for a fraction of a sample.
        double R(int lag) { double s = 0; for (var i = 0; i < window; i++) s += x[start + i] * x[start + i + lag]; return s; }
        double a = R(best - 1), b = R(best), c = R(best + 1);
        var period = best + 0.5 * (a - c) / (a - 2 * b + c);
        return Music.Notes.Midi(Rate / period);
    }

    [Fact]
    public void A_note_right_at_the_start_of_the_stretch_always_sounds()
    {
        // The human jitter once moved such a note before the stretch, and it was lost (a lesson's quiz note was silent).
        for (var seed = 1; seed <= 20; seed++)
        {
            var x = PartSynth.Render(Guitar(new GuitarNote(0, 1, 3) { Sustain = 1 }), 0, 1.5, Rate, seed);
            Assert.True(x.Max(Math.Abs) > 0.1f, $"seed {seed}");
        }
    }

    [Fact]
    public void A_note_sounds_at_its_fretted_pitch_and_the_result_is_a_pickup_level()
    {
        var x = PartSynth.Render(Guitar(new GuitarNote(0.1, 1, 0) { Sustain = 1 }, new GuitarNote(0.1, 4, 5) { Sustain = 1 }), 0, 1.5, Rate);
        Assert.Equal(PartSynth.Peak, x.Max(MathF.Abs), 3);
        var solo = PartSynth.Render(Guitar(new GuitarNote(0.1, 3, 9) { Sustain = 1 }), 0, 1.5, Rate); // E4
        Assert.Equal(64, Pitch(solo, 0.3), 1); // within 5 cents
    }

    [Fact]
    public void A_bend_raises_the_pitch_along_its_curve()
    {
        var bent = new GuitarNote(0.1, 3, 9) { Sustain = 1, MaxBend = 2, Bend = [new BendPoint(0.3, 2)] };
        var x = PartSynth.Render(Guitar(bent), 0, 1.5, Rate);
        Assert.Equal(66, Pitch(x, 0.6), 1);
    }

    [Fact]
    public void A_slide_glides_as_the_highway_draws_it()
    {
        // B string fret 5 → 7 over a second: at 0.9 s the highway's tail is all but at fret 7 (a straight slide over
        // the last 60 % would still be a third of a semitone short).
        var slide = new GuitarNote(0.1, 4, 5) { Sustain = 1, SlideTo = 7 };
        var x = PartSynth.Render(Guitar(slide), 0, 1.5, Rate);
        foreach (var at in new[] { 0.3, 0.5, 0.7, 0.9 })                // the pitch is where the tail is (mid-window)
            Assert.Equal(59 + slide.FretAt(at + 0.05), Pitch(x, at), 0.1);
        Assert.True(Pitch(x, 0.1 + 0.9) > 65.85);
    }

    [Fact]
    public void A_vibrato_only_pushes_the_pitch_up()
    {
        var x = PartSynth.Render(Guitar(new GuitarNote(0.1, 3, 9) { Sustain = 1.2, Techniques = Technique.Vibrato }), 0, 1.5, Rate);
        // (The autocorrelation here loses a moving pitch now and then, far below: those windows are left out.)
        var pitches = Enumerable.Range(0, 30).Select(i => Pitch(x, 0.45 + i * 0.02)).Where(p => p > 60).ToArray();
        Assert.True(pitches.Length > 15);
        Assert.True(pitches.Min() > 64 - 0.05);                         // never below the fretted note
        Assert.True(pitches.Max() > 64 + 0.25);                         // and up toward the vibrato's depth
    }

    [Fact]
    public void The_next_note_on_a_string_stops_the_one_ringing_there()
    {
        var x = PartSynth.Render(Guitar(new GuitarNote(0.1, 3, 9), new GuitarNote(0.6, 3, 7) { Sustain = 0.1 }), 0, 1.5, Rate);
        // D4, not E4 underneath (the open strings ringing along pull the estimate by a few cents).
        Assert.InRange(Pitch(x, 0.65), 61.8, 62.2);
        // After its sustain the string rings out (as a real one does), still D4: the E4 doesn't come back.
        Assert.InRange(Pitch(x, 1.0), 61.8, 62.2);
    }
}

public sealed class PartSynthTechniqueTests
{
    private const int Rate = 48000;

    private static float[] Render(params GuitarNote[] notes)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64] };
        track.Notes.AddRange(notes);
        return PartSynth.Render(track, 0, notes.Max(n => n.Time + n.Sustain) + 0.5, Rate);
    }

    private static double Rms(float[] x, double from, double to)
    {
        int a = (int)(from * Rate), b = Math.Min(x.Length, (int)(to * Rate));
        double sum = 0;
        for (var i = a; i < b; i++) sum += x[i] * x[i];
        return Math.Sqrt(sum / Math.Max(1, b - a));
    }

    /// <summary>Magnitude at <paramref name="hz"/> over [from, +0.2 s) (a Goertzel filter, Hann window).</summary>
    private static double At(float[] x, double from, double hz)
    {
        var start = (int)(from * Rate);
        const int n = 9600;
        var w = 2 * Math.PI * hz / Rate;
        double s1 = 0, s2 = 0;
        for (var i = 0; i < n; i++)
        {
            var v = x[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
            var s0 = v + 2 * Math.Cos(w) * s1 - s2;
            (s2, s1) = (s1, s0);
        }
        return Math.Sqrt(s1 * s1 + s2 * s2 - 2 * Math.Cos(w) * s1 * s2);
    }

    private static double Hz(double midi) => Music.Notes.Frequency(midi);

    /// <summary>Above 1.5 kHz against the whole: how bright.</summary>
    private static double Brightness(float[] x, double from) =>
        Enumerable.Range(1, 40).Sum(k => At(x, from, 1500 + 100 * k)) / Enumerable.Range(1, 60).Sum(k => At(x, from, 50 * k));

    [Fact]
    public void A_palm_mute_dies_sooner_and_darker_than_the_open_note_and_too_far_in_chokes_it()
    {
        var open = Render(new GuitarNote(0.1, 0, 0) { Sustain = 1 });
        var muted = Render(new GuitarNote(0.1, 0, 0) { Sustain = 1, Techniques = Technique.PalmMute });
        var choked = Render(new GuitarNote(0.1, 0, 0) { Sustain = 1, Techniques = Technique.PalmMute | Technique.Mute });
        double Decay(float[] x) => Rms(x, 0.3, 0.4) / Rms(x, 0.1, 0.2);
        Assert.True(Decay(muted) < Decay(open) / 3, $"muted {Decay(muted):0.000} open {Decay(open):0.000}");
        Assert.True(Decay(choked) < Decay(muted) / 3, $"choked {Decay(choked):0.000} muted {Decay(muted):0.000}");
        Assert.True(Brightness(muted, 0.12) < Brightness(open, 0.12));
    }

    [Fact]
    public void A_natural_harmonic_sounds_its_node_and_hardly_anything_else()
    {
        // The 12th-fret harmonic on the G string: G4, an octave up; little of the partials above it.
        var x = Render(new GuitarNote(0.1, 3, 12) { Sustain = 1.5, Techniques = Technique.Harmonic });
        var g4 = At(x, 0.4, Hz(67));
        Assert.True(g4 > 5 * At(x, 0.4, Hz(55)), "the open string's fundamental is gone");
        // Purer than the same note fretted: much less of the partial above (a real 12th-fret harmonic: 10-20 dB under).
        var fretted = Render(new GuitarNote(0.1, 3, 12) { Sustain = 1.5 });
        double Purity(float[] y) => At(y, 0.4, Hz(67)) / At(y, 0.4, Hz(79));
        Assert.True(Purity(x) > 2 * Purity(fretted), $"harmonic {Purity(x):0.0}, fretted {Purity(fretted):0.0}");
    }

    [Fact]
    public void A_pinch_harmonic_squeals_a_partial_over_a_weak_note()
    {
        var x = Render(new GuitarNote(0.1, 2, 5) { Sustain = 1, Techniques = Technique.PinchHarmonic }); // G3
        var plain = Render(new GuitarNote(0.1, 2, 5) { Sustain = 1 });
        var partial = Hz(55 + 19);
        Assert.True(At(x, 0.2, partial) > 2 * At(x, 0.2, Hz(55)), "the partial is louder than the note");
        Assert.True(At(plain, 0.2, partial) < At(plain, 0.2, Hz(55)), "a plain note is the other way round");
    }

    [Fact]
    public void A_tremolo_picked_note_is_many_picks_and_staccato_stops_short()
    {
        var x = Render(new GuitarNote(0.1, 2, 5) { Sustain = 1, Techniques = Technique.Tremolo });
        // Onsets: rises of the 10 ms envelope by half or more.
        var env = Enumerable.Range(0, (int)(1.2 * 100)).Select(k => Rms(x, k * 0.01, k * 0.01 + 0.01)).ToArray();
        var onsets = Enumerable.Range(1, env.Length - 1).Count(k => env[k] > 1.5 * env[k - 1] && env[k] > 0.01);
        Assert.InRange(onsets, 9, 16);

        var held = Render(new GuitarNote(0.1, 2, 5) { Sustain = 0.6 });
        var staccato = Render(new GuitarNote(0.1, 2, 5) { Sustain = 0.6, Techniques = Technique.Staccato });
        Assert.True(Rms(staccato, 0.4, 0.6) < Rms(held, 0.4, 0.6) / 10);
    }

    [Fact]
    public void An_accent_is_louder()
    {
        var x = Render(new GuitarNote(0.1, 2, 5) { Sustain = 0.4 }, new GuitarNote(0.6, 2, 5) { Sustain = 0.4, Techniques = Technique.Accent });
        Assert.True(Rms(x, 0.6, 0.8) > 1.3 * Rms(x, 0.1, 0.3));
    }

    [Fact]
    public void A_keyboard_part_is_played_on_the_built_in_keys_note_for_note()
    {
        var part = new Fretbuzz.Songs.Keyboard.KeyboardPart { Name = "Keys" };
        part.Notes.AddRange([new(0.5, 0.25, 60, 100), new(1.0, 0.25, 64, 40), new(3.0, 0.5, 67)]);
        var sound = PartSynth.Render(part, 0, 2, Rate);
        float Peak(double from, double to) => sound.AsSpan((int)(from * Rate), (int)((to - from) * Rate)).ToArray().Max(MathF.Abs);
        Assert.Equal(0f, Peak(0, 0.499));
        Assert.True(Peak(0.5, 0.75) > 0.05f, "the first note sounds from its time");
        Assert.True(Peak(0.95, 0.999) < 0.2f * Peak(0.5, 0.75), "and is damped when its key is let go");
        Assert.True(Peak(1.0, 1.25) < 0.5f * Peak(0.5, 0.75), "a soft stroke is quieter");
        Assert.True(sound.Length >= 2 * Rate && sound.Length < 4 * Rate, "the stretch, and no more than the ring-out after it");
        Assert.True(Peak(1.9, 2.0) < 0.001f, "the note after the stretch isn't played");
        Assert.Equal(sound, PartSynth.Render(part, 0, 2, Rate));
        // From the middle: sample 0 is the stretch's start.
        var later = PartSynth.Render(part, 1.0, 2, Rate);
        Assert.True(later.AsSpan(0, Rate / 4).ToArray().Max(MathF.Abs) > 0.005f);
    }
}
