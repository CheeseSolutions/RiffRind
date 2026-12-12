using RiffRind.Charts;
using RiffRind.Songs;
using RiffRind.Views.Guitar;

namespace RiffRind.Views.Tests;

public class BendLabelTests
{
    [Theory]
    [InlineData(0.5, "¼")]
    [InlineData(1, "½")]
    [InlineData(2, "full")]
    [InlineData(3, "1½")]
    [InlineData(4, "2")]
    public void Bends_are_labelled_in_steps_from_semitones(double semitones, string label)
    {
        Assert.Equal(label, NoteMarks.BendSteps(semitones));
    }
}

public class HighwayCameraTests
{
    private static RiffRind.Charts.Guitar.GuitarChart Chart(IEnumerable<(double Time, int Fret)> notes, IEnumerable<RiffRind.Songs.Guitar.HandPosition> hands)
    {
        var track = new RiffRind.Songs.Guitar.GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [.. notes.Select(n => new RiffRind.Songs.Guitar.GuitarNote(n.Time, 2, n.Fret))],
            HandPositions = [.. hands],
        };
        var song = new RiffRind.Songs.Song { Info = new RiffRind.Songs.SongInfo { Title = "Test", Length = 120 }, Parts = [track] };
        return new RiffRind.Charts.Guitar.GuitarChart(song, track);
    }

    /// <summary>Runs the camera from <paramref name="from"/> to <paramref name="to"/> at 60 frames a second; returns how far each edge moved in all.</summary>
    private static (float Low, float High) Run(HighwayCamera camera, RiffRind.Charts.Guitar.GuitarChart chart, double from, double to)
    {
        float low = 0, high = 0;
        camera.Update(chart, from);
        for (var t = from + 1 / 60.0; t < to; t += 1 / 60.0)
        {
            float l = camera.Low, h = camera.High;
            camera.Update(chart, t);
            low += Math.Abs(camera.Low - l);
            high += Math.Abs(camera.High - h);
        }
        return (low, high);
    }

    [Fact]
    public void The_camera_stays_still_while_chords_change_inside_the_picture()
    {
        // A chord change every half second between the 5th and the 7th position, as a Rocksmith chart anchors them.
        var hands = Enumerable.Range(0, 80).Select(i => new RiffRind.Songs.Guitar.HandPosition(i * 0.5, i % 2 == 0 ? 5 : 7, 4));
        var notes = Enumerable.Range(0, 80).Select(i => (i * 0.5, i % 2 == 0 ? 5 : 9));
        var chart = Chart(notes, hands);
        var camera = new HighwayCamera();
        Assert.Equal((0f, 0f), Run(camera, chart, -5, 45));
        Assert.Equal((4f, 10f), (camera.Low, camera.High));
    }

    [Fact]
    public void A_hand_that_stays_put_is_framed_closely()
    {
        var notes = Enumerable.Range(0, 40).Select(i => (i * 0.25, 7 + i % 3));
        var camera = new HighwayCamera();
        camera.Update(Chart(notes, [new(0, 7, 4)]), 5);
        Assert.Equal((6f, 10f), (camera.Low, camera.High));
    }

    [Fact]
    public void The_camera_is_there_before_notes_far_up_the_neck_arrive_and_does_not_overshoot()
    {
        var notes = Enumerable.Range(0, 20).Select(i => (i * 0.5, 3)).Concat(Enumerable.Range(0, 20).Select(i => (10 + i * 0.5, 15)));
        var chart = Chart(notes, [new(0, 2, 4), new(10, 14, 4)]);
        var camera = new HighwayCamera();
        Run(camera, chart, 0, 5);
        Assert.Equal((1f, 5f), (camera.Low, camera.High));
        // Before the first note up there reaches the strings, its frets are in the picture, and the old ones too
        // while their last note sounds.
        camera.Update(chart, 9.5);
        Assert.True(camera.Low <= 1 && camera.High >= 17, $"{camera.Low}..{camera.High}");
        // Then it closes in on the new position. No way is travelled twice: each edge moves one way only.
        var moved = Run(camera, chart, 5, 15);
        Assert.Equal((13f, 17f), (camera.Low, camera.High));
        Assert.Equal(12, moved.Low, 2);
        Assert.Equal(12, moved.High, 2);
    }

    [Fact]
    public void Notes_that_wander_get_one_wide_picture_instead_of_a_chase()
    {
        // Four seconds at the 3rd position, then a second each at the 10th, the 3rd, the 15th, the 3rd, the 10th (too
        // short to move for each one), then eight seconds at the 3rd again.
        int[] positions = [3, 3, 3, 3, 10, 3, 15, 3, 10, 3, 3, 3, 3, 3, 3, 3, 3];
        var notes = positions.SelectMany((p, k) => Enumerable.Range(0, 4).Select(i => (k * 1.0 + i * 0.25, p)));
        var hands = positions.Select((p, k) => new RiffRind.Songs.Guitar.HandPosition(k * 1.0, p, 4));
        var chart = Chart(notes, hands);
        var camera = new HighwayCamera();
        // Close in on the steady parts, one wide picture for the whole wander, held still.
        camera.Update(chart, 2);
        Assert.Equal((2f, 6f), (camera.Low, camera.High));
        Assert.Equal((0f, 0f), Run(camera, chart, 4, 8.7));
        Assert.Equal((2f, 18f), (camera.Low, camera.High));
        camera.Update(chart, 12);
        Assert.Equal((2f, 6f), (camera.Low, camera.High));
    }

    [Fact]
    public void The_picture_zooms_into_part_of_itself_only_when_that_lasts()
    {
        // Frets 3 to 9 for eight seconds with two seconds on the 3rd alone in the middle; then the 3rd for good.
        var wide = Enumerable.Range(0, 6).Select(i => (i * 0.5, i % 2 == 0 ? 3 : 9))
            .Concat(Enumerable.Range(0, 4).Select(i => (3 + i * 0.5, 3)))
            .Concat(Enumerable.Range(0, 6).Select(i => (5 + i * 0.5, i % 2 == 0 ? 3 : 9)));
        var notes = wide.Concat(Enumerable.Range(0, 40).Select(i => (8 + i * 0.5, 3)));
        var chart = Chart(notes, [new(0, 3, 1)]);
        var camera = new HighwayCamera();
        Assert.Equal((0f, 0f), Run(camera, chart, -2, 6.5));
        Assert.Equal((2f, 9f), (camera.Low, camera.High));
        // The 3rd alone is padded to four frets around it.
        camera.Update(chart, 10);
        Assert.Equal((0.5f, 4.5f), (camera.Low, camera.High));
    }

    [Fact]
    public void Every_note_is_in_the_picture_while_it_is_played()
    {
        var random = new Random(7);
        var notes = new List<(double, int)>();
        var hands = new List<RiffRind.Songs.Guitar.HandPosition>();
        var t = 0.0;
        for (var phrase = 0; phrase < 60; phrase++)
        {
            var hand = random.Next(1, 19);
            hands.Add(new(t, hand, 4));
            for (var n = random.Next(1, 16); n > 0; n--)
            {
                notes.Add((t, random.Next(0, 4) == 0 ? 0 : hand + random.Next(0, 4)));
                t += random.Next(1, 5) * 0.125;
            }
        }
        var chart = Chart(notes, hands);
        var camera = new HighwayCamera();
        foreach (var (time, fret) in notes)
        {
            camera.Update(chart, time);
            var hand = chart.HandAt(time)!.Value;
            float low = fret > 0 ? fret - 1 : hand.Fret - 1, high = fret > 0 ? fret : hand.Fret + 3;
            Assert.True(camera.Low <= Math.Min(low, hand.Fret - 1) + 1e-4 && camera.High >= high - 1e-4,
                $"{time:0.00}: fret {fret} (hand {hand.Fret}) outside {camera.Low}..{camera.High}");
        }
        var keys = camera.Keys;
        for (var i = 1; i < keys.Length; i++) Assert.True(keys[i].Time >= keys[i - 1].Time);
    }
}

