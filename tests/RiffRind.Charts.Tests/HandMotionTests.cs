using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Tests;

public class HandMotionTests
{
    private static GuitarChart Chart(params GuitarNote[] notes) => Fixtures.Chart(notes);

    private static HandPose At(GuitarChart chart, double time)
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
        }
    }

    /// <summary>One hand: while a finger presses, no other finger is on the far side of it or further than a hand
    /// stretches, however far along the neck its next note is; and the hand doesn't leave before its last note there.</summary>
    [Fact]
    public void Fingers_go_to_a_far_position_with_the_hand_not_ahead_of_it()
    {
        // A finger holds the 15th fret; three quarters of a second later the index plays the 3rd.
        var chart = Chart(new(1, 3, 12), new(1.25, 3, 15) { Sustain = 0.25 }, new(2, 3, 3), new(2.25, 3, 5));
        var held = chart.Fingering.Fingers[1] - 1;
        for (var t = 1.26; t < 1.44; t += 1 / 120.0)
        {
            var pose = At(chart, t);
            Assert.True(pose[held].Press > 0.99f, $"let go at {t:0.000}");
            Assert.True(pose.Position > 11, $"the hand left at {t:0.000}");
            for (var f = 0; f < held; f++)
                if (pose[f].Placed > 0.5f) Assert.InRange(pose[f].Fret, 15 - (held - f) - 1.01f, 15.01f);
        }
        // And it gets there in one piece: no finger a hand's stretch ahead of the hand on the way.
        for (var t = 1.5; t < 2; t += 1 / 120.0)
        {
            var pose = At(chart, t);
            for (var f = 0; f < 4; f++)
                if (pose[f].Placed > 0.5f) Assert.True(pose[f].Fret - pose.Position is > -1.5f and < 5.5f, $"finger {f + 1} at {pose[f].Fret:0.00}, press {pose[f].Press:0.00}, hand at {pose.Position:0.00}, time {t:0.000}");
        }
    }

    /// <summary>With the little finger playing the next string at the bend's fret, the fingers behind the bend
    /// still keep to its fret as far as they fit there on its string (the user's wish, 2026-12-03; that no pressing
    /// fingertip is drawn outside its fret is the view's to keep: <c>Shots --check</c>'s off-fret count).</summary>
    [Fact]
    public void Bend_helpers_keep_to_the_bends_fret_beside_a_finger_on_the_next_string()
    {
        var chart = Chart(
            new GuitarNote(1, 4, 10) { Finger = 3, Bend = [new BendPoint(0, 0), new BendPoint(0.3, 2)], MaxBend = 2, Sustain = 2 },
            new GuitarNote(1.5, 5, 10) { Finger = 4, Sustain = 1 });
        var pose = At(chart, 2);
        Assert.Equal(10, pose[2].Fret, 2);
        Assert.Equal(10, pose[3].Fret, 2);
        // (As many as fit behind the bending finger on its own string stay in its fret: the little finger on the
        // next string takes none of that room. The 10th fret holds two fingertips in a row.)
        Assert.Equal(10, pose[1].Fret, 2);
        Assert.True(pose[0].Fret <= 9.01f, $"finger 1 at fret {pose[0].Fret:0.0}");
        for (var f = 0; f < 2; f++)
            Assert.True(pose[f].Press > 0.99f && pose[f].String == 4, $"finger {f + 1}: fret {pose[f].Fret:0.0} string {pose[f].String:0.0} press {pose[f].Press:0.00} placed {pose[f].Placed:0.00}");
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
    public void Fingers_never_jump()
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
        var chart = Chart(new GuitarNote(1, 2, 5) { SlideTo = 9, Sustain = 1 });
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
        Assert.Equal([1, 3, 1], chart.Fingering.Fingers.ToArray().Select(f => (int)f));
        // While the 7th fret sounds the index stays down behind it.
        Assert.Equal(1, At(chart, 1.3)[0].Press);
        Assert.Equal(1, At(chart, 1.3)[2].Press);
        Assert.True(At(chart, 1.45)[2].Press < 0.1f);
        Assert.Equal(1, At(chart, 1.45)[0].Press);
    }

    /// <summary>The index on the top string under a bend on the string beside it, then walking down across the
    /// strings at its fret: it isn't laid on the string that is being bent (Hurricane's solo, 41.4 s: found by the
    /// user), and a riff on one string isn't a finger across two because a note on the next string follows it
    /// (Hurricane's intro; the rule that did both, LieAcross, is gone).</summary>
    [Fact]
    public void The_index_does_not_lie_on_a_string_another_finger_bends()
    {
        GuitarNote Bent(double t) => new(t, 4, 15) { Finger = 3, Sustain = 0.1, MaxBend = 2, Bend = [new BendPoint(t + 0.05, 2)] };
        GuitarNote Top(double t) => new(t, 5, 12) { Finger = 1 };
        var chart = Chart(Top(1), Bent(1.2), Top(1.4), Bent(1.6), Top(1.8), Bent(2.0), Top(2.2), new(2.4, 4, 12) { Finger = 1 }, Top(2.6), new(2.8, 4, 12) { Finger = 1 });
        // (Until the last bend is nearly over: from there it rolls onto the string for the notes that follow.)
        for (var t = 1.0; t < 2.05; t += 0.01)
            Assert.True(At(chart, t)[0].Barre < 0.01f, $"lies across at {t:0.00}");
        var riff = Chart(new(1, 3, 9) { Finger = 1 }, new(1.2, 3, 9) { Finger = 1 }, new(1.4, 3, 9) { Finger = 1 }, new(1.6, 3, 9) { Finger = 1 }, new(1.8, 2, 9) { Finger = 1 });
        for (var t = 1.0; t < 1.6; t += 0.01)
            Assert.True(At(riff, t)[0].Barre < 0.01f, $"the riff's finger lies across at {t:0.00}");
    }

    /// <summary>To the string beside it at the same fret a finger rolls: it stays on the strings all the way, as one
    /// fingertip (no bar across both). To another fret, or two strings away, it lifts.</summary>
    [Fact]
    public void A_finger_rolls_to_the_string_beside_it_at_its_fret()
    {
        var roll = Chart(new(1, 4, 12) { Finger = 1 }, new(1.3, 3, 12) { Finger = 1 });
        var hop = Chart(new(1, 4, 12) { Finger = 1 }, new(1.3, 2, 12) { Finger = 1 });
        var lifted = 1f;
        for (var t = 1.0; t <= 1.3; t += 0.005)
        {
            var pose = At(roll, t)[0];
            Assert.True(pose.Press > 0.99f && pose.Lift < 0.01f && pose.Barre < 0.01f, $"off the strings or laid across at {t:0.000}");
            Assert.InRange(pose.String, 2.99f, 4.01f);
            lifted = MathF.Min(lifted, At(hop, t)[0].Press);
        }
        Assert.True(lifted < 0.1f, "two strings away is no roll");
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
        Assert.NotEqual(chart.Fingering.PositionAt(1), chart.Fingering.PositionAt(3));
        Assert.Equal(chart.Fingering.PositionAt(1), At(chart, 1.5).Position, 3);
        Assert.Equal(chart.Fingering.PositionAt(3), At(chart, 3).Position, 3);
        // On its way in between, not all at once.
        var before = At(chart, 1.5).Position;
        var between = false;
        for (var t = 1.5; t < 3; t += 0.005)
        {
            var now = At(chart, t).Position;
            Assert.InRange(MathF.Abs(now - before), 0, 0.6f);
            between |= now > chart.Fingering.PositionAt(1) + 1 && now < chart.Fingering.PositionAt(3) - 1;
            before = now;
        }
        Assert.True(between);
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
        var chart = Chart(new GuitarNote(1, 0, 22) { Techniques = Technique.Tap | Technique.Mute, Sustain = 0.8, UnpitchedSlideTo = 7 });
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
        // Two notes left ringing, an open string, the same shape two frets lower: both fingers let up together. The one
        // that played last and plays first again stays on its string and glides there (the guide finger).
        GuitarNote Ring(double t, int s, int f) => new(t, s, f) { Techniques = Technique.LetRing, Sustain = 0.2 };
        var chart = Chart(Ring(1, 3, 12), Ring(1.2, 5, 12), Ring(1.4, 3, 12), Ring(1.6, 2, 0), Ring(1.8, 3, 10), Ring(2.0, 5, 10), Ring(2.2, 3, 10));
        int a = chart.Fingering.Fingers[0] - 1, b = chart.Fingering.Fingers[1] - 1;
        Assert.NotEqual(a, b);
        double Leaves(int finger)
        {
            for (var t = 1.41; t < 1.8; t += 0.002)
            {
                var pose = At(chart, t)[finger];
                if (finger == a) Assert.True(pose is { Press: 1, Lift: 0 });
                if (pose.Press < 0.5f || pose.Light > 0.5f) return t;
            }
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
        var chart = Chart(new GuitarNote(2, 3, 7) { Finger = 3, Sustain = 0.5 }, new GuitarNote(2, 4, 7) { Finger = 3, Sustain = 0.5 });
        var before = 0f;
        for (var t = 1.0; t < 4; t += 0.005)
        {
            var barre = At(chart, t)[2].Barre;
            Assert.InRange(MathF.Abs(barre - before), 0, 0.2f);
            before = barre;
        }
        Assert.Equal(1, At(chart, 2.2)[2].Barre);
    }

    [Fact]
    public void A_finger_gets_up_from_a_barre_gradually_for_its_next_note()
    {
        var chart = Chart(new GuitarNote(2, 3, 7) { Finger = 3, Sustain = 0.3 }, new GuitarNote(2, 4, 7) { Finger = 3, Sustain = 0.3 }, new GuitarNote(2.8, 4, 8) { Finger = 3 });
        Assert.Equal(1, At(chart, 2.2)[2].Barre);
        var before = At(chart, 2.2)[2].Barre;
        for (var t = 2.2; t < 3; t += 0.005)
        {
            var barre = At(chart, t)[2].Barre;
            Assert.InRange(MathF.Abs(barre - before), 0, 0.25f);
            before = barre;
        }
        Assert.Equal(0, At(chart, 2.8)[2].Barre, 3);
    }

    [Theory]
    [InlineData(6, "none")]
    [InlineData(6, "open")]
    [InlineData(6, "taps")]
    [InlineData(4, "notes")]
    [InlineData(8, "notes")]
    [InlineData(1, "notes")]
    public void Any_chart_has_hands(int strings, string what)
    {
        GuitarNote[] notes = what switch
        {
            "none" => [],
            "open" => [new(1, 0, 0), new(1.5, 1, 0), new(2, 0, 0)],
            "taps" => [new(1, 0, 12) { Techniques = Technique.Tap }, new(1.5, 0, 15) { Techniques = Technique.Tap }],
            _ => [new(1, 0, 3), new(1.25, strings - 1, 5), new(1.5, strings / 2, 7), new(1.5, strings - 1, 7), new(2, 0, 1) { Sustain = 1, SlideTo = 12 }],
        };
        var tuning = new int[strings];
        for (var s = 0; s < strings; s++) tuning[s] = 28 + 5 * s;
        var track = new GuitarPart { Name = "Part", Tuning = tuning, Notes = [.. notes] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var pick = new PluckPose();
        for (var t = 0.0; t < 4; t += 0.01)
        {
            var pose = At(chart, t);
            chart.Plucking.At(t, ref pick);
            Assert.True(float.IsFinite(pose.Position) && float.IsFinite(pose.Presence) && float.IsFinite(pick.Row) && float.IsFinite(pick.Through));
            for (var f = 0; f < 4; f++)
            {
                Assert.True(float.IsFinite(pose[f].Fret) && float.IsFinite(pose[f].String) && float.IsFinite(pose[f].Barre));
                Assert.InRange(pose[f].String, 0, strings - 1);
                Assert.InRange(pose[f].Press, 0, 1);
            }
        }
    }

    [Fact]
    public void A_finger_lifts_off_to_change_strings_but_not_along_one()
    {
        float Highest(GuitarChart chart, int finger)
        {
            var most = 0f;
            for (var t = 1.0; t < 2.0; t += 0.005) most = MathF.Max(most, At(chart, t)[finger].Lift);
            return most;
        }
        // The same finger (the chart's index) from the A string to the D string: an arc. Up two frets on one string: none.
        var over = Chart(new GuitarNote(1, 1, 5) { Finger = 1 }, new GuitarNote(2, 2, 5) { Finger = 1 });
        var along = Chart(new GuitarNote(1, 1, 5) { Finger = 1 }, new GuitarNote(2, 1, 7) { Finger = 1 });
        Assert.True(Highest(over, 0) > 0.9f);
        Assert.Equal(0f, Highest(along, 0));
    }

    [Fact]
    public void A_dead_note_after_a_held_note_is_not_pressed_down()
    {
        // Held, then the same place again as a dead note: the finger lets up, it doesn't stay pressed.
        var chart = Chart(new GuitarNote(3, 2, 5) { Finger = 1, Sustain = 0.5 }, new GuitarNote(3.5, 2, 5) { Finger = 1, Techniques = Technique.Mute });
        Assert.Equal(0f, At(chart, 3.2).Index.Light);
        Assert.Equal(1f, At(chart, 3.52).Index.Light);
    }

    [Fact]
    public void A_hammer_on_cocks_over_its_fret_and_falls_onto_the_note()
    {
        var chart = Chart(new GuitarNote(1, 3, 5) { Finger = 1, Sustain = 0.9 }, new GuitarNote(2, 3, 7) { Finger = 3, Sustain = 0.5, Techniques = Technique.HammerOn });
        // Over its fret and string, cocked, shortly before the note; not pressing yet.
        var cocked = At(chart, 1.93)[2];
        Assert.Equal(7, cocked.Fret, 1);
        Assert.Equal(3, cocked.String, 1);
        Assert.True(cocked.Raised > 0.8f && cocked.Press < 0.05f);
        // It falls faster and faster, and is down on the note: never earlier.
        float before = 0, step = 0;
        for (var t = 1.94; t <= 2.0001; t += 0.005)
        {
            var pose = At(chart, t)[2];
            Assert.True(pose.Press >= before - 1e-4f);
            if (pose.Press is > 0.01f and < 0.99f && before > 0.01f) { Assert.True(pose.Press - before >= step - 1e-3f); step = pose.Press - before; }
            before = pose.Press;
        }
        Assert.True(At(chart, 1.985)[2].Press < 0.7f);
        Assert.Equal(1, At(chart, 2.0)[2].Press, 2);
        Assert.Equal(0, At(chart, 2.0)[2].Raised, 2);
        // A picked note isn't cocked for.
        var picked = Chart(new GuitarNote(1, 3, 5) { Finger = 1, Sustain = 0.9 }, new GuitarNote(2, 3, 7) { Finger = 3, Sustain = 0.5 });
        for (var t = 1.5; t < 2.1; t += 0.01) Assert.Equal(0, At(picked, t)[2].Raised);
    }

    [Fact]
    public void A_pull_off_drags_the_string_lets_go_on_the_note_and_follows_through()
    {
        var chart = Chart(new GuitarNote(1, 3, 5) { Finger = 1, Sustain = 1.4 }, new GuitarNote(1.5, 3, 7) { Finger = 3, Sustain = 0.45 },
            new GuitarNote(2, 3, 5) { Finger = 1, Sustain = 0.4, Techniques = Technique.PullOff });
        // Well before: still. Just before the note it pulls off to: pressing, dragging the string a little way.
        Assert.Equal(0, At(chart, 1.9)[2].Flick);
        var loaded = At(chart, 1.995)[2];
        Assert.Equal(1, loaded.Press, 2);
        Assert.Equal(1, loaded.Drag);
        Assert.InRange(loaded.Flick, 0.25f, 0.45f);
        // On the note it lets go: the string is free, the finger goes on across, further than it dragged.
        var after = At(chart, 2.03)[2];
        Assert.Equal(0, after.Drag);
        Assert.True(after.Flick > 0.8f && after.Press < 0.6f);
        // No jump in the fingertip's way through the release, and it comes back.
        var last = At(chart, 1.9)[2].Flick;
        for (var t = 1.9; t < 2.4; t += 0.002)
        {
            var flick = At(chart, t)[2].Flick;
            Assert.True(MathF.Abs(flick - last) < 0.12f, $"{t}: {last} -> {flick}");
            last = flick;
        }
        Assert.Equal(0, At(chart, 2.3)[2].Flick, 2);
    }

    [Fact]
    public void A_finger_with_time_to_spare_waits_where_it_was_and_goes_calmly()
    {
        // Let go early (a lower note takes the string), its next note three frets on in 0.8 s.
        var chart = Chart(new GuitarNote(1, 3, 7) { Finger = 3, Sustain = 0.1 }, new GuitarNote(1.2, 3, 5) { Finger = 1, Sustain = 0.9 }, new GuitarNote(2, 2, 8) { Finger = 3, Sustain = 0.3 });
        // Off the string, still over its fret half a second before: no dash and wait.
        var waiting = At(chart, 1.5)[2];
        Assert.Equal(7, waiting.Fret, 1);
        Assert.Equal(0, waiting.Press, 2);
        // Over its next string before it has to come down, and over its fret as the hand gets there: it has its
        // place in the hand (three frets from the index), and the hand takes it along.
        var ready = At(chart, 1.9);
        Assert.Equal(2, ready[2].String, 1);
        Assert.Equal(ready.Position + 2, ready[2].Fret, 1);
        Assert.Equal(8, At(chart, 1.96)[2].Fret, 1);
        // The way there takes its time: no step of it is a dash (within the hand: the hand's shift is the hand's).
        var (last, lastIn) = (At(chart, 1.3)[2], At(chart, 1.3)[2].Fret - At(chart, 1.3).Position);
        for (var t = 1.3; t < 2; t += 0.005)
        {
            var hand = At(chart, t);
            var (pose, inHand) = (hand[2], hand[2].Fret - hand.Position);
            Assert.True(MathF.Abs(inHand - lastIn) < 0.1f && MathF.Abs(pose.String - last.String) < 0.1f, $"{t}");
            (last, lastIn) = (pose, inHand);
        }
    }

    [Fact]
    public void A_pull_off_has_its_lower_finger_down_before_the_note_it_comes_from()
    {
        var chart = Chart(new(1, 2, 9), new(1.3, 2, 7) { Techniques = Technique.PullOff });
        var lower = chart.Fingering.Fingers[1] - 1;
        Assert.Equal(1, At(chart, 1.1)[lower].Press);
        Assert.Equal(7, At(chart, 1.1)[lower].Fret);
    }

    [Fact]
    public void The_fingers_of_a_chord_land_one_after_the_other_from_the_lowest_string()
    {
        // (An open C: three fingers on three strings.)
        var chart = Chart(new(1, 1, 3), new(1, 2, 2), new(1, 4, 1), new(3, 1, 3), new(3, 2, 2), new(3, 4, 1));
        var holds = chart.Fingering.Intent.Holds;
        double Early(int note) => holds[chart.Fingering.Fingers[note] - 1][0].Early;
        Assert.True(Early(0) > Early(1) && Early(1) > Early(2));
        Assert.Equal(0, Early(2));
        int low = chart.Fingering.Fingers[0] - 1, high = chart.Fingering.Fingers[2] - 1;
        Assert.True(At(chart, 0.97)[low].Press > At(chart, 0.97)[high].Press);
        Assert.Equal(1, At(chart, 1)[high].Press, 2);
    }

    [Fact]
    public void The_hand_takes_the_grip_a_passage_needs_ahead_of_it()
    {
        // A bend: the thumb comes over the top for it (rock), and is back behind the neck a while after.
        var bend = Chart(new(1, 2, 5), new(3, 4, 7) { Sustain = 0.5, MaxBend = 2, Bend = [new BendPoint(0, 0), new BendPoint(0.3, 2)] }, new(6, 2, 5));
        Assert.Equal(0, At(bend, 1).Over);
        Assert.Equal(1, At(bend, 2.95).Over, 2);
        Assert.Equal(1, At(bend, 3.4).Over, 2);
        Assert.Equal(0, At(bend, 5).Over);
        // A full barre chord.
        var barre = Chart(new(1, 0, 3), new(1, 1, 5), new(1, 2, 5), new(1, 3, 4), new(1, 4, 3), new(1, 5, 3));
        Assert.Equal(1, At(barre, 1.01).Barre, 2);
        Assert.Equal(0, At(barre, 1.01).Over);
        // Past the heel.
        var high = Chart(new(1, 5, 19), new(1.3, 5, 21));
        Assert.Equal(1, At(high, 1.1).High, 2);
    }

    /// <summary>A staccato note is stopped by its fretting finger: it lets the string up soon after the attack, by
    /// the synth's rule, and stays on the string.</summary>
    [Fact]
    public void A_staccato_note_is_let_up_by_its_finger()
    {
        var chart = Chart(new GuitarNote(1, 2, 5) { Sustain = 0.8, Techniques = Technique.Staccato });
        var finger = chart.Fingering.Fingers[0] - 1;
        Assert.Equal(1, At(chart, 1.05)[finger].Press, 3);
        var after = At(chart, 1 + GuitarNote.StaccatoHold + 0.15)[finger];
        Assert.True(after.Press < 0.2f, $"still pressing: {after.Press}");
        Assert.True(after.Placed > 0.3f); // still at its string, not flown off
    }

    /// <summary>A run of pull-offs down a string: the last finger it goes to is down from the first note.</summary>
    [Fact]
    public void Every_finger_of_a_pull_off_run_is_planted_from_its_start()
    {
        var chart = Chart(new GuitarNote(1, 4, 8), new GuitarNote(1.2, 4, 7) { Techniques = Technique.PullOff }, new GuitarNote(1.4, 4, 5) { Techniques = Technique.PullOff });
        var last = chart.Fingering.Fingers[2] - 1;
        var pose = At(chart, 1.05)[last];
        Assert.Equal(1, pose.Press, 2);
        Assert.Equal(5, pose.Fret, 2);
    }

    /// <summary>Under a capo the notes at its fret are open strings: no finger.</summary>
    [Fact]
    public void Notes_at_the_capo_take_no_finger()
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Capo = 2, Notes = [new(1, 2, 2), new(1.5, 2, 4)] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.True(chart.Fingering.Fingers[0] < 1);
        Assert.InRange(chart.Fingering.Fingers[1], 1, 4);
    }

    /// <summary>The strings' forces decide who holds a bend (docs/string-forces.md): a quarter tone on the G is the
    /// ring finger's alone with the thumb behind the neck; a whole step on the top string has two fingers behind it
    /// and the thumb hooked over; the pose says what the hand holds.</summary>
    [Fact]
    public void A_bend_s_force_decides_its_helpers_and_the_thumb_s_hook()
    {
        GuitarChart Bent(int @string, double semitones)
        {
            var track = new GuitarPart
            {
                Name = "Lead",
                Tuning = [40, 45, 50, 55, 59, 64],
                Notes = [new GuitarNote(1, @string, 12) { Finger = 3, Sustain = 1, MaxBend = semitones, Bend = [new BendPoint(1.3, semitones)] }],
            };
            return new GuitarChart(new Song { Parts = [track] }, track);
        }
        var light = Bent(3, 0.5);
        Assert.Equal(0, light.Fingering.Load.Helpers(0));
        Assert.DoesNotContain(light.Fingering.Intent.Holds.SelectMany(h => h), h => h.Supports);
        Assert.Empty(light.Fingering.Intent.Grips);
        var pose = new HandPose();
        light.Hands.At(1.5, ref pose);
        Assert.Equal(0, pose.Over);
        Assert.InRange(pose.Push, 2, 4);

        var heavy = Bent(5, 2);
        Assert.Equal(2, heavy.Fingering.Load.Helpers(0));
        heavy.Hands.At(1.5, ref pose);
        Assert.Equal(1, pose.Over, 2);
        Assert.InRange(pose.Push, 9, 14);
        Assert.Equal(pose[2].Load, pose[1].Load, 3);        // the fingers on the string share the effort
        Assert.Equal(1, pose[1].Supports);
        Assert.Equal(0, pose[1].Push);
        Assert.True(pose[2].Load < HandStrength.Easy, $"with help and the hook it is easy: {pose[2].Load}");
        heavy.Hands.At(1.02, ref pose);
        Assert.True(pose.Push < 1, $"not bent yet: {pose.Push}");

        // A heavier set asks more of the same hand.
        var track = heavy.Part;
        var elevens = new GuitarChart(new Song { Parts = [track] }, track, new PlayedBy(Guitar: new(Strings: "11-49")));
        Assert.True(elevens.Fingering.Load.Peak(0) > heavy.Fingering.Load.Peak(0));
    }

    /// <summary>A full barre near the nut is most of what an index finger has; a single note is nothing.</summary>
    [Fact]
    public void A_barre_squeezes()
    {
        var barre = Chart(new(1, 0, 1), new(1, 1, 3), new(1, 2, 3), new(1, 3, 2), new(1, 4, 1), new(1, 5, 1));
        Assert.InRange(At(barre, 1.2).Squeeze, 0.3f, 1f);
        var note = Chart(new GuitarNote(1, 2, 5));
        Assert.InRange(At(note, 1.05).Squeeze, 0.01f, 0.2f);
    }
}

