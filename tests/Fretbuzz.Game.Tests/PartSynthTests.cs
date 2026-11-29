using Fretbuzz.Songs.Audio;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Tests;

public sealed class PartSynthTests
{
    private const int Rate = 48000;

    private static Track Guitar(params Note[] notes)
    {
        var track = new Track { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64] };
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
        return 69 + 12 * Math.Log2(Rate / period / 440);
    }

    [Fact]
    public void A_note_right_at_the_start_of_the_stretch_always_sounds()
    {
        // The human jitter once moved such a note before the stretch, and it was lost (a lesson's quiz note was silent).
        for (var seed = 1; seed <= 20; seed++)
        {
            var x = PartSynth.Render(Guitar(new Note(0, 1, 3) { Sustain = 1 }), 0, 1.5, Rate, seed);
            Assert.True(x.Max(Math.Abs) > 0.1f, $"seed {seed}");
        }
    }

    [Fact]
    public void A_note_sounds_at_its_fretted_pitch_and_the_result_is_a_pickup_level()
    {
        var x = PartSynth.Render(Guitar(new Note(0.1, 1, 0) { Sustain = 1 }, new Note(0.1, 4, 5) { Sustain = 1 }), 0, 1.5, Rate);
        Assert.Equal(PartSynth.Peak, x.Max(MathF.Abs), 3);
        var solo = PartSynth.Render(Guitar(new Note(0.1, 3, 9) { Sustain = 1 }), 0, 1.5, Rate); // E4
        Assert.Equal(64, Pitch(solo, 0.3), 1); // within 5 cents
    }

    [Fact]
    public void A_bend_raises_the_pitch_along_its_curve()
    {
        var bent = new Note(0.1, 3, 9) { Sustain = 1, MaxBend = 2, Bend = [new BendPoint(0.3, 2)] };
        var x = PartSynth.Render(Guitar(bent), 0, 1.5, Rate);
        Assert.Equal(66, Pitch(x, 0.6), 1);
    }

    [Fact]
    public void The_next_note_on_a_string_stops_the_one_ringing_there()
    {
        var x = PartSynth.Render(Guitar(new Note(0.1, 3, 9), new Note(0.6, 3, 7) { Sustain = 0.1 }), 0, 1.5, Rate);
        // D4, not E4 underneath (the open strings ringing along pull the estimate by a few cents).
        Assert.InRange(Pitch(x, 0.65), 61.8, 62.2);
        // After its sustain the string rings out (as a real one does), still D4: the E4 doesn't come back.
        Assert.InRange(Pitch(x, 1.0), 61.8, 62.2);
    }
}
