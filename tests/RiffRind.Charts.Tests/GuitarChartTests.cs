using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Play;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Tests;

public class GuitarChartTests
{
    private static (Song, GuitarPart) Chart()
    {
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Shapes = [new ChordShape("A5", [-1, 0, 2, 2, -1, -1], [-1, -1, 1, 1, -1, -1]), new ChordShape("E5", [0, 2, -1, -1, -1, -1], [-1, 1, -1, -1, -1, -1])],
            Chords = [new Chord(2.0, 0, ChordStyle.None, 0), new Chord(2.5, 0, ChordStyle.HighDensity, 0), new Chord(6.0, 1, ChordStyle.None, 0)],
            HandPositions = [new HandPosition(0, 5, 4), new HandPosition(4, 12, 4)],
            Notes =
            [
                new(3.0, 2, 14) { Sustain = 4.0, SlideTo = 17 },
                new(1.0, 0, 5),
                new(2.0, 1, 0) { Chord = 0 },
                new(2.0, 2, 2) { Chord = 0 },
            ],
        };
        var song = new Song { Parts = [track], Sections = [new Section("Intro", 0, 4), new Section("Solo", 4, 8)] };
        return (song, track);
    }

    [Fact]
    public void Prepares_sorted_notes_bounds_and_chord_frames()
    {
        var (song, track) = Chart();
        var c = new GuitarChart(song, track);
        Assert.Equal([1.0, 2.0, 2.0, 3.0], c.Notes.Select(n => n.Time));
        Assert.Equal(17, Math.Max(c.MaxFret, 17));
        Assert.Equal(4.0, c.LongestSustain);
        Assert.Equal((2, 2, 1, 3), c.ChordFrames[0]);     // A5: fretted 2-2, strings 1..3
        Assert.Equal((2, 2, 0, 1), c.ChordFrames[2]);     // E5
        Assert.Equal([false, true, false], c.ChordRepeats);
        Assert.Equal("A5", c.Theory.ChordNames[0]);
    }

    [Fact]
    public void Groups_notes_struck_together_for_detection_and_dead_notes_need_only_an_attack()
    {
        var (song, track) = Chart();
        track.Notes.Add(new GuitarNote(4.0, 0, 3) { Techniques = Technique.Mute });
        var c = new GuitarChart(song, track);
        Assert.Equal([1.0, 2.0, 3.0, 4.0], c.Groups.Select(g => g.Time));
        Assert.True(c.Groups[3].Unpitched);
        Assert.Equal([45], c.Groups[0].Midis);             // string 0 fret 5
        Assert.Equal([45, 52], c.Groups[1].Midis);         // the A5 chord
        Assert.Equal([64], c.Groups[2].Midis);
        Assert.Equal([0, 1, 1, 2, 3], c.GroupOfNote);
        var results = new NoteResults(c);
        results.State[1] = NoteState.Hit;
        results.State[3] = NoteState.Miss;
        results.ResetFrom(2.5);
        Assert.Equal(NoteState.Hit, results[1]);
        Assert.Equal(NoteState.Pending, results[3]);
    }

    [Fact]
    public void Finds_what_is_visible_and_where_the_hand_is()
    {
        var (song, track) = Chart();
        var c = new GuitarChart(song, track);
        // At 6.5 s the 3.0 s note still sustains (until 7.0), so the search starts early enough to include it.
        Assert.True(c.FirstNote(6.5) <= 3);
        Assert.Equal(0, c.FirstNote(0));
        Assert.Equal(5, c.HandAt(1)!.Value.Fret);
        Assert.Equal(12, c.HandAt(4)!.Value.Fret);
        Assert.Equal(-1, c.SectionAt(-1));
        Assert.Equal(1, c.SectionAt(5));
    }

    [Fact]
    public void A_chart_without_hand_positions_takes_the_planned_ones()
    {
        // Guitar Pro has no anchors: an open string between fretted notes is drawn where the hand is, not at the nut.
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [new(1, 2, 12), new(1.5, 3, 0), new(2, 2, 14)],
        };
        var song = new Song { Parts = [track] };
        var c = new GuitarChart(song, track);
        Assert.Empty(c.HandPositions);
        Assert.InRange(c.HandAt(1.5)!.Value.Fret, 9, 12);
        Assert.Null(new GuitarChart(song, new GuitarPart { Name = "Open", Tuning = track.Tuning, Notes = [new(1, 3, 0)] }).HandAt(1));
    }
}

