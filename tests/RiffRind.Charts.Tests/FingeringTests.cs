using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Tests;

public class FingeringTests
{
    private static Fingering Plan(GuitarNote[] notes, HandPosition[]? hands = null, bool useChart = true)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes], HandPositions = [.. hands ?? []] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        return useChart ? chart.Fingering : FingeringPlanner.Plan(chart.Notes, chart.Strings, chart.HandPositions, chart.NextOnString, chart.Forces, useChart: false);
    }

    /// <summary>Notes a quarter of a second apart: (string, fret) pairs.</summary>
    private static GuitarNote[] Run(params (int String, int Fret)[] notes) => [.. notes.Select((n, i) => new GuitarNote(1 + i * 0.25, n.String, n.Fret))];

    /// <summary>One note struck over and over is under the finger the hand's place gives it, whatever finger the
    /// same note has in another passage (Hurricane's intro took the middle finger a later lick has there).</summary>
    [Fact]
    public void A_repeated_note_keeps_its_own_finger_whatever_it_has_elsewhere()
    {
        var notes = new List<GuitarNote>();
        for (var k = 0; k < 12; k++) notes.Add(new(1 + k * 0.125, 3, 9));
        // Later, at another place on the neck, the same note is the middle finger's, many times.
        for (var r = 0; r < 6; r++)
            foreach (var (k, fret) in new[] { 8, 9, 9, 9, 9, 10, 9, 9, 9 }.Index()) notes.Add(new(10 + r * 2 + k * 0.125, 3, fret));
        var f = Plan([.. notes]);
        Assert.All(f.Fingers[..12].ToArray(), finger => Assert.Equal(1, finger));
    }

    /// <summary>Within one position a fret is one finger's on every string, and a whole step above the index is the
    /// ring finger's: a blues run down the box (15-12, 15-12, 14-12, 14-12).</summary>
    [Fact]
    public void A_fret_keeps_its_finger_across_the_strings()
    {
        var f = Plan([.. Run((4, 15), (4, 12), (3, 15), (3, 12), (2, 14), (2, 12), (1, 14), (1, 12)).Select(n => n with { Time = 1 + (n.Time - 1) * 0.4 })]);
        var fingers = f.Fingers.ToArray();
        Assert.Equal(fingers[0], fingers[2]);
        Assert.Equal(3, fingers[4]);
        Assert.Equal(3, fingers[6]);
    }

    /// <summary>Hurricane's outro lick in the box at the 12th fret: the ring finger bends the G string at 14 and stays
    /// there; the B string's 15th fret is the little finger's, the 12th frets the index's. Nothing jumps.</summary>
    [Fact]
    public void Fingers_keep_their_frets_in_the_hands_frame()
    {
        GuitarNote Bend(double t) => new(t, 3, 14) { Bend = [new BendPoint(0, 0), new BendPoint(0.1, 2)], MaxBend = 2, Sustain = 0.18 };
        var notes = new List<GuitarNote>();
        for (var r = 0; r < 3; r++)
        {
            var t = 1 + r * 0.48;
            notes.AddRange([Bend(t), new(t + 0.24, 5, 12), new(t + 0.36, 4, 15), new(t + 0.42, 4, 12) { Techniques = Technique.PullOff }]);
        }
        var f = Plan([.. notes], [new HandPosition(1, 12, 4)], useChart: true);
        Assert.Equal([3, 1, 4, 1, 3, 1, 4, 1, 3, 1, 4, 1], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Single(f.Positions.ToArray());
    }

    /// <summary>Two fingers side by side in a fret (two strings bent together), then the next string down at that
    /// fret: the finger on the lower string goes over to it; the other one doesn't cross over it.</summary>
    [Fact]
    public void A_finger_does_not_cross_over_the_one_beside_it_in_a_fret()
    {
        GuitarNote Bent(double t, int s) => new(t, s, 14) { Chord = 0, Sustain = 0.18, MaxBend = 1, Bend = [new BendPoint(t + 0.1, 1)] };
        // (Hurricane's solo at 173 s: the D string's 14th fret between the two-string bends.)
        GuitarNote Off(double t, int st) => new(t, st, 12) { Chord = 1, Techniques = Technique.PullOff };
        GuitarNote[] notes = [new(1.04, 3, 12), new(1.13, 2, 14), new(1.22, 2, 12), Bent(1.40, 3), Bent(1.40, 4), Bent(1.64, 3), Bent(1.64, 4),
            Off(1.82, 3), Off(1.82, 4), new(1.88, 2, 14), Bent(2.12, 3), Bent(2.12, 4)];
        var f = Plan(notes, [new HandPosition(1, 12, 4)], useChart: true);
        var fingers = f.Fingers.ToArray();
        Assert.Equal((2, 3), (fingers[3], fingers[4]));
        Assert.Equal(2, fingers[9]);
        Assert.Equal((2, 3), (fingers[10], fingers[11]));
    }

    [Fact]
    public void A_pentatonic_box_is_a_finger_per_fret()
    {
        // A minor pentatonic at the 5th fret, low to high.
        var f = Plan(Run((0, 5), (0, 8), (1, 5), (1, 7), (2, 5), (2, 7), (3, 5), (3, 7), (4, 5), (4, 8), (5, 5), (5, 8)));
        Assert.Equal([1, 4, 1, 3, 1, 3, 1, 3, 1, 4, 1, 4], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Equal([new HandShift(1, 5)], f.Positions.ToArray());
    }

    [Fact]
    public void Three_notes_a_string_two_whole_steps_apart_are_stretched_1_2_4()
    {
        // (From the fifth fret: at the third the same span is all a medium hand reaches, and gliding up is as good.)
        var f = Plan(Run((0, 5), (0, 7), (0, 9), (1, 5), (1, 7), (1, 9)));
        Assert.Equal([1, 2, 4, 1, 2, 4], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Single(f.Positions.ToArray());
    }

    [Fact]
    public void Three_notes_a_string_take_the_finger_the_half_step_asks_for()
    {
        // Half step then whole step 1-2-4, whole then half 1-3-4 (docs/fingering.md, the hand's frame).
        Assert.Equal([1, 2, 4], Plan(Run((2, 7), (2, 8), (2, 10))).Fingers.ToArray().Select(x => (int)x));
        Assert.Equal([1, 3, 4], Plan(Run((2, 7), (2, 9), (2, 10))).Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void A_run_up_one_string_shifts_the_hand()
    {
        var f = Plan(Run((2, 2), (2, 4), (2, 5), (2, 7), (2, 9), (2, 10), (2, 12), (2, 14)));
        Assert.True(f.Positions.Length >= 2);
        Assert.All(f.Fingers.ToArray(), x => Assert.InRange(x, 1, 4));
        // Every note is within the hand's reach from where the hand is.
        for (var i = 0; i < f.Fingers.Length; i++)
            Assert.InRange(2 + new[] { 0, 2, 3, 5, 7, 8, 10, 12 }[i] - f.PositionAt(1 + i * 0.25), -1, 4);
    }

    [Fact]
    public void Open_strings_take_no_finger_and_tapped_notes_are_the_picking_hands()
    {
        var f = Plan([new(1, 0, 0), new(1.5, 0, 5), new(2, 0, 12) { Techniques = Technique.Tap }]);
        Assert.Equal([-1, 1, -1], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Equal([false, false, true], f.Tapped.ToArray());
    }

    [Fact]
    public void The_charts_own_fingers_are_kept()
    {
        var f = Plan([new(1, 2, 7) { Finger = 2 }, new(1.5, 2, 9) { Finger = 4 }]);
        Assert.Equal([2, 4], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Equal([true, true], f.FromChart.ToArray());
        Assert.Equal(6, f.PositionAt(1));
    }

    [Fact]
    public void Fingers_no_hand_holds_are_not_kept()
    {
        // The pinky on a lower fret than the index.
        var f = Plan([new(1, 2, 5) { Finger = 4 }, new(1, 3, 7) { Finger = 1 }]);
        Assert.Equal([false, false], f.FromChart.ToArray());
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
        Assert.Equal([1, 3, 4, 3, 1], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Single(f.Positions.ToArray());
    }

    [Fact]
    public void A_chord_without_fingers_gets_a_chord_books()
    {
        // An open C: x32010.
        var f = Plan([new(1, 1, 3), new(1, 2, 2), new(1, 3, 0), new(1, 4, 1), new(1, 5, 0)]);
        Assert.Equal([3, 2, -1, 1, -1], f.Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void A_power_chord_is_index_ring_pinky()
    {
        var f = Plan([new(1, 0, 5), new(1, 1, 7), new(1, 2, 7)]);
        Assert.Equal([1, 3, 4], f.Fingers.ToArray().Select(x => (int)x));
    }

    private static GuitarNote Ring(double time, int onString, int fret) => new(time, onString, fret) { Techniques = Technique.LetRing, Sustain = 0.2 };

    [Fact]
    public void An_arpeggiated_chord_left_ringing_is_held_as_the_chord()
    {
        // D: the G string's 2nd fret, the high E's 2nd, the B string's 3rd, one after the other, ringing on.
        var f = Plan([Ring(1, 3, 2), Ring(1.2, 5, 2), Ring(1.4, 4, 3), Ring(1.6, 5, 2), Ring(1.8, 3, 2)]);
        Assert.Equal([1, 2, 3, 2, 1], f.Fingers.ToArray().Select(x => (int)x));
        Assert.Single(f.Positions.ToArray());
        // The first notes are held under the ones after them.
        Assert.True(f.HeldUntil[0] >= 1.4 && f.HeldUntil[1] >= 1.4);
    }

    [Fact]
    public void A_finger_is_added_to_a_held_chord()
    {
        // The D held, the pinky hammers the high E's 3rd fret.
        var f = Plan([Ring(1, 3, 2), Ring(1.2, 4, 3), Ring(1.4, 5, 2), new(1.6, 5, 3) { Techniques = Technique.HammerOn | Technique.LetRing, Sustain = 0.2 }, Ring(1.8, 4, 3)]);
        Assert.Equal([1, 3, 2, 4, 3], f.Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void Sixths_down_the_neck_slide_one_shape()
    {
        // G string and high E, an open D between the pairs: the G string keeps its finger all the way down.
        var f = Plan([Ring(1, 3, 14), Ring(1.2, 5, 13), Ring(1.4, 3, 14), Ring(1.6, 2, 0), Ring(1.8, 3, 12), Ring(2.0, 5, 12), Ring(2.2, 3, 12), Ring(2.4, 2, 0),
            Ring(2.6, 3, 10), Ring(2.8, 5, 10), Ring(3.0, 3, 10), Ring(3.2, 2, 0), Ring(3.4, 3, 9), Ring(3.6, 5, 8), Ring(3.8, 3, 9)]);
        Assert.Equal([2, 1, 2, -1, 2, 3, 2, -1, 2, 3, 2, -1, 2, 1, 2], f.Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void A_note_struck_again_keeps_its_finger()
    {
        var f = Plan(Run((2, 7), (3, 9), (2, 7), (3, 9), (2, 7)));
        Assert.Equal(f.Fingers[0], f.Fingers[2]);
        Assert.Equal(f.Fingers[2], f.Fingers[4]);
        Assert.Equal(f.Fingers[1], f.Fingers[3]);
    }

    [Fact]
    public void Harmonics_over_one_fret_are_one_finger_lying_across()
    {
        var notes = new GuitarNote[] { new(1, 1, 12) { Techniques = Technique.Harmonic }, new(1.4, 2, 12) { Techniques = Technique.Harmonic } };
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal([1, 1], chart.Fingering.Fingers.ToArray().Select(x => (int)x));
        var pose = new HandPose();
        chart.Hands.At(1.41, ref pose);
        Assert.Equal((1f, 1f, 1f), (pose.Index.String, pose.Index.Barre, pose.Index.Press));
        chart.Hands.At(1.3, ref pose);
        Assert.Equal(1, pose.Index.Press); // it stays between them
    }

    [Fact]
    public void A_sus4_out_of_a_chord_adds_the_little_finger_and_picked_notes_follow_the_chords_fingers()
    {
        GuitarNote[] D(double t, int top) => [Ring(t, 3, 2), Ring(t, 4, 3), Ring(t, 5, top)];
        // The G and B strings of a D picked alone, then D, Dsus4, D strummed.
        var f = Plan([Ring(1, 3, 2), Ring(1.2, 4, 3), .. D(2, 2), .. D(2.2, 3), .. D(2.4, 2)]);
        Assert.Equal([1, 3, 1, 3, 2, 1, 3, 4, 1, 3, 2], f.Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void A_slide_that_outlasts_the_next_notes_does_not_leave_the_hand_where_it_ends()
    {
        var plan = Plan([new GuitarNote(1, 0, 5) { Sustain = 1, SlideTo = 9 }, new GuitarNote(1.5, 3, 7), new GuitarNote(2.5, 3, 7), new GuitarNote(3, 3, 7)]);
        var positions = plan.Positions.ToArray();
        for (var p = 1; p < positions.Length; p++) Assert.True(positions[p].Time > positions[p - 1].Time);
        Assert.InRange(plan.PositionAt(2.6), 4, 7);
    }

    [Fact]
    public void A_finger_the_chart_gives_one_note_of_two_is_kept()
    {
        // A double stop the planner would play with the index and the ring finger: the chart wants the middle on one.
        var free = Plan([new GuitarNote(1, 2, 5), new GuitarNote(1, 3, 7)]);
        var want = (sbyte)(free.Fingers[1] == 4 ? 3 : 4);
        var plan = Plan([new GuitarNote(1, 2, 5), new GuitarNote(1, 3, 7) { Finger = want }]);
        Assert.Equal(want, plan.Fingers[1]);
    }

    [Fact]
    public void No_finger_lies_across_an_open_string_that_sounds()
    {
        // Fret 3 on the A and the high E string with the open G between them: one finger across would stop the G.
        GuitarNote[] notes = [new GuitarNote(1, 1, 3), new GuitarNote(1, 3, 0), new GuitarNote(1, 5, 3)];
        var fingering = Plan(notes);
        Assert.NotEqual(fingering.Fingers[0], fingering.Fingers[2]);
    }

    [Fact]
    public void A_barre_strummed_in_parts_is_laid_once()
    {
        // An F barre: the high strings first, then all six, then the high strings again. The index stays across all.
        (int String, int Fret, int Finger)[] f = [(0, 1, 1), (1, 3, 3), (2, 3, 4), (3, 2, 2), (4, 1, 1), (5, 1, 1)];
        var notes = new List<GuitarNote>();
        foreach (var (time, from) in new[] { (1.0, 2), (1.4, 0), (1.6, 0), (1.8, 4) })
        {
            foreach (var n in f)
                if (n.String >= from) notes.Add(new GuitarNote(time, n.String, n.Fret) { Finger = n.Finger, Sustain = 0.3, Techniques = Technique.LetRing });
        }

        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = notes };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var pose = new HandPose();
        for (var t = 1.45; t < 2.0; t += 0.01)
        {
            chart.Hands.At(t, ref pose);
            Assert.Equal(0f, pose.Index.String, 2);
            Assert.Equal(5f, pose.Index.Barre, 2);
        }
    }

    private static GuitarChart Held(GuitarNote[] notes, ChordShape shape, double start, double end, HandPosition[]? hands = null)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes], Shapes = [shape], ShapeSpans = [new ShapeSpan(start, end, 0, true)], HandPositions = [.. hands ?? []] };
        return new GuitarChart(new Song { Parts = [track] }, track);
    }

    [Fact]
    public void An_arpeggio_under_a_held_shape_takes_the_shapes_fingers()
    {
        // Rocksmith writes an arpeggio as single notes without fingers and the shape over them: here two fingers
        // side by side on the 12th fret, where the anchor alone says "the 12th fret is the middle finger's".
        var chart = Held(Run((3, 12), (5, 12), (3, 12)), new ChordShape("", [-1, -1, -1, 12, -1, 12], [-1, -1, -1, 2, -1, 3]), 1, 1.7, [new HandPosition(1, 11, 4)]);
        Assert.Equal([2, 3, 2], chart.Fingering.Fingers.ToArray().Select(x => (int)x));
        Assert.All(chart.Fingering.FromChart.ToArray(), Assert.True);
        Assert.Equal([new HandShift(1, 11)], chart.Fingering.Positions.ToArray());
        // Both fingers are down from the shape's start to its end.
        var pose = new HandPose();
        foreach (var time in new[] { 1.01, 1.2, 1.4, 1.65 })
        {
            chart.Hands.At(time, ref pose);
            Assert.Equal((1f, 12f, 3f), (pose.Middle.Press, pose.Middle.Fret, pose.Middle.String));
            Assert.Equal((1f, 12f, 5f), (pose.Ring.Press, pose.Ring.Fret, pose.Ring.String));
        }
    }

    [Fact]
    public void Notes_on_one_fret_under_a_held_shapes_finger_are_a_barre_that_stays()
    {
        // Three strings at the 12th fret, picked one by one under the index finger: it lies across them and doesn't move.
        var chart = Held(Run((3, 12), (4, 12), (5, 12), (4, 12), (3, 12)), new ChordShape("Em", [-1, -1, -1, 12, 12, 12], [-1, -1, -1, 1, 1, 1]), 1, 2.2);
        Assert.Equal([1, 1, 1, 1, 1], chart.Fingering.Fingers.ToArray().Select(x => (int)x));
        var pose = new HandPose();
        for (var time = 1.01; time < 2.2; time += 0.01)
        {
            chart.Hands.At(time, ref pose);
            Assert.Equal((1f, 12f, 3f, 2f), (pose.Index.Press, pose.Index.Fret, pose.Index.String, pose.Index.Barre));
        }
    }

    [Fact]
    public void A_note_outside_a_held_shape_takes_a_free_finger()
    {
        // Index and middle hold the shape; the note on the 5th string's 3rd fret is neither's.
        var chart = Held([new(1, 3, 2), new(1.25, 4, 3), new(1.5, 1, 3), new(1.75, 3, 2)], new ChordShape("Dsus2", [-1, -1, 0, 2, 3, 0], [-1, -1, -1, 1, 2, -1]), 1, 2);
        Assert.Equal([1, 2, 3, 1], chart.Fingering.Fingers.ToArray().Select(x => (int)x));
    }

    [Fact]
    public void After_a_bend_another_finger_takes_the_next_string_at_the_same_fret()
    {
        var f = Plan([new(1, 4, 10) { Bend = [new BendPoint(0, 0), new BendPoint(0.2, 2)], MaxBend = 2, Sustain = 0.4 }, new(1.5, 5, 10), new(1.75, 4, 10) { Bend = [new BendPoint(0, 0), new BendPoint(0.2, 2)], MaxBend = 2, Sustain = 0.4 }]);
        Assert.Equal(f.Fingers[0], f.Fingers[2]);
        Assert.NotEqual(f.Fingers[0], f.Fingers[1]);
        Assert.Equal(f.Fingers[0] + 1, f.Fingers[1]);
    }

    [Fact]
    public void A_chords_note_picked_alone_keeps_the_chords_finger_and_the_hand_its_place()
    {
        // A D chord (index, ring, middle), then its high string alone: still the middle finger's, the hand not a fret lower for it.
        GuitarNote[] d = [new(1, 3, 2), new(1, 4, 3), new(1, 5, 2), new(2, 3, 2), new(2, 4, 3), new(2, 5, 2), new(2.6, 5, 2), new(3, 3, 2), new(3, 4, 3), new(3, 5, 2)];
        var f = Plan(d, [new HandPosition(1, 2, 4)]);
        Assert.Equal(2, f.Fingers[6]);
        Assert.Single(f.Positions.ToArray());
    }

    [Fact]
    public void An_arpeggio_is_held_as_its_chord_from_its_first_note()
    {
        // C picked string by string, up and back, as a Guitar Pro file writes it (no shape, no fingers).
        (int S, int F)[] c = [(1, 3), (2, 2), (3, 0), (4, 1), (5, 0), (4, 1), (3, 0), (2, 2)];
        var notes = c.Select((n, i) => new GuitarNote(1 + i * 0.3, n.S, n.F) { Sustain = 0.25 }).ToArray();
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var held = Assert.Single(chart.Theory.Arpeggios);
        Assert.False(held.FromChart);
        Assert.Equal("C", chart.Theory.ArpeggioNames[0]);
        // The chord book's fingers, every finger down from the start.
        Assert.Equal([3, 2, -1, 1, -1, 1, -1, 2], chart.Fingering.Fingers.ToArray().Select(x => (int)x));
        Assert.Equal(1, chart.Fingering.HeldFrom[3], 3);
        Assert.True(chart.Fingering.HeldUntil[1] >= notes[^1].Time);
    }

    [Fact]
    public void A_line_that_only_sounds_like_a_chord_is_not_held()
    {
        // Sixths over an open D: they make a D minor together, but no hand holds them as a chord.
        var notes = new GuitarNote[] { new(1, 3, 14), new(1.2, 5, 13), new(1.4, 3, 14), new(1.6, 2, 0), new(1.8, 3, 14), new(2.0, 5, 13) };
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        Assert.Empty(new GuitarChart(new Song { Parts = [track] }, track).Theory.Arpeggios);
    }

    [Fact]
    public void A_chord_long_before_doesnt_finger_a_solo()
    {
        // C(add9) (x32033) holds the A string's 3rd fret with the middle finger; 20 s later a solo plays frets 3 and 5
        // on that string with the hand at the 3rd fret: index and ring, as in Wanted Dead or Alive's solo.
        var chord = new[] { new GuitarNote(1, 1, 3), new GuitarNote(1, 2, 2), new GuitarNote(1, 3, 0), new GuitarNote(1, 4, 3), new GuitarNote(1, 5, 3) };
        var solo = new[] { (1, 5), (1, 3), (1, 3), (1, 5), (1, 3), (1, 3), (1, 5) }.Select((n, i) => new GuitarNote(21 + i * 0.2, n.Item1, n.Item2));
        var f = Plan([.. chord, .. solo], [new HandPosition(0, 2, 4), new HandPosition(20.5, 3, 4)]);
        Assert.Equal([3, 1, 1, 3, 1, 1, 3], f.Fingers.ToArray().Skip(chord.Length).Select(x => (int)x));
    }

    [Fact]
    public void How_far_the_fingers_reach_decides_a_wide_shape_at_the_nut_and_high_up()
    {
        // Struck together on the three lowest strings. (A shape no fingering fits is spread over the hand anyway, the
        // lowest note the index, the highest the little finger: the middle note then lands on the index too.)
        sbyte[] Fingers(Music.HandSize? hand, params int[] frets)
        {
            var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. frets.Select((f, s) => new GuitarNote(1, s, f) { Sustain = 0.5 })] };
            return new GuitarChart(new Song { Parts = [track] }, track, new PlayedBy(hand)).Fingering.Fingers.ToArray();
        }
        // At the nut: five frets index to little finger is a large hand's stretch, not a medium or a small one's.
        Assert.Equal([1, 1, 4], Fingers(null, 1, 2, 5));
        Assert.Equal([1, 2, 4], Fingers(Music.HandSize.Large, 1, 2, 5));
        Assert.Equal([1, 1, 4], Fingers(Music.HandSize.Small, 1, 2, 5));
        // High up, where the frets are narrow, six frets fit any hand.
        Assert.Equal([1, 2, 4], Fingers(null, 12, 13, 17));
        Assert.Equal([1, 2, 4], Fingers(Music.HandSize.Small, 12, 13, 17));
    }

    private static int[] Fingers(Fingering f) => [.. f.Fingers.ToArray().Select(x => (int)x)];

    private static Fingering PlanAs(Music.Guitar.FingeringStyle style, GuitarNote[] notes, Music.Instrument? on = null)
    {
        var instrument = on ?? Music.Instrument.Guitar;
        var track = new GuitarPart { Name = "Part", Instrument = instrument, Tuning = [.. Music.Guitar.TuningPresets.StandardPitches(instrument, instrument == Music.Instrument.Bass ? 4 : 6)], Notes = [.. notes] };
        return new GuitarChart(new Song { Parts = [track] }, track, new PlayedBy(Guitar: new(style))).Fingering;
    }

    [Fact]
    public void A_shape_moved_along_the_neck_keeps_its_fingers()
    {
        // Power chords G5, A5, G5, and a dyad walking down fret by fret: the hand moves, the fingers stay as they are
        // (it doesn't stay put and take the same shape with other fingers).
        var power = Fingers(Plan([new(1, 0, 3), new(1, 1, 5), new(1.3, 0, 5), new(1.3, 1, 7), new(1.6, 0, 5), new(1.6, 1, 7), new(1.9, 0, 3), new(1.9, 1, 5)]));
        Assert.Equal([1, 3, 1, 3, 1, 3, 1, 3], power);
        var walk = Plan([new(1, 1, 7), new(1, 2, 6), new(1.4, 1, 6), new(1.4, 2, 5), new(1.8, 1, 5), new(1.8, 2, 4), new(2.2, 1, 4), new(2.2, 2, 3)]);
        for (var i = 2; i < 8; i++) Assert.Equal(walk.Fingers[i - 2], walk.Fingers[i]);
        Assert.Equal(4, walk.Positions.Length);
    }

    [Fact]
    public void A_figure_that_comes_again_is_fingered_as_before()
    {
        // The same four notes after two different lead-ins.
        (int, int)[] figure = [(2, 7), (2, 9), (3, 7), (3, 8)];
        var f = Fingers(Plan(Run([(1, 5), (1, 7), .. figure, (0, 8), (0, 10), .. figure])));
        Assert.Equal(f[2..6], f[8..12]);
    }

    [Fact]
    public void A_line_is_not_played_by_one_finger_slipping_along_a_string()
    {
        var f = Fingers(Plan(Run((2, 5), (2, 6), (2, 7), (2, 8))));
        Assert.Equal([1, 2, 3, 4], f);
    }

    [Fact]
    public void Rock_spares_the_little_finger_where_the_ring_finger_reaches_and_the_classical_school_uses_it()
    {
        // Three frets above the index at the twelfth fret: 51 mm, a ring finger's reach without effort.
        var notes = Run((5, 12), (5, 15), (4, 12), (4, 15));
        Assert.Equal([1, 3, 1, 3], Fingers(PlanAs(Music.Guitar.FingeringStyle.Rock, notes)));
        Assert.Equal([1, 4, 1, 4], Fingers(PlanAs(Music.Guitar.FingeringStyle.Classical, notes)));
        // At the fifth fret the same three frets are 77 mm: the little finger's, in either school.
        notes = Run((5, 5), (5, 8), (4, 5), (4, 8));
        Assert.Equal([1, 4, 1, 4], Fingers(PlanAs(Music.Guitar.FingeringStyle.Rock, notes)));
    }

    [Fact]
    public void On_a_bass_two_frets_at_the_nut_are_the_index_and_the_little_finger()
    {
        // 1-2-4: a bass's frets are a third longer, the hand covers three where a guitar's covers four.
        Assert.Equal([1, 4, 1, 4], Fingers(PlanAs(Music.Guitar.FingeringStyle.Rock, Run((0, 1), (0, 3), (1, 1), (1, 3)), Music.Instrument.Bass)));
        Assert.Equal([1, 3, 1, 3], Fingers(PlanAs(Music.Guitar.FingeringStyle.Rock, Run((0, 1), (0, 3), (1, 1), (1, 3)))));
    }

    [Fact]
    public void A_shift_falls_on_an_open_string_when_there_is_one()
    {
        // Frets 2 to 5, an open string, frets 7 to 10: one position before it and one after, none in between.
        var f = Plan(Run((2, 2), (2, 4), (2, 5), (3, 0), (2, 7), (2, 9), (2, 10)));
        Assert.Equal(2, f.Positions.Length);
        Assert.Equal(2.0, f.Positions[1].Time, 3);
    }

    [Fact]
    public void A_hammer_on_has_a_lower_finger_behind_it_and_a_pull_off_goes_to_one()
    {
        var notes = new GuitarNote[]
        {
            new(1, 2, 7), new(1.2, 2, 9) { Techniques = Technique.HammerOn }, new(1.4, 2, 10) { Techniques = Technique.HammerOn },
            new(1.6, 2, 9) { Techniques = Technique.PullOff }, new(1.8, 2, 7) { Techniques = Technique.PullOff },
        };
        var f = Fingers(Plan(notes));
        Assert.True(f[0] < f[1] && f[1] < f[2]);
        Assert.Equal(f[1], f[3]);
        Assert.Equal(f[0], f[4]);
        var chart = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        Assert.Equal(0, FingeringReport.Of(notes, new GuitarChart(new Song { Parts = [chart] }, chart).Fingering, Music.Guitar.HandReach.GuitarScale).Violations);
    }
}
