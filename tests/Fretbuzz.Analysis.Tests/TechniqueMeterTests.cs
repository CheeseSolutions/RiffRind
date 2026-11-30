using Fretbuzz.Songs.Guitar;
using Fretbuzz.Synth;
using Fretbuzz.Analysis.Technique;
using Fretbuzz.Songs;

namespace Fretbuzz.Analysis.Tests;

using Technique = Fretbuzz.Songs.Guitar.Technique;

/// <summary>The technique meter on the synthesized guitar, whose techniques are known exactly.</summary>
public sealed class TechniqueMeterTests
{
    private const int Rate = 48000;
    private static readonly int[] Tuning = [40, 45, 50, 55, 59, 64];

    private static float[] Render(params GuitarNote[] notes)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = Tuning };
        track.Notes.AddRange(notes);
        return PartSynth.Render(track, 0, notes.Max(n => n.Time + n.Sustain) + 0.5, Rate);
    }

    private static TechniqueReport Measure(float[] take, params MeteredNote[] notes) => TechniqueMeter.Measure(take, Rate, notes);

    [Fact]
    public void A_bend_is_measured_against_its_target()
    {
        // G string, 7th fret (D4, 62) bent a whole step to E4.
        var full = new GuitarNote(0.1, 3, 7) { Sustain = 1.2, MaxBend = 2, Bend = [new BendPoint(0.1, 0), new BendPoint(0.4, 2)] };
        var flat = full with { MaxBend = 1.5, Bend = [new BendPoint(0.1, 0), new BendPoint(0.4, 1.5)] };
        var right = Measure(Render(full), new MeteredNote(Metered.Bend, 0.1, 1.3, 62, 64)).Bends!;
        var under = Measure(Render(flat), new MeteredNote(Metered.Bend, 0.1, 1.3, 62, 64)).Bends!;
        Assert.InRange(right.MeanCents, -15, 15);
        Assert.InRange(under.MeanCents, -65, -35);
    }

    [Fact]
    public void Vibrato_rate_and_width_are_measured()
    {
        var x = Render(new GuitarNote(0.1, 3, 7) { Sustain = 2, Techniques = Technique.Vibrato });
        var v = Measure(x, new MeteredNote(Metered.Vibrato, 0.1, 2.1, 62, 62)).Vibrato!;
        Assert.InRange(v.RateHz, 4.8, 6.2); // the synth's 5.5 Hz
        Assert.InRange(v.WidthCents, 12, 28); // its 20 cents
        Assert.True(v.Unevenness < 0.3, $"unevenness {v.Unevenness:0.00}");
    }

    [Fact]
    public void Uneven_tremolo_spreads_more_than_even()
    {
        var even = Render(new GuitarNote(0.1, 2, 5) { Sustain = 1.5, Techniques = Technique.Tremolo });
        var random = new Random(3);
        var uneven = Render([.. Enumerable.Range(0, 18).Select(k => new GuitarNote(0.1 + k * 0.08 + (random.NextDouble() - 0.5) * 0.04, 2, 5))]);
        var a = Measure(even, new MeteredNote(Metered.Tremolo, 0.1, 1.6, 55, 55)).Tremolo!;
        var b = Measure(uneven, new MeteredNote(Metered.Tremolo, 0.1, 1.6, 55, 55)).Tremolo!;
        Assert.True(a.PicksPerSecond is > 10 and < 16, $"{a.PicksPerSecond:0.0} picks a second ({a.Count}), spread {a.SpreadMs:0.0} ms");
        Assert.True(b.SpreadMs > 2 * a.SpreadMs, $"even {a.SpreadMs:0.0} ms, uneven {b.SpreadMs:0.0} ms");
    }

    [Fact]
    public void A_palm_mute_decays_against_the_open_notes_and_a_pinch_squeals()
    {
        var x = Render(new GuitarNote(0.1, 0, 0) { Sustain = 0.6 }, new GuitarNote(1.0, 0, 0) { Sustain = 0.6, Techniques = Technique.PalmMute });
        var mute = Measure(x, new MeteredNote(Metered.Open, 0.1, 0.95, 40, 40), new MeteredNote(Metered.PalmMute, 1.0, 1.6, 40, 40)).PalmMute!;
        Assert.True(mute.Decay < 0.5, $"decay {mute.Decay:0.00}");

        var pinch = Render(new GuitarNote(0.1, 2, 5) { Sustain = 1, Techniques = Technique.PinchHarmonic }, new GuitarNote(1.5, 2, 5) { Sustain = 1 });
        var p = Measure(pinch, new MeteredNote(Metered.PinchHarmonic, 0.1, 1.4, 55, 55), new MeteredNote(Metered.PinchHarmonic, 1.5, 2.5, 55, 55)).Pinch!;
        Assert.Equal(2, p.Count);
        Assert.Equal(1, p.Squealed); // the pinched one, not the plain one
    }
}
