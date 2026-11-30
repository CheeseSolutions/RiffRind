using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Charts.Guitar.Hands;
using Fretbuzz.Charts;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Tests;

public class PickingTests
{
    private static GuitarChart Chart(GuitarNote[] notes, Chord[]? chords = null, double beat = 0.5)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes], Chords = [.. chords ?? []], Shapes = [new ChordShape("E", [0, 2, 2, 1, 0, 0], [-1, 2, 3, 1, -1, -1])] };
        var song = new Song { Parts = [track], Beats = [.. Enumerable.Range(0, 40).Select(i => new Beat(i * beat, i / 4))] };
        return new GuitarChart(song, track);
    }

    [Fact]
    public void Slow_notes_are_all_down_and_sixteenths_alternate_from_the_beat()
    {
        var slow = Chart([new(1, 2, 5), new(1.5, 2, 7), new(2, 2, 5)]);
        Assert.All(slow.Picking.Events, e => Assert.False(e.Up));
        // Sixteenths at 120: down up down up; a run that starts off the beat starts up.
        var fast = Chart([new(1, 2, 5), new(1.125, 2, 7), new(1.25, 2, 5), new(1.375, 2, 7), new(2.125, 2, 5), new(2.25, 2, 7)]);
        Assert.Equal([false, true, false, true, true, false], fast.Picking.Events.Select(e => e.Up));
    }

    [Fact]
    public void Legato_tapped_and_tied_notes_are_not_picked()
    {
        var chart = Chart([new(1, 2, 5) { Techniques = Technique.LinkNext, Sustain = 0.5 }, new(1.5, 2, 5), new(2, 2, 7) { Techniques = Technique.HammerOn },
            new(2.5, 2, 5) { Techniques = Technique.PullOff }, new(3, 2, 12) { Techniques = Technique.Tap }, new(3.5, 3, 5)]);
        Assert.Equal([1.0, 3.5], chart.Picking.Events.Select(e => e.Time));
    }

    [Fact]
    public void The_charts_strokes_win_and_a_chord_is_one_stroke_over_its_strings()
    {
        var chart = Chart([new(1, 2, 5) { Stroke = Stroke.Up }, new(2, 0, 0) { Chord = 0 }, new(2, 1, 2) { Chord = 0 }, new(2, 2, 2) { Chord = 0 }, new(2, 5, 0) { Chord = 0 }],
            [new Chord(2, 0, ChordStyle.StrumUp | ChordStyle.PalmMute, 0)]);
        var events = chart.Picking.Events;
        Assert.True(events[0].Up && events[0].FromChart);
        Assert.Equal((0, 5, true, true), (events[1].LowString, events[1].HighString, events[1].Up, events[1].PalmMute));
    }

    [Fact]
    public void The_pick_crosses_its_string_at_the_note_in_the_strokes_direction()
    {
        var chart = Chart([new(1, 2, 5), new(1.125, 2, 7)]);
        PickPose before = default, at = default, after = default, up = default;
        chart.Picking.At(0.985, ref before);
        chart.Picking.At(1.0, ref at);
        chart.Picking.At(1.02, ref after);
        Assert.Equal(1, at.Through);
        Assert.Equal(2, at.Row, 2);
        Assert.True(before.Row < 2 && after.Row > 2);
        // The up stroke comes back.
        chart.Picking.At(1.125, ref up);
        Assert.Equal(2, up.Row, 2);
        chart.Picking.At(1.145, ref up);
        Assert.True(up.Row < 2);
    }

    [Fact]
    public void A_palm_mute_brings_the_heel_down_and_a_tremolo_keeps_the_pick_swinging()
    {
        var chart = Chart([new(1, 0, 0) { Techniques = Technique.PalmMute }, new(1.5, 0, 0) { Techniques = Technique.PalmMute }, new(4, 2, 5) { Techniques = Technique.Tremolo, Sustain = 1 }]);
        PickPose pose = default;
        chart.Picking.At(1.25, ref pose);
        Assert.Equal(1, pose.Mute, 3);
        chart.Picking.At(4.5, ref pose);
        Assert.Equal(0, pose.Mute, 3);
        Assert.Equal(1, pose.Through);
        float low = 9, high = -9;
        for (var t = 4.1; t < 4.9; t += 0.005)
        {
            chart.Picking.At(t, ref pose);
            low = Math.Min(low, pose.Row);
            high = Math.Max(high, pose.Row);
        }
        Assert.True(low < 1.7 && high > 2.3);
    }

    [Fact]
    public void The_stroke_after_a_tremolo_is_counted_from_the_beat_like_any_other()
    {
        // A tremolo that lasts until the next note, which is off the beat in eighths: up, then down on the beat.
        var chart = Chart([new(1, 2, 5) { Techniques = Technique.Tremolo, Sustain = 0.75 }, new(1.75, 2, 7), new(2, 2, 5)]);
        Assert.True(chart.Picking.Events[1].Up);
        Assert.False(chart.Picking.Events[2].Up);
    }

    [Fact]
    public void A_wide_strum_right_after_a_note_does_not_confuse_the_pick()
    {
        GuitarNote[] notes = [new(1, 0, 3), .. Enumerable.Range(0, 6).Select(s => new GuitarNote(1.01, s, 3))];
        var chart = Chart(notes);
        var pose = new PickPose();
        // (The two strokes overlap: the pick goes over to the strum once, it doesn't flicker between them.)
        var before = float.NaN;
        var jumps = 0;
        for (var t = 0.9; t < 1.2; t += 0.001)
        {
            chart.Picking.At(t, ref pose);
            Assert.True(float.IsFinite(pose.Row));
            if (!float.IsNaN(before) && MathF.Abs(pose.Row - before) > 1) jumps++;
            before = pose.Row;
        }
        Assert.InRange(jumps, 0, 1);
    }
}