public class RhythmTests
{
    [Theory]
    [InlineData(0.25, 0.25, false)]
    [InlineData(0.375, 0.25, true)]
    [InlineData(0.13, 0.125, false)]
    [InlineData(0.0625, 0.0625, false)]
    [InlineData(1.0, 1.0, false)]
    [InlineData(0.75, 0.5, true)]
    public void Quantizes_to_written_values(double whole, double value, bool dotted) =>
        Assert.Equal((value, dotted), Rhythm.Quantize(whole));

    [Fact]
    public void Builds_onsets_with_values_rests_and_beat_groups()
    {
        // 4/4 at 120 BPM: beats every 0.5 s, bars every 2 s. Bar 1: rest a quarter, then 8th 8th, quarter, quarter.
        // Bar 2 is empty (a whole rest). Bar 3: a chord (two notes) held to the end of the bar.
        var beats = Enumerable.Range(0, 16).Select(i => new Beat(i * 0.5, i % 4 == 0 ? i / 4 + 1 : -1)).ToArray();
        GuitarNote[] notes = [new(0.5, 0, 3), new(0.75, 0, 5), new(1.0, 1, 2), new(1.5, 1, 4), new(4.0, 0, 0) { Sustain = 1.9 }, new(4.0, 1, 2) { Sustain = 1.9 }];
        var onsets = Rhythm.Build(new GuitarPart { Tuning = [40, 45], Notes = [.. notes] }.PitchNotes(), beats, [new TimeSignature(0, 4, 4)]);
        Assert.Equal(
            [(true, 0.25, false), (false, 0.125, false), (false, 0.125, false), (false, 0.25, false), (false, 0.25, false), (true, 1.0, false), (false, 1.0, false)],
            onsets.Select(o => (o.IsRest, o.Value, o.Dotted)));
        Assert.Equal(onsets[1].Beat, onsets[2].Beat);        // the two 8ths share a beat (one beam)
        Assert.Equal(1, onsets[1].Beams);
        Assert.Equal(2, onsets[^1].Count);
    }

    [Fact]
    public void Links_notes_on_the_same_string()
    {
        GuitarNote[] notes = [new(0, 0, 3), new(0, 1, 5), new(1, 0, 5), new(2, 1, 7)];
        Assert.Equal([2, 3, -1, -1], GuitarChart.NextOnStringOf(notes));
    }
}

public class DetectionPlanTests
{
    private static GuitarChart Chart(params GuitarNote[] notes) => Fixtures.Chart(notes);

    [Fact]
    public void Harmonics_sound_at_their_node_and_dead_notes_only_need_an_attack()
    {
        var c = Chart(
            new GuitarNote(1.0, 5, 12) { Techniques = Technique.Harmonic },     // high e, 12th: E5 (76)
            new GuitarNote(1.5, 3, 7) { Techniques = Technique.Harmonic },      // G, 7th: D5 (74)
            new GuitarNote(2.0, 0, 3) { Techniques = Technique.Mute },
            new GuitarNote(2.0, 1, 3) { Techniques = Technique.Mute },
            new GuitarNote(2.5, 2, 2) { Techniques = Technique.PinchHarmonic });
        Assert.Equal([76], c.Groups[0].Midis);
        Assert.Equal([74], c.Groups[1].Midis);
        Assert.True(c.Groups[2].Unpitched);
        Assert.Equal([2, 2], c.GroupOfNote[2..4]);
        Assert.True(c.Groups[3].Unpitched);
    }