public class FretScaleTests
{
    private static readonly FretScale Frets = FretScale.Classic;

    [Fact]
    public void A_real_necks_frets_are_the_guitars_own()
    {
        // 648 mm at 0.2 units per 7 mm: the 12th wire halfway to the bridge, each octave half as wide.
        var real = FretScale.Of(648, 0.2f / 7, 0);
        Assert.Equal(648 * 0.2f / 7, real.Bridge, 2);
        Assert.Equal(real.Bridge / 2, real.Wire(12), 3);
        Assert.Equal(0.5f, real.Width(13) / real.Width(1), 3);
        for (var f = 1; f <= 24; f++) Assert.Equal(1, real.Widened(f), 3);
        // The classic highway is wider everywhere, more so up the neck.
        Assert.InRange(Frets.Widened(1), 1.2f, 1.3f);
        Assert.True(Frets.Widened(12) > Frets.Widened(1));
        // And a bass's longer neck has wider frets.
        Assert.True(FretScale.Of(864, 0.2f / 7, 0).Width(1) > real.Width(1));
    }

    [Fact]
    public void Frets_narrow_up_the_neck_like_a_guitars_but_less()
    {
        Assert.Equal(0, Frets.Wire(0), 5);
        Assert.Equal(FretScale.ClassicFirst, Frets.Width(1), 4);
        for (var f = 2; f <= 24; f++) Assert.True(Frets.Width(f) < Frets.Width(f - 1));
        // A real neck halves the space every octave; the highway keeps the high frets wider than that.
        var octave = Frets.Width(13) / Frets.Width(1);
        Assert.InRange(octave, 0.5f, 0.65f);
        Assert.InRange(Frets.Width(24) / Frets.Width(1), 0.3f, 0.45f);
        Assert.Equal((Frets.Wire(4) + Frets.Wire(5)) / 2, Frets.Middle(5), 5);
    }
}

