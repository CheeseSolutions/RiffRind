namespace Fretbuzz.Views.Tests;

public class ViewColorTests
{
    [Fact]
    public void Bass_strings_share_the_guitar_colors()
    {
        Assert.Equal(ViewColors.String(0, 6), ViewColors.String(0, 4));  // low E
        Assert.Equal(ViewColors.String(3, 6), ViewColors.String(3, 4));  // G
        Assert.Equal(ViewColors.String(5, 6), ViewColors.String(6, 7));  // high e on a 7-string
        Assert.NotEqual(ViewColors.String(0, 7), ViewColors.String(1, 7));
    }
}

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
        Assert.Equal(label, TabView.BendLabel(semitones));
        Assert.Equal("↑" + label, HighwayView.BendLabel(semitones));
    }
}

public class HighwayCameraTests
{
    private static Fretbuzz.Game.ChartData Chart(IEnumerable<(double Time, int Fret)> notes, IEnumerable<Fretbuzz.Songs.HandPosition> hands)
    {
        var track = new Fretbuzz.Songs.Track
        {
            Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [.. notes.Select(n => new Fretbuzz.Songs.Note(n.Time, 2, n.Fret))],
            HandPositions = [.. hands],
        };
        var song = new Fretbuzz.Songs.Song { Info = new Fretbuzz.Songs.SongInfo { Title = "Test", Length = 60 }, Tracks = [track] };
        return new Fretbuzz.Game.ChartData(song, track);
    }

    /// <summary>Runs the camera from <paramref name="from"/> to <paramref name="to"/> at 60 frames a second; returns how far its middle moved in all.</summary>
    private static float Run(HighwayCamera camera, Fretbuzz.Game.ChartData chart, double from, double to)
    {
        var moved = 0f;
        for (var t = from; t < to; t += 1 / 60.0)
        {
            var before = camera.Center;
            camera.Update(chart, t, 1 / 60f);
            if (t > from) moved += Math.Abs(camera.Center - before);
        }
        return moved;
    }

    [Fact]
    public void The_camera_stays_still_while_chords_change_inside_the_picture()
    {
        // A chord change every half second between the 5th and the 7th position, as a Rocksmith chart anchors them.
        var hands = Enumerable.Range(0, 80).Select(i => new Fretbuzz.Songs.HandPosition(i * 0.5, i % 2 == 0 ? 5 : 7, 4));
        var notes = Enumerable.Range(0, 80).Select(i => (i * 0.5, i % 2 == 0 ? 5 : 9));
        var chart = Chart(notes, hands);
        var camera = new HighwayCamera();
        Run(camera, chart, 0, 2);
        Assert.Equal(0, Run(camera, chart, 2, 30), 3);
        Assert.Equal((4, 10), camera.Target);
        Assert.Equal(7, camera.Center, 3);
    }

    [Fact]
    public void The_camera_is_there_before_notes_far_up_the_neck_arrive_and_does_not_overshoot()
    {
        var notes = Enumerable.Range(0, 20).Select(i => (i * 0.5, 3)).Concat(Enumerable.Range(0, 20).Select(i => (10 + i * 0.5, 15)));
        var chart = Chart(notes, [new(0, 2, 4), new(10, 14, 4)]);
        var camera = new HighwayCamera();
        Run(camera, chart, 0, 5);
        Assert.Equal(3, camera.Center, 3);
        // While both positions are in sight the picture holds both; then it goes on to the new one. No way is
        // travelled twice: it never overshoots or swings back.
        var moved = Run(camera, chart, 5, 10);
        Assert.Equal((1, 17), camera.Target);
        Assert.Equal(9, camera.Center, 1);
        moved += Run(camera, chart, 10, 17);
        Assert.Equal(15, camera.Center, 1);
        Assert.Equal(4, camera.Width, 1);
        Assert.Equal(12, moved, 1);
    }

    [Fact]
    public void The_picture_narrows_only_after_the_wider_one_was_not_needed_for_a_while()
    {
        // Frets 3 to 9 for five seconds, then only the 3rd position.
        var notes = Enumerable.Range(0, 10).Select(i => (i * 0.5, i % 2 == 0 ? 3 : 9)).Concat(Enumerable.Range(0, 40).Select(i => (5 + i * 0.5, 3)));
        var chart = Chart(notes, [new(0, 3, 4)]);
        var camera = new HighwayCamera();
        Run(camera, chart, 0, 4);
        Assert.Equal((2, 9), camera.Target);
        Run(camera, chart, 4, 6);  // the 9th fret is behind us, but not for long yet
        Assert.Equal((2, 9), camera.Target);
        Run(camera, chart, 6, 12);
        Assert.Equal((2, 6), camera.Target);
    }
}

public class FretScaleTests
{
    [Fact]
    public void Frets_narrow_up_the_neck_like_a_guitars_but_less()
    {
        Assert.Equal(0, FretScale.Wire(0), 5);
        Assert.Equal(FretScale.First, FretScale.Width(1), 4);
        for (var f = 2; f <= 24; f++) Assert.True(FretScale.Width(f) < FretScale.Width(f - 1));
        // A real neck halves the space every octave; the highway keeps the high frets wider than that.
        var octave = FretScale.Width(13) / FretScale.Width(1);
        Assert.InRange(octave, 0.5f, 0.65f);
        Assert.InRange(FretScale.Width(24) / FretScale.Width(1), 0.3f, 0.45f);
        Assert.Equal((FretScale.Wire(4) + FretScale.Wire(5)) / 2, FretScale.Middle(5), 5);
    }
}

public class TailCurveTests
{
    private static Fretbuzz.Songs.Note Bent(params (double Time, double Semitones)[] points) =>
        new(1, 2, 7) { Sustain = 1, MaxBend = points.Max(p => p.Semitones), Bend = [.. points.Select(p => new Fretbuzz.Songs.BendPoint(p.Time, p.Semitones))] };

    [Fact]
    public void Bends_ease_between_their_points()
    {
        var note = Bent((1, 0), (1.5, 2));
        Assert.Equal(0, HighwayView.BendAt(note, 1), 6);
        Assert.Equal(1, HighwayView.BendAt(note, 1.25), 6);
        Assert.Equal(2, HighwayView.BendAt(note, 1.5), 6);
        // Eased: slower than a straight line near the ends.
        Assert.True(HighwayView.BendAt(note, 1.05) < 0.2 * 0.5);
        Assert.True(HighwayView.BendAt(note, 1.45) > 2 - 0.2 * 0.5);
    }

    [Fact]
    public void A_bend_whose_first_point_comes_late_rises_to_it_instead_of_jumping()
    {
        var note = Bent((1.6, 2), (1.9, 0));
        Assert.Equal(0, HighwayView.BendAt(note, 1.3), 6);
        var before = HighwayView.BendAt(note, 1.54);
        Assert.InRange(before, 0.1, 1.9);
        Assert.Equal(2, HighwayView.BendAt(note, 1.6), 6);
    }

    [Fact]
    public void Slides_rest_on_both_frets_and_glide_between()
    {
        Assert.Equal(0, HighwayView.SlideEase(0.05));
        Assert.Equal(1, HighwayView.SlideEase(0.95));
        Assert.Equal(0.5, HighwayView.SlideEase(0.5), 6);
        for (var u = 0.0; u < 1; u += 0.01) Assert.True(HighwayView.SlideEase(u + 0.01) >= HighwayView.SlideEase(u));
    }
}