public class DemoChartTests
{
    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void The_demo_builds_for_every_instrument_with_all_its_passages(int strings)
    {
        var song = DemoChart.Build(strings);
        var chart = new GuitarChart(song, song.GuitarParts()[0]);
        Assert.Equal(strings, chart.Strings);
        Assert.All(chart.Notes, n => Assert.InRange(n.String, 0, strings - 1));
        Assert.Equal(chart.Notes.Length, chart.Fingering.Fingers.Length);
        foreach (var scene in DemoChart.Scenes)
        {
            Assert.InRange(scene.Still, scene.Start, DemoChart.Length);
            Assert.Contains(chart.Notes, n => n.Time >= scene.Start - 0.01 && n.Time < scene.Start + 4);
        }
        Assert.True(song.Length <= DemoChart.Length + 0.01);
    }

    [Fact]
    public void A_dead_note_is_only_lain_on_and_a_fretted_one_pressed_down()
    {
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [new GuitarNote(1, 2, 7) { Techniques = Technique.Mute }, new GuitarNote(3, 2, 7) { Sustain = 0.5 }],
        };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var pose = new HandPose();
        chart.Hands.At(1.001, ref pose);
        var dead = pose[chart.Fingering.Fingers[0] - 1];
        Assert.Equal(1, dead.Press);
        Assert.Equal(1, dead.Light);
        chart.Hands.At(3.1, ref pose);
        Assert.Equal(0, pose[chart.Fingering.Fingers[1] - 1].Light);
    }

    [Theory]
    [InlineData(5, new[] { 5, 5 })]   // a wide fret: both right behind the ring finger, pressed together
    [InlineData(2, new[] { 2, 2 })]   // room for three
    [InlineData(10, new[] { 10, 9 })] // room for two: the index a fret lower
    [InlineData(14, new[] { 13, 13 })] // high up the bending finger has its fret alone: the helpers share the one behind
    public void Helper_fingers_push_a_bend_from_its_own_fret_where_there_is_room(int fret, int[] helpers)
    {
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [new GuitarNote(1, 3, fret) { Finger = 3, Sustain = 1, MaxBend = 2, Bend = [new BendPoint(1.3, 2)] }],
        };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var pose = new HandPose();
        chart.Hands.At(1.5, ref pose);
        Assert.Equal(1, pose[2].Press);
        Assert.Equal(fret, pose[2].Fret, 3);
        Assert.Equal(helpers[0], pose[1].Fret, 3);
        Assert.Equal(helpers[1], pose[0].Fret, 3);
        Assert.Equal(3, pose[1].String, 3);
        Assert.Equal(1, pose[1].Press);
    }

    /// <summary>Two strings bent together at one fret: a finger under each, side by side, whatever one finger the
    /// chart's shape writes for both; with time to get there, the index and the middle finger (docs/fingering.md,
    /// section 12: seen played so).</summary>
    [Fact]
    public void Two_strings_bent_together_have_a_finger_each()
    {
        GuitarNote Bent(int s) => new(1, s, 7) { Finger = 3, Chord = 0, Sustain = 1.5, MaxBend = 0.5f, Bend = [new BendPoint(1.3, 0.5f)] };
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [Bent(3), Bent(4)] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal([1, 2], chart.Fingering.Fingers.ToArray().Select(f => (int)f));
        var pose = new HandPose();
        chart.Hands.At(1.6, ref pose);
        for (var f = 0; f < 2; f++)
        {
            Assert.Equal(1, pose[f].Press);
            Assert.Equal(3 + f, pose[f].String, 3);
            Assert.Equal(7, pose[f].Fret, 3);
            Assert.Equal(0, pose[f].Barre, 3);
        }
    }

    /// <summary>A finger still on the note before a long bend comes behind the bending finger once it is done there.</summary>
    [Fact]
    public void A_busy_finger_joins_a_long_bend_when_it_is_free()
    {
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes =
            [
                new GuitarNote(0.8, 3, 5) { Finger = 1, Sustain = 0.2 },
                new GuitarNote(1, 3, 7) { Finger = 3, Sustain = 1.5, MaxBend = 2, Bend = [new BendPoint(1.3, 2)] },
            ],
        };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        var helpers = chart.Fingering.Intent.Holds[0].Where(h => h.Supports).ToArray();
        var helper = Assert.Single(helpers);
        Assert.InRange(helper.Start, 1.0, 1.4);
        var pose = new HandPose();
        chart.Hands.At(2.0, ref pose);
        Assert.Equal(1, pose[0].Press);
        Assert.Equal(3, pose[0].String, 3);
    }

    /// <summary>A string is bent where the board has room: the lowest strings pulled toward the higher ones, the
    /// others pushed toward the lower ones; strings under one finger go together (docs/fingering.md, section 4b).</summary>
    [Fact]
    public void Bends_go_where_the_board_has_room()
    {
        GuitarNote Bent(double t, int s, int fret, int finger = 3) => new(t, s, fret) { Finger = finger, Sustain = 0.5, MaxBend = 1, Bend = [new BendPoint(t + 0.2, 1)] };
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [Bent(1, 0, 5), Bent(2, 1, 5), Bent(3, 2, 7), Bent(4, 5, 12), Bent(5, 3, 7) with { Chord = 0 }, Bent(5, 4, 7) with { Chord = 0 }, new GuitarNote(6, 2, 5)],
        };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal(new sbyte[] { 1, 1, -1, -1, -1, -1, 0 }, chart.Fingering.BendToward.ToArray());
    }

    /// <summary>Two strings shaken together under two fingers go one way, also where the board's rule alone would
    /// send them apart (the A string pulled, the D string pushed: Money for Nothing's opening double stop).</summary>
    [Fact]
    public void Strings_shaken_together_go_one_way()
    {
        GuitarNote Shaken(int s, int finger) => new(1, s, 5) { Finger = finger, Chord = 0, Sustain = 0.9, Techniques = Technique.Vibrato };
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [Shaken(1, 2), Shaken(2, 3)] };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal(new sbyte[] { -1, -1 }, chart.Fingering.BendToward.ToArray());
    }

    /// <summary>A unison bend: the string the index holds still isn't bent into.</summary>
    [Fact]
    public void A_bend_stays_clear_of_a_string_held_still_beside_it()
    {
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes =
            [
                // The lowest strings are pulled toward the higher ones: not with a held note there.
                new GuitarNote(1, 1, 7) { Finger = 3, Chord = 0, Sustain = 1, MaxBend = 1, Bend = [new BendPoint(1.2, 1)] },
                new GuitarNote(1, 2, 5) { Finger = 1, Chord = 0, Sustain = 1 },
            ],
        };
        var chart = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal(-1, chart.Fingering.BendToward[0]);
        Assert.Equal(0, chart.Fingering.BendToward[1]);
    }
}
