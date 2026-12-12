using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Tests;

public class PluckingTests
{
    private static GuitarChart Chart(GuitarNote[] notes, Chord[]? chords = null, double beat = 0.5)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes], Chords = [.. chords ?? []], Shapes = [new ChordShape("E", [0, 2, 2, 1, 0, 0], [-1, 2, 3, 1, -1, -1])] };
        var song = new Song { Parts = [track], Beats = [.. Enumerable.Range(0, 40).Select(i => new Beat(i * beat, i / 4))] };
        return new GuitarChart(song, track);
    }

    /// <summary>A part of plain notes for a kind of guitar (a bass: four strings), plucked as chosen.</summary>
    private static Plucking Pluck(GuitarNote[] notes, GuitarKind kind = GuitarKind.Unknown, bool bass = false, PluckChoice choice = PluckChoice.Pick, double beat = 0.5)
    {
        var track = new GuitarPart
        {
            Name = "Part",
            Instrument = bass ? Music.Instrument.Bass : Music.Instrument.Guitar,
            Kind = kind,
            Tuning = bass ? [28, 33, 38, 43] : [40, 45, 50, 55, 59, 64],
            Notes = [.. notes],
        };
        var song = new Song { Parts = [track], Beats = [.. Enumerable.Range(0, 40).Select(i => new Beat(i * beat, i / 4))] };
        return new GuitarChart(song, track, new PlayedBy(Guitar: new(Plucking: choice))).Plucking;
    }

    private static GuitarNote[] Line(double step, params (int String, int Fret)[] notes) => [.. notes.Select((n, i) => new GuitarNote(1 + i * step, n.String, n.Fret))];
    private static string Ups(Plucking p) => string.Concat(p.Attacks.Select(a => a.Up ? 'u' : 'd'));
    private static string With(Plucking p) => string.Concat(p.Attacks.Select(a => a.With switch
    {
        PluckWith.Pick => 'P',
        PluckWith.Thumb => 'p',
        PluckWith.Index => 'i',
        PluckWith.Middle => 'm',
        PluckWith.Ring => 'a',
        PluckWith.Slap => 'S',
        PluckWith.Pop => 'O',
        _ => '?',
    }));

    [Fact]
    public void The_hand_swings_on_through_a_slurred_note_and_a_rest()
    {
        // Sixteenths, the second hammered on: down, (the up stroke through the air), down, up.
        var slurred = Pluck([new(1, 2, 5), new(1.125, 2, 7) { Techniques = Technique.HammerOn }, new(1.25, 2, 5), new(1.375, 2, 7)]);
        Assert.Equal("ddu", Ups(slurred));
        // A strumming pattern in eighths with rests: down, down up, up down up.
        var pattern = Pluck([.. new[] { 0, 2, 3, 5, 6, 7 }.Select(k => new GuitarNote(1 + k * 0.2, 2, 5))]);
        Assert.Equal("dduudu", Ups(pattern));
    }

    [Fact]
    public void A_run_alternates_strictly_and_a_gallop_is_down_down_up()
    {
        // Triplets: no stroke comes twice.
        Assert.Equal("dududu", Ups(Pluck(Line(0.11, (2, 5), (2, 7), (2, 8), (3, 5), (3, 7), (3, 8)))));
        // An eighth and two sixteenths, twice.
        Assert.Equal("dduddu", Ups(Pluck([.. new[] { 0, 2, 3, 4, 6, 7 }.Select(k => new GuitarNote(1 + k * 0.1, 0, 0))])));
    }

    [Fact]
    public void Palm_muted_eighths_are_all_down_where_open_ones_alternate()
    {
        GuitarNote[] Eighths(Technique how) => [.. Enumerable.Range(0, 8).Select(k => new GuitarNote(1 + k * 0.17, 0, 0) { Techniques = how })];
        Assert.Equal("dddddddd", Ups(Pluck(Eighths(Technique.PalmMute))));
        Assert.Equal("dudududu", Ups(Pluck(Eighths(Technique.None))));
    }

    [Fact]
    public void One_note_a_string_is_swept_the_way_the_strings_go()
    {
        Assert.Equal("ddd", Ups(Pluck(Line(0.1, (1, 7), (2, 6), (3, 5)))));
        Assert.Equal("uuu", Ups(Pluck(Line(0.1, (3, 5), (2, 6), (1, 7)))));
        // (Two notes on a string before going on: alternate.)
        Assert.Equal("dudu", Ups(Pluck(Line(0.1, (1, 5), (1, 7), (2, 5), (2, 7)))));
    }

    [Fact]
    public void A_pinch_harmonic_is_struck_down()
    {
        var p = Pluck([new(1, 3, 5), new(1.12, 3, 7), new(1.24, 3, 5) { Techniques = Technique.PinchHarmonic }]);
        Assert.Equal("dud", Ups(p));
    }

    [Fact]
    public void A_part_is_picked_whatever_the_instrument_unless_the_fingers_are_chosen_or_marked()
    {
        var line = Line(0.25, (2, 5), (2, 7), (3, 5), (3, 7));
        Assert.Equal(PluckMode.Pick, Pluck(line, GuitarKind.Electric).Modes[0].Mode);
        Assert.Equal(PluckMode.Pick, Pluck(line).Modes[0].Mode);
        Assert.Equal(PluckMode.Pick, Pluck(line, GuitarKind.Nylon).Modes[0].Mode);
        Assert.Equal(PluckMode.Pick, Pluck(Line(0.25, (1, 5), (1, 7), (2, 5)), bass: true).Modes[0].Mode);
        Assert.Equal(PluckMode.Fingers, Pluck(Line(0.25, (1, 5), (1, 7), (2, 5)), bass: true, choice: PluckChoice.Fingers).Modes[0].Mode);
        Assert.Equal(PluckMode.Fingers, Pluck(line, GuitarKind.Electric, choice: PluckChoice.Fingers).Modes[0].Mode);
        // The chart's plucking fingers say so too.
        Assert.Equal(PluckMode.Fingers, Pluck([new(1, 0, 3) { Pluck = Songs.Guitar.Pluck.Thumb }, new(1.25, 3, 0)]).Modes[0].Mode);
        // A part without notes has the chosen mode.
        Assert.Equal(PluckMode.Pick, Pluck([]).Modes[0].Mode);
        Assert.Equal(PluckMode.Fingers, Pluck([], choice: PluckChoice.Fingers).Modes[0].Mode);
    }

    [Fact]
    public void Strings_far_apart_together_take_fingers_beside_the_pick_and_nothing_is_guessed()
    {
        // A bass note and a melody note three strings up, over and over: the pick stays in the hand (nothing guesses
        // fingerstyle from the notes), the middle finger takes the high string.
        GuitarNote[] pinches = [.. Enumerable.Range(0, 6).SelectMany(k => new GuitarNote[] { new(1 + k * 0.4, 0, 3), new(1 + k * 0.4, 4, 3), new(1.2 + k * 0.4, 2, 0) })];
        var picked = Pluck(pinches, GuitarKind.Steel);
        Assert.Equal(PluckMode.Hybrid, Assert.Single(picked.Modes).Mode);
        Assert.Equal("Pm", With(picked)[..2]);
        // Chosen: with the fingers.
        var travis = Pluck(pinches, GuitarKind.Steel, choice: PluckChoice.Fingers);
        Assert.Equal(PluckMode.Fingers, Assert.Single(travis.Modes).Mode);
        Assert.Equal("pm", With(travis)[..2]);
        // Once among picked, palm-muted notes: the pick takes the low string, the middle finger the high one.
        GuitarNote[] riff = [.. Enumerable.Range(0, 8).Select(k => new GuitarNote(1 + k * 0.2, 0, 0) { Techniques = Technique.PalmMute }), new(2.6, 1, 5), new(2.6, 4, 5)];
        var hybrid = Pluck(riff, GuitarKind.Electric);
        Assert.Equal(PluckMode.Hybrid, hybrid.Modes[0].Mode);
        Assert.Equal("PPPPPPPPPm", With(hybrid));
        // An octave shape, one silent string between: strummed through.
        var octaves = Pluck([new(1, 1, 5), new(1, 3, 7), new(1.5, 1, 7), new(1.5, 3, 9)], GuitarKind.Electric);
        Assert.Equal(PluckMode.Pick, octaves.Modes[0].Mode);
        Assert.Equal((1, 3), (octaves.Attacks[0].LowString, octaves.Attacks[0].HighString));
    }

    [Fact]
    public void Classical_fingers_have_their_strings_and_alternate_on_one()
    {
        // An arpeggio over the bass string and the three highest: p i m a, each at home.
        Assert.Equal("pimapima", With(Pluck(Line(0.2, (0, 0), (3, 0), (4, 0), (5, 0), (1, 2), (3, 0), (4, 0), (5, 0)), GuitarKind.Nylon, choice: PluckChoice.Fingers)));
        // A quick line on one string: no finger twice in a row.
        var line = With(Pluck(Line(0.15, (4, 0), (4, 1), (4, 3), (4, 1), (4, 0), (4, 1)), GuitarKind.Nylon, choice: PluckChoice.Fingers));
        for (var k = 1; k < line.Length; k++) Assert.NotEqual(line[k - 1], line[k]);
        Assert.DoesNotContain('p', line);
        // Four strings at once: all four fingers, in the strings' order.
        Assert.Equal("pima", With(Pluck([new(1, 1, 3), new(1, 3, 0), new(1, 4, 1), new(1, 5, 0)], GuitarKind.Nylon, choice: PluckChoice.Fingers)));
        // Six at once are brushed with the thumb.
        var brush = Pluck([.. Enumerable.Range(0, 6).Select(s => new GuitarNote(1, s, 0))], GuitarKind.Nylon, choice: PluckChoice.Fingers);
        Assert.Equal((PluckWith.Thumb, 0, 5), (brush.Attacks[0].With, brush.Attacks[0].LowString, brush.Attacks[0].HighString));
        // The chart's own fingers are kept.
        Assert.Equal("ai", With(Pluck([new(1, 4, 0) { Pluck = Songs.Guitar.Pluck.Ring }, new(1.2, 4, 1) { Pluck = Songs.Guitar.Pluck.Index }], GuitarKind.Nylon, choice: PluckChoice.Fingers)));
    }

    [Fact]
    public void Thumb_and_two_fingers_play_a_steel_string_part_and_the_thumb_keeps_the_bass()
    {
        // Travis picking: the thumb alternates between two bass strings, the fingers fill in on top.
        var p = With(Pluck(Line(0.2, (0, 3), (3, 0), (2, 0), (4, 1), (0, 3), (3, 0), (2, 0), (4, 1)), GuitarKind.Steel, choice: PluckChoice.Fingers));
        Assert.Equal("pipmpipm", p);
        Assert.DoesNotContain('a', p);
    }

    [Fact]
    public void A_bass_alternates_index_and_middle_rakes_downward_and_slaps_and_pops_as_marked()
    {
        var line = With(Pluck(Line(0.15, (1, 5), (1, 5), (1, 7), (1, 5)), bass: true, choice: PluckChoice.Fingers));
        Assert.Contains(line, new[] { "imim", "mimi" });
        // Going down to the next string the same finger rakes on.
        var rake = With(Pluck(Line(0.15, (2, 5), (1, 5), (0, 5)), bass: true, choice: PluckChoice.Fingers));
        Assert.Equal(rake[0], rake[1]);
        Assert.Equal(rake[1], rake[2]);
        var slap = Pluck([new(1, 0, 0) { Techniques = Technique.Slap }, new(1.25, 2, 2) { Techniques = Technique.Pop }], bass: true, choice: PluckChoice.Fingers);
        Assert.Equal("SO", With(slap));
    }

    [Fact]
    public void A_plucking_finger_is_planted_goes_through_its_string_and_comes_back()
    {
        var p = Pluck(Line(1, (5, 0), (5, 1)), GuitarKind.Nylon, choice: PluckChoice.Fingers);
        var finger = Plucking.FingerOf(p.Attacks[1].With);
        var pose = new PluckPose();
        p.At(1.95, ref pose);
        Assert.Equal(0, pose.Pick);
        Assert.Equal(1, pose[finger].Touch, 2);
        Assert.Equal(5, pose[finger].String, 2);
        Assert.Equal(0, pose[finger].Pull);
        p.At(2.051, ref pose);
        Assert.Equal(1, pose[finger].Pull, 2);
        Assert.Equal(0, pose[finger].Touch, 2);
        p.At(2.6, ref pose);
        Assert.Equal(0, pose[finger].Pull, 2);
        // And the hand takes up its pick for a stretch that is picked, ahead of it.
        var both = Pluck([new(1, 0, 3) { Pluck = Songs.Guitar.Pluck.Thumb }, new(1.2, 3, 0), new(5, 2, 5) { Stroke = Stroke.Down }, new(5.2, 2, 7)]);
        both.At(1.1, ref pose);
        Assert.Equal(0, pose.Pick);
        both.At(4.9, ref pose);
        Assert.Equal(1, pose.Pick, 2);
    }

    [Fact]
    public void Slow_notes_are_all_down_and_a_run_off_the_beat_starts_up()
    {
        var slow = Chart([new(1, 2, 5), new(1.5, 2, 7), new(2, 2, 5)]);
        Assert.All(slow.Plucking.Attacks, e => Assert.False(e.Up));
        // Sixteenths at 120: down up down up; a run that starts off the beat starts up.
        var fast = Chart([new(1, 2, 5), new(1.125, 2, 7), new(1.25, 2, 5), new(1.375, 2, 7), new(2.125, 2, 5), new(2.25, 2, 7)]);
        Assert.Equal([false, true, false, true, true, false], fast.Plucking.Attacks.Select(e => e.Up));
    }

    [Fact]
    public void Legato_tapped_and_tied_notes_are_not_picked()
    {
        var chart = Chart([new(1, 2, 5) { Techniques = Technique.LinkNext, Sustain = 0.5 }, new(1.5, 2, 5), new(2, 2, 7) { Techniques = Technique.HammerOn },
            new(2.5, 2, 5) { Techniques = Technique.PullOff }, new(3, 2, 12) { Techniques = Technique.Tap }, new(3.5, 3, 5)]);
        Assert.Equal([1.0, 3.5], chart.Plucking.Attacks.Select(e => e.Time));
    }

    [Fact]
    public void The_charts_strokes_win_and_a_chord_is_one_stroke_over_its_strings()
    {
        var chart = Chart([new(1, 2, 5) { Stroke = Stroke.Up }, new(2, 0, 0) { Chord = 0 }, new(2, 1, 2) { Chord = 0 }, new(2, 2, 2) { Chord = 0 }, new(2, 5, 0) { Chord = 0 }],
            [new Chord(2, 0, ChordStyle.StrumUp | ChordStyle.PalmMute, 0)]);
        var events = chart.Plucking.Attacks;
        Assert.True(events[0].Up && events[0].FromChart);
        Assert.Equal((0, 5, true, true), (events[1].LowString, events[1].HighString, events[1].Up, events[1].PalmMute));
    }

    [Fact]
    public void The_pick_crosses_its_string_at_the_note_in_the_strokes_direction()
    {
        var chart = Chart([new(1, 2, 5), new(1.125, 2, 7)]);
        PluckPose before = default, at = default, after = default, up = default;
        chart.Plucking.At(0.985, ref before);
        chart.Plucking.At(1.0, ref at);
        chart.Plucking.At(1.02, ref after);
        Assert.Equal(1, at.Through);
        Assert.Equal(2, at.Row, 2);
        Assert.True(before.Row < 2 && after.Row > 2);
        // The up stroke comes back.
        chart.Plucking.At(1.125, ref up);
        Assert.Equal(2, up.Row, 2);
        chart.Plucking.At(1.145, ref up);
        Assert.True(up.Row < 2);
    }

    [Fact]
    public void A_palm_mute_brings_the_heel_down_and_a_tremolo_keeps_the_pick_swinging()
    {
        var chart = Chart([new(1, 0, 0) { Techniques = Technique.PalmMute }, new(1.5, 0, 0) { Techniques = Technique.PalmMute }, new(4, 2, 5) { Techniques = Technique.Tremolo, Sustain = 1 }]);
        PluckPose pose = default;
        chart.Plucking.At(1.25, ref pose);
        Assert.Equal(1, pose.Mute, 3);
        chart.Plucking.At(4.5, ref pose);
        Assert.Equal(0, pose.Mute, 3);
        Assert.Equal(1, pose.Through);
        float low = 9, high = -9;
        for (var t = 4.1; t < 4.9; t += 0.005)
        {
            chart.Plucking.At(t, ref pose);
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
        Assert.True(chart.Plucking.Attacks[1].Up);
        Assert.False(chart.Plucking.Attacks[2].Up);
    }

    [Fact]
    public void A_wide_strum_right_after_a_note_does_not_confuse_the_pick()
    {
        GuitarNote[] notes = [new(1, 0, 3), .. Enumerable.Range(0, 6).Select(s => new GuitarNote(1.01, s, 3))];
        var chart = Chart(notes);
        var pose = new PluckPose();
        // (The two strokes overlap: the pick goes over to the strum once, it doesn't flicker between them.)
        var before = float.NaN;
        var jumps = 0;
        for (var t = 0.9; t < 1.2; t += 0.001)
        {
            chart.Plucking.At(t, ref pose);
            Assert.True(float.IsFinite(pose.Row));
            if (!float.IsNaN(before) && MathF.Abs(pose.Row - before) > 1) jumps++;
            before = pose.Row;
        }
        Assert.InRange(jumps, 0, 1);
    }

    /// <summary>A strummed pattern in eighths with steps left out (down, down-up, up-down-up at a beat of 0.6 s): the
    /// hand keeps swinging on the beat, so what falls between the beats is an up strum (docs/fingering.md, 4b).</summary>
    [Fact]
    public void A_strum_pattern_is_down_on_the_beat_and_up_between()
    {
        GuitarNote[] Strum(double t) => [.. Enumerable.Range(1, 5).Select(s => new GuitarNote(t, s, s == 1 ? 3 : 0))];
        // Beats at 0.6: steps of 0.3. Played: 1, 2, 2&, 3&, 4, 4&.
        double[] times = [1.2, 1.8, 2.1, 2.7, 3.0, 3.3];
        var p = Pluck([.. times.SelectMany(Strum)], beat: 0.6);
        Assert.Equal("dduudu", Ups(p));
        // Up strums come back lighter.
        Assert.True(p.Attacks[2].Force < p.Attacks[1].Force);
    }

    /// <summary>Power chords in eighths are driven down, as rock rhythm parts are; an accent is a harder stroke.</summary>
    [Fact]
    public void Power_chords_are_driven_down_and_accents_are_harder()
    {
        GuitarNote[] Fifth(double t, bool accent) => [new GuitarNote(t, 0, 3) { Techniques = accent ? Technique.Accent : Technique.None }, new GuitarNote(t, 1, 5), new GuitarNote(t, 2, 5)];
        var p = Pluck([.. Enumerable.Range(0, 6).SelectMany(k => Fifth(1 + k * 0.25, k == 3))]);
        Assert.Equal("dddddd", Ups(p));
        Assert.True(p.Attacks[3].Force > p.Attacks[2].Force);
    }

    /// <summary>A bassist's thumb anchors the hand a string below the one played and goes with it.</summary>
    [Fact]
    public void A_bass_thumb_rests_a_string_below_the_one_played()
    {
        var p = Pluck(Line(0.5, (1, 3), (1, 5), (3, 2)), bass: true, choice: PluckChoice.Fingers);
        var pose = new PluckPose();
        p.At(1.25, ref pose);
        Assert.Equal(1, pose.Thumb.Anchor);
        Assert.Equal(0, pose.Thumb.String, 2);
        p.At(2.4, ref pose);
        Assert.Equal(2, pose.Thumb.String, 2);
    }

    /// <summary>The plucking fingers' set moves down the strings for notes on inner strings.</summary>
    [Fact]
    public void The_finger_set_moves_to_inner_strings()
    {
        var p = Pluck(Line(0.5, (3, 0), (4, 1), (5, 0), (1, 2), (2, 2), (3, 2)), choice: PluckChoice.Fingers);
        var pose = new PluckPose();
        p.At(1.6, ref pose);
        var high = pose.Home;
        p.At(3.6, ref pose);
        Assert.True(pose.Home <= high);
    }

    [Fact]
    public void A_stroke_s_force_is_the_strings_and_how_hard_it_is_played()
    {
        // An open low string, the same fretted high, a ghost note, a strum of three strings.
        var p = Pluck([new GuitarNote(1, 0, 0), new GuitarNote(2, 0, 12), new GuitarNote(3, 0, 0) { Techniques = Technique.Ghost },
            new GuitarNote(4, 0, 3), new GuitarNote(4, 1, 5), new GuitarNote(4, 2, 5)]);
        Assert.InRange(p.Attacks[0].Push, 0.5f, 3f);                  // newtons: what was measured (docs/string-forces.md)
        Assert.True(p.Attacks[1].Push > p.Attacks[0].Push);           // a shorter string pushes back harder
        Assert.True(p.Attacks[2].Force < p.Attacks[0].Force && p.Attacks[2].Push < p.Attacks[0].Push);
        Assert.True(p.Attacks[3].Push > 2 * p.Attacks[0].Push);       // three strings
        // A bass's strings push back harder than a guitar's; a slap strikes harder than a pluck.
        var bass = Pluck([new GuitarNote(1, 0, 0), new GuitarNote(2, 0, 0) { Techniques = Technique.Slap }], bass: true);
        Assert.True(bass.Attacks[0].Push > p.Attacks[0].Push);
        Assert.True(bass.Attacks[1].Force > bass.Attacks[0].Force);
        // Strings of a strum are struck one after the other, around the attack's time.
        var strum = p.Attacks[3];
        Assert.True(Plucking.StruckAt(strum, strum.LowString) < strum.Time == !strum.Up);
        Assert.Equal(strum.Time, (Plucking.StruckAt(strum, strum.LowString) + Plucking.StruckAt(strum, strum.HighString)) / 2, 6);
    }
}