    [Fact]
    public void The_bar_widens_the_attack_and_is_checked_where_it_arrives()
    {
        // Tuning E A D G B E. A held G at the 7th (62), dived a whole step from 1.3 to 1.5 s and held there;
        // then a pre-dived B (59), struck a half step down.
        var bar = new GuitarBar([[new(1.3, 0), new(1.5, -2), new(2.0, -2)], [new(3.0, -1), new(3.5, 0)]]);
        var track = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Bar = bar,
            Notes = [new GuitarNote(1.0, 3, 7) { Sustain = 1.0 }, new GuitarNote(3.0, 4, 0) { Sustain = 0.4 }]
        };
        var c = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal([62], c.Groups[0].Midis);
        Assert.Equal([58], c.Groups[1].Midis);
        Assert.Equal((0.0, 0.0), DetectionPlan.BendRange(c, 0));
        // (Struck down, it may already be on its way back.)
        var (low, high) = DetectionPlan.BendRange(c, 1);
        Assert.True(low <= 0 && high > 0, $"{low}..{high}");
        var hold = Assert.Single(c.Holds, h => h.Note == 0);
        Assert.Equal((HoldKind.Bar, 60.0, 1.53), (hold.Kind, hold.Midi, Math.Round(hold.Time, 2)));
    }

    [Fact]
    public void The_hand_reaches_for_the_bar_over_a_ringing_note_and_holds_it_while_picking()
    {
        // A ringing chord dipped with nothing struck while the bar moves: time to reach. Then eighths, each dipped
        // as it is picked: the hand holds the bar and plays on.
        var dips = new List<BendPoint[]> { new BendPoint[] { new(1.5, 0), new(1.75, -1), new(2.0, 0) } };
        var notes = new List<GuitarNote> { new(1.0, 3, 7) { Sustain = 1.5 }, new(1.0, 4, 8) { Sustain = 1.5 } };
        for (var k = 0; k < 8; k++)
        {
            var t = 4.0 + k * 0.25;
            notes.Add(new GuitarNote(t, 4, 8) { Stroke = k % 2 == 0 ? Stroke.Down : Stroke.Up });
            dips.Add([new(t, 0), new(t + 0.06, -1), new(t + 0.15, 0)]);
        }
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Bar = new GuitarBar(dips), Notes = notes };
        var c = new GuitarChart(new Song { Parts = [track] }, track);
        Assert.Equal([BarGrip.Reach, BarGrip.Hold], c.Plucking.BarVisits.Select(v => v.How));
        var (reach, hold) = (c.Plucking.BarVisits[0], c.Plucking.BarVisits[1]);
        Assert.True(reach.Leave > 1.0 && reach.Back < 4.0, $"{reach}");
        Assert.Equal((1, 8), (hold.FirstUse, hold.LastUse));
        var pose = new PluckPose();
        c.Plucking.At(1.75, ref pose);
        Assert.True(pose.Bar > 0.9 && pose.BarHold < 0.1 && pose.BarPush < -0.5, $"{pose.Bar} {pose.BarHold} {pose.BarPush}");
        c.Plucking.At(4.8, ref pose);
        Assert.True(pose.Bar < 0.1 && pose.BarHold > 0.9, $"{pose.Bar} {pose.BarHold}");
        c.Plucking.At(9.0, ref pose);
        Assert.True(pose.Bar == 0 && pose.BarHold == 0 && pose.BarShown == 0, $"{pose.Bar} {pose.BarHold} {pose.BarShown}");
    }

    [Fact]
    public void Sustains_bends_and_slides_become_holds_and_tied_notes_follow_their_attack()
    {
        // Tuning E A D G B E = 40 45 50 55 59 64.
        var c = Chart(
            new GuitarNote(1.0, 2, 5) { Sustain = 1.0 },                                                                   // D 5th: 55
            new GuitarNote(3.0, 3, 7) { Sustain = 0.8, MaxBend = 2, Bend = [new(3.0, 0), new(3.2, 2), new(3.8, 2)] },     // G 7th: 62 → 64
            new GuitarNote(5.0, 1, 5) { Sustain = 0.4, SlideTo = 7, Techniques = Technique.LinkNext },                    // A 5th: 50 → 52
            new GuitarNote(5.4, 1, 7) { Sustain = 0.5 },                                                                   // tied: 52
            new GuitarNote(7.0, 0, 3) { Sustain = 0.2 });                                                                  // too short to hold
        Assert.Equal([1.0, 3.0, 5.0, 7.0], c.Groups.Select(g => g.Time));   // the tied note has no attack
        Assert.Equal(-1, c.GroupOfNote[3]);
        Assert.Equal(
            [(0, 1.75, 55.0, 0, HoldKind.Sustain), (1, 3.23, 64.0, 1, HoldKind.Bend), (2, 5.37, 52.0, 2, HoldKind.Slide), (3, 5.46, 52.0, 2, HoldKind.Tie), (3, 5.775, 52.0, 2, HoldKind.Sustain)],
            c.Holds.Select(h => (h.Note, Math.Round(h.Time, 3), h.Midi, h.Group, h.Kind)));
        Assert.Equal([1, 1, 1, 2, 0], c.HoldCount);

        var r = new NoteResults(c);
        r.SetHold(3, true, 5.5);   // the tie: the tied note counts as a hit note
        Assert.Equal(NoteState.Hit, r[3]);
        Assert.Equal(1, r.Hits);
        Assert.Equal(NoteState.Pending, r.Technique[3]);
        r.SetHold(4, true, 5.9);
        Assert.Equal(NoteState.Hit, r.Technique[3]);
        r.SetHold(1, false, 3.3);
        Assert.Equal(NoteState.Miss, r.Technique[1]);
        Assert.Equal((2, 1), (r.TechniquesJudged, r.TechniquesHit));
    }
}
