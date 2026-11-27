using Fretbuzz.Game.Hands;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Tests;

public class FingeringTests
{
    private static Fingering Plan(Note[] notes, HandPosition[]? hands = null, bool useChart = true)
    {
        var track = new Track { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes], HandPositions = [.. hands ?? []] };
        var chart = new ChartData(new Song { Tracks = [track] }, track);
        return useChart ? chart.Fingering : FingeringPlanner.Plan(chart.Notes, chart.Strings, chart.HandPositions, chart.NextOnString, useChart: false);
    }

    /// <summary>Notes a quarter of a second apart: (string, fret) pairs.</summary>
    private static Note[] Run(params (int String, int Fret)[] notes) => [.. notes.Select((n, i) => new Note(1 + i * 0.25, n.String, n.Fret))];

    [Fact]
    public void A_pentatonic_box_is_a_finger_per_fret()
    {
        // A minor pentatonic at the 5th fret, low to high.
        var f = Plan(Run((0, 5), (0, 8), (1, 5), (1, 7), (2, 5), (2, 7), (3, 5), (3, 7), (4, 5), (4, 8), (5, 5), (5, 8)));
        Assert.Equal([1, 4, 1, 3, 1, 3, 1, 3, 1, 4, 1, 4], f.Fingers.Select(x => (int)x));
        Assert.Equal([new HandShift(1, 5)], f.Positions);
    }

    [Fact]
    public void Three_notes_a_string_with_whole_steps_stretch_the_index_not_the_pinky()
    {
        var f = Plan(Run((0, 3), (0, 5), (0, 7), (1, 3), (1, 5), (1, 7)));
        Assert.Equal([1, 2, 4, 1, 2, 4], f.Fingers.Select(x => (int)x));
        Assert.Single(f.Positions);
    }

    [Fact]
    public void A_run_up_one_string_shifts_the_hand()
    {
        var f = Plan(Run((2, 2), (2, 4), (2, 5), (2, 7), (2, 9), (2, 10), (2, 12), (2, 14)));
        Assert.True(f.Positions.Length >= 2);
        Assert.All(f.Fingers, x => Assert.InRange(x, 1, 4));
        // Every note is within the hand's reach from where the hand is.
        for (var i = 0; i < f.Fingers.Length; i++)
            Assert.InRange(2 + new[] { 0, 2, 3, 5, 7, 8, 10, 12 }[i] - f.PositionAt(1 + i * 0.25), -1, 4);
    }

    [Fact]
    public void Open_strings_take_no_finger_and_tapped_notes_are_the_picking_hands()
    {
        var f = Plan([new(1, 0, 0), new(1.5, 0, 5), new(2, 0, 12) { Techniques = Technique.Tap }]);
        Assert.Equal([-1, 1, -1], f.Fingers.Select(x => (int)x));
        Assert.Equal([false, false, true], f.Picking);
    }

    [Fact]
    public void The_charts_own_fingers_are_kept()
    {
        var f = Plan([new(1, 2, 7) { Finger = 2 }, new(1.5, 2, 9) { Finger = 4 }]);
        Assert.Equal([2, 4], f.Fingers.Select(x => (int)x));
        Assert.Equal([true, true], f.FromChart);
        Assert.Equal(6, f.PositionAt(1));
    }

    [Fact]
    public void Fingers_no_hand_holds_are_not_kept()
    {
        // The pinky on a lower fret than the index.
        var f = Plan([new(1, 2, 5) { Finger = 4 }, new(1, 3, 7) { Finger = 1 }]);
        Assert.Equal([false, false], f.FromChart);
        Assert.True(f.Fingers[0] < f.Fingers[1]);
    }

    [Fact]
    public void The_hand_follows_the_charts_hand_positions()
    {
        Assert.Equal(3, Plan(Run((2, 7)), [new HandPosition(0, 5, 4)]).Fingers[0]);
        Assert.Equal(1, Plan(Run((2, 7)), [new HandPosition(0, 7, 4)]).Fingers[0]);
        // Without them (the planner measured against a chart) the position is the planner's own.
        Assert.Equal(1, Plan(Run((2, 7)), [new HandPosition(0, 5, 4)], useChart: false).Fingers[0]);
    }

    [Fact]
    public void A_bend_is_the_ring_fingers()
    {
        var f = Plan([new(1, 4, 8) { MaxBend = 2, Sustain = 1 }]);
        Assert.Equal(3, f.Fingers[0]);
    }

    [Fact]
    public void A_slide_keeps_its_finger_and_takes_the_hand_along()
    {
        var f = Plan([new(1, 2, 5) { SlideTo = 9, Sustain = 0.5 }, new(1.5, 2, 9), new(1.75, 2, 11), new(2, 2, 12)]);
        Assert.Equal(f.Fingers[0], f.Fingers[1]);
        Assert.True(f.PositionAt(1.6) - f.PositionAt(1.0) == 4);
    }

    [Fact]
    public void Hammer_ons_and_pull_offs_stay_in_one_position_on_different_fingers()
    {
        var f = Plan([new(1, 2, 5), new(1.1, 2, 7) { Techniques = Technique.HammerOn }, new(1.2, 2, 8) { Techniques = Technique.HammerOn },
            new(1.3, 2, 7) { Techniques = Technique.PullOff }, new(1.4, 2, 5) { Techniques = Technique.PullOff }]);
        Assert.Equal([1, 3, 4, 3, 1], f.Fingers.Select(x => (int)x));
        Assert.Single(f.Positions);
    }

    [Fact]
    public void A_chord_without_fingers_gets_a_chord_books()
    {
        // An open C: x32010.
        var f = Plan([new(1, 1, 3), new(1, 2, 2), new(1, 3, 0), new(1, 4, 1), new(1, 5, 0)]);
        Assert.Equal([3, 2, -1, 1, -1], f.Fingers.Select(x => (int)x));
    }

    [Fact]
    public void A_power_chord_is_index_ring_pinky()
    {
        var f = Plan([new(1, 0, 5), new(1, 1, 7), new(1, 2, 7)]);
        Assert.Equal([1, 3, 4], f.Fingers.Select(x => (int)x));
    }
}
