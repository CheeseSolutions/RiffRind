using Fretbuzz.Game.Hands;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Tests;

public class HandMotionTests
{
    private static ChartData Chart(params Note[] notes)
    {
        var track = new Track { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        return new ChartData(new Song { Tracks = [track] }, track);
    }

    private static HandPose At(ChartData chart, double time)
    {
        var pose = new HandPose();
        chart.Hands.At(time, ref pose);
        return pose;
    }

    [Fact]
    public void Every_finger_presses_its_note_when_it_is_struck()
    {
        var chart = Chart(new(1, 0, 5), new(1.25, 0, 8), new(1.5, 1, 5), new(1.75, 1, 7), new(2, 2, 5), new(2.25, 2, 7));
        for (var i = 0; i < chart.Notes.Length; i++)
        {
            var note = chart.Notes[i];
            var finger = At(chart, note.Time + 0.001)[chart.Fingering.Fingers[i] - 1];
            Assert.Equal(1, finger.Press);
            Assert.Equal(note.Fret, finger.Fret, 3);
            Assert.Equal(note.String, finger.String, 3);
            Assert.Equal(i, finger.Note);
        }
    }

    [Fact]
    public void A_finger_waits_over_its_next_note()
    {
        // Index on the 5th fret, then the ring finger's 7th half a second later: the ring finger is there early, off the string.
        var chart = Chart(new(1, 2, 5), new(1.5, 3, 7));
        var ring = At(chart, 1.4)[2];
        Assert.Equal(1, ring.Placed, 3);
        Assert.Equal(7, ring.Fret, 3);
        Assert.Equal(3, ring.String, 3);
        Assert.Equal(0, ring.Press, 3);
    }

    [Fact]
    public void Fingers_move_no_faster_than_a_hand()
    {
        var chart = Chart(new(1, 0, 5), new(1.2, 0, 8), new(1.4, 1, 5), new(1.6, 1, 7), new(1.8, 3, 5), new(2.0, 5, 8), new(2.2, 0, 5));
        var before = At(chart, 0.99);
        for (var t = 1.0; t < 2.3; t += 0.001)
        {
            var now = At(chart, t);
            for (var f = 0; f < 4; f++)
            {
                if (now[f].Placed < 1 || before[f].Placed < 1) continue;
                Assert.True(Math.Abs(now[f].Fret - before[f].Fret) < 0.12, $"finger {f} jumps frets at {t:0.000}");
                Assert.True(Math.Abs(now[f].String - before[f].String) < 0.25, $"finger {f} jumps strings at {t:0.000}");
            }
            before = now;
        }
    }

    [Fact]
    public void A_finger_goes_along_with_its_slide()
    {
        var chart = Chart(new Note(1, 2, 5) { SlideTo = 9, Sustain = 1 });
        var finger = chart.Fingering.Fingers[0] - 1;
        Assert.Equal(5, At(chart, 1.01)[finger].Fret, 2);
        Assert.Equal(7, At(chart, 1.5)[finger].Fret, 1);
        Assert.Equal(9, At(chart, 1.99)[finger].Fret, 2);
        Assert.Equal(1, At(chart, 1.5)[finger].Press);
    }

    [Fact]
    public void A_pull_off_takes_the_finger_off_and_the_lower_one_stays()
    {
        var chart = Chart(new(1, 2, 5) { Sustain = 0.2 }, new(1.2, 2, 7) { Techniques = Technique.HammerOn, Sustain = 0.2 }, new(1.4, 2, 5) { Techniques = Technique.PullOff, Sustain = 0.4 });
        Assert.Equal([1, 3, 1], chart.Fingering.Fingers.Select(f => (int)f));
        // While the 7th fret sounds the index stays down behind it.
        Assert.Equal(1, At(chart, 1.3)[0].Press);
        Assert.Equal(1, At(chart, 1.3)[2].Press);
        Assert.True(At(chart, 1.45)[2].Press < 0.1f);
        Assert.Equal(1, At(chart, 1.45)[0].Press);
    }

    [Fact]
    public void A_finger_stays_planted_then_relaxes()
    {
        var chart = Chart(new(1, 2, 5), new(5, 2, 5));
        Assert.Equal(1, At(chart, 1.3)[0].Press);
        Assert.Equal(0, At(chart, 2.5)[0].Placed, 3);
        Assert.Equal(1, At(chart, 4.9)[0].Placed, 3);
    }

    [Fact]
    public void A_finger_holds_a_note_played_again_and_while_another_plays()
    {
        // Fret 9 plucked again and again with fret 12 on the next string in between: the finger on 9 never lifts.
        var chart = Chart(new(1, 2, 9), new(1.3, 3, 12), new(1.6, 2, 9), new(1.9, 3, 12), new(2.2, 2, 9));
        var finger = chart.Fingering.Fingers[0] - 1;
        Assert.Equal(chart.Fingering.Fingers[0], chart.Fingering.Fingers[2]);
        for (var t = 1.0; t < 2.3; t += 0.005) Assert.Equal(1, At(chart, t)[finger].Press);
        // And the finger on 12 stays down between its notes too.
        var other = chart.Fingering.Fingers[1] - 1;
        for (var t = 1.3; t < 2.19; t += 0.005) Assert.Equal(1, At(chart, t)[other].Press);
    }

    [Fact]
    public void The_hand_fades_out_in_a_long_rest()
    {
        var chart = Chart(new(1, 2, 5), new(11, 2, 5));
        Assert.Equal(1, At(chart, 1).Presence);
        Assert.Equal(0, At(chart, 6).Presence);
        Assert.Equal(1, At(chart, 10).Presence);
    }

    [Fact]
    public void The_hand_shifts_between_its_positions()
    {
        var chart = Chart(new(1, 2, 2), new(3, 2, 12));
        Assert.Equal(chart.Fingering.PositionAt(1), At(chart, 1.5).Position, 3);
        Assert.Equal(chart.Fingering.PositionAt(3), At(chart, 3).Position, 3);
    }

    [Fact]
    public void The_tapping_hand_is_back_at_the_strings_for_its_next_stroke()
    {
        var chart = Chart(new(1, 4, 12), new(1.2, 4, 17) { Techniques = Technique.Tap, Sustain = 0.1 }, new(1.4, 4, 12) { Techniques = Technique.PullOff }, new(1.9, 3, 12));
        Assert.Equal(1, At(chart, 1.25).Tap.Placed, 3);
        Assert.Equal(17, At(chart, 1.25).Tap.Fret, 3);
        Assert.Equal(0, At(chart, 1.87).Tap.Placed, 3);
    }

    [Fact]
    public void A_double_stop_under_one_finger_is_a_barre()
    {
        var chart = Chart(new(1, 3, 7) { Finger = 3, Sustain = 1 }, new(1, 4, 7) { Finger = 3, Sustain = 1 });
        var ring = At(chart, 1.5)[2];
        Assert.Equal((3f, 1f, 1f), (ring.String, ring.Barre, ring.Press));
    }

    [Fact]
    public void The_picking_hand_makes_one_trip_to_the_neck_for_taps_with_no_stroke_between()
    {
        // Tap, pull-off, hammer-on, tap again; then picked notes in quick succession.
        var chart = Chart(new(1, 4, 12), new(1.3, 4, 17) { Techniques = Technique.Tap, Sustain = 0.1 }, new(1.5, 4, 12) { Techniques = Technique.PullOff },
            new(1.7, 4, 15) { Techniques = Technique.HammerOn }, new(1.9, 4, 17) { Techniques = Technique.Tap, Sustain = 0.1 }, new(2.1, 4, 12) { Techniques = Technique.PullOff },
            new(2.6, 3, 12), new(2.72, 3, 14), new(2.84, 3, 12), new(2.96, 3, 14));
        // It rises once, stays, falls once: never back and forth.
        var turns = 0;
        float before = 0, direction = 0;
        for (var t = 0.5; t < 3.2; t += 0.005)
        {
            var placed = At(chart, t).Tap.Placed;
            var d = MathF.Abs(placed - before) < 1e-5f ? 0 : MathF.Sign(placed - before);
            if (d != 0 && d != direction) { turns++; direction = d; }
            before = placed;
        }
        Assert.Equal(2, turns);
        Assert.Equal(1, At(chart, 1.6).Tap.Placed, 3);
        Assert.Equal(0, At(chart, 2.56).Tap.Placed, 3);
    }

    [Fact]
    public void A_dead_note_tapped_is_a_pick_scrape()
    {
        var chart = Chart(new Note(1, 0, 22) { Techniques = Technique.Tap | Technique.Mute, Sustain = 0.8, UnpitchedSlideTo = 7 });
        var pose = At(chart, 1.4);
        Assert.Equal((1f, 1f), (pose.Tap.Pick, pose.Tap.Placed));
        Assert.InRange(pose.Tap.Fret, 8, 21);
    }

    [Fact]
    public void A_natural_harmonic_is_touched_over_the_fret_wire()
    {
        var chart = Chart(new(1, 2, 12) { Techniques = Technique.Harmonic }, new(3, 2, 5));
        Assert.Equal(1, At(chart, 1.02)[0].Wire + At(chart, 1.02)[1].Wire + At(chart, 1.02)[2].Wire + At(chart, 1.02)[3].Wire);
        Assert.Equal(0, At(chart, 3.02)[0].Wire + At(chart, 3.02)[1].Wire + At(chart, 3.02)[2].Wire + At(chart, 3.02)[3].Wire);
    }

    [Fact]
    public void A_shifting_hand_lets_go_with_all_its_fingers_at_once()
    {
        // Two notes left ringing, an open string, the same shape two frets lower: both fingers leave together.
        Note Ring(double t, int s, int f) => new(t, s, f) { Techniques = Technique.LetRing, Sustain = 0.2 };
        var chart = Chart(Ring(1, 3, 12), Ring(1.2, 5, 12), Ring(1.4, 3, 12), Ring(1.6, 2, 0), Ring(1.8, 3, 10), Ring(2.0, 5, 10), Ring(2.2, 3, 10));
        int a = chart.Fingering.Fingers[0] - 1, b = chart.Fingering.Fingers[1] - 1;
        double Leaves(int finger)
        {
            for (var t = 1.41; t < 1.8; t += 0.002) if (At(chart, t)[finger].Press < 0.5f) return t;
            return double.NaN;
        }
        Assert.Equal(Leaves(a), Leaves(b), 2);
        Assert.InRange(Leaves(a), 1.44, 1.75); // after the last fretted note (the open string is time to move in)
        // And the one that plays later is already over its place when the first note there is struck.
        Assert.Equal(10, At(chart, 1.8)[b].Fret, 1);
    }

    [Fact]
    public void A_finger_done_with_its_note_lets_go_when_the_playing_goes_on_without_it()
    {
        var chart = Chart(new(1, 5, 1) { Sustain = 0.5 }, new(1.5, 1, 0), new(1.7, 1, 0), new(4, 5, 1));
        var finger = chart.Fingering.Fingers[0] - 1;
        Assert.Equal(1, At(chart, 1.45)[finger].Press);
        Assert.Equal(0, At(chart, 1.6)[finger].Press);
    }

    [Fact]
    public void A_finger_lies_down_across_strings_gradually()
    {
        var chart = Chart(new Note(2, 3, 7) { Finger = 3, Sustain = 0.5 }, new Note(2, 4, 7) { Finger = 3, Sustain = 0.5 });
        var before = 0f;
        for (var t = 1.0; t < 4; t += 0.005)
        {
            var barre = At(chart, t)[2].Barre;
            Assert.InRange(MathF.Abs(barre - before), 0, 0.2f);
            before = barre;
        }
        Assert.Equal(1, At(chart, 2.2)[2].Barre);
    }
}