public class TailCurveTests
{
    private static RiffRind.Songs.Guitar.GuitarNote Bent(params (double Time, double Semitones)[] points) =>
        new(1, 2, 7) { Sustain = 1, MaxBend = points.Max(p => p.Semitones), Bend = [.. points.Select(p => new RiffRind.Songs.BendPoint(p.Time, p.Semitones))] };

    [Fact]
    public void Bends_ease_between_their_points()
    {
        var note = Bent((1, 0), (1.5, 2));
        Assert.Equal(0, note.BendAt(1), 6);
        Assert.Equal(1, note.BendAt(1.25), 6);
        Assert.Equal(2, note.BendAt(1.5), 6);
        // Eased: slower than a straight line near the ends.
        Assert.True(note.BendAt(1.05) < 0.2 * 0.5);
        Assert.True(note.BendAt(1.45) > 2 - 0.2 * 0.5);
    }

    [Fact]
    public void A_bend_whose_first_point_comes_late_rises_to_it_instead_of_jumping()
    {
        var note = Bent((1.6, 2), (1.9, 0));
        Assert.Equal(0, note.BendAt(1.3), 6);
        var before = note.BendAt(1.54);
        Assert.InRange(before, 0.1, 1.9);
        Assert.Equal(2, note.BendAt(1.6), 6);
    }

    [Fact]
    public void Slides_rest_on_both_frets_and_glide_between()
    {
        Assert.Equal(0, Easing.Slide(0.05));
        Assert.Equal(1, Easing.Slide(0.95));
        Assert.Equal(0.5, Easing.Slide(0.5), 6);
        for (var u = 0.0; u < 1; u += 0.01) Assert.True(Easing.Slide(u + 0.01) >= Easing.Slide(u));
    }

    [Fact]
    public void A_views_sentence_is_a_template_filled_in_any_order()
    {
        Span<char> to = stackalloc char[64];
        var n = ViewTexts.Fill(to, ViewTexts.English.NextSection, "name", "Chorus", "seconds", "12");
        Assert.Equal("next: Chorus in 12s", to[..n].ToString());
        // A translation orders the places as its language does; a place nobody fills stays as written.
        Assert.Equal("12 s múlva: Chorus {x}", ViewTexts.Filled("{seconds} s múlva: {name} {x}", "name", "Chorus", "seconds", "12"));
        // What doesn't fit is cut off, not thrown.
        Assert.Equal(8, ViewTexts.Fill(to[..8], ViewTexts.English.NextSection, "name", "Chorus", "seconds", "12"));
        var range = new RiffRind.Charts.PhraseRange(57, 52, 52, 57, false);
        Assert.Equal(ViewTexts.English.Describe(range), ViewTexts.Filled(ViewTexts.English.DownTo, "from", "A3", "to", "E3"));
    }
}
