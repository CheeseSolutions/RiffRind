using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Songs.Tests;

public sealed class GuitarBarTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fretbuzz-bar").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static BendPoint[] Curve(params (double Time, double Semitones)[] points) => [.. points.Select(p => new BendPoint(p.Time, p.Semitones))];

    [Fact]
    public void A_dip_eases_down_and_back_and_rests_outside()
    {
        var bar = new GuitarBar([Curve((1, 0), (1.5, -2), (2, 0))]);
        var use = Assert.Single(bar.Uses);
        Assert.Equal((1.0, 2.0, BarShape.Dip, -2.0), (use.Start, use.End, use.Shape, use.Depth));
        Assert.Equal(0, bar.At(0.5));
        Assert.Equal(-2, bar.At(1.5), 6);
        Assert.Equal(-1, bar.At(1.25), 6);
        Assert.Equal(0, bar.At(2.5));
        Assert.Equal((-2.0, 0.0), bar.Range(0, 3));
        Assert.Null(bar.Over(3, 4));
        Assert.Equal(0, use.First);
    }

    [Fact]
    public void A_held_dive_followed_by_a_beat_from_rest_snaps_back()
    {
        // (Eruption: each beat dives and holds; the next starts from rest again.)
        var bar = new GuitarBar([Curve((0, 0), (0.75, -6), (1, -6)), Curve((1, 0), (1.75, -6), (2, -6))]);
        Assert.Equal(2, bar.Uses.Length);
        Assert.All(bar.Uses, u => Assert.Equal(BarShape.Dive, u.Shape));
        Assert.Equal(-6, bar.At(1), 6);
        Assert.Equal(0, bar.At(1 + GuitarBar.Snap), 6);
        // The last one comes back after its end.
        Assert.Equal(2 + GuitarBar.Return, bar.Uses[1].End, 6);
        Assert.Equal(0, bar.At(2.5));
    }

    [Fact]
    public void A_curve_that_starts_away_from_rest_is_a_predive_pushed_before()
    {
        var bar = new GuitarBar([Curve((0, 0), (0.5, -1), (1, 0)), Curve((3, -4), (3.5, 0))]);
        Assert.Equal(2, bar.Uses.Length);
        var pre = bar.Uses[1];
        Assert.Equal((BarShape.Predive, 3 - GuitarBar.Set), (pre.Shape, pre.Start));
        Assert.Equal(-4, bar.At(3), 6);
        Assert.Equal(0, bar.At(2.5), 6);

        // Struck while down: heard down.
        var part = new GuitarPart { Tuning = [40, 45, 50, 55, 59, 64], Bar = bar, Notes = [new GuitarNote(3, 2, 5) { Sustain = 0.5 }] };
        Assert.Equal(55 - 4, part.AttackPitch(part.Notes[0]));
        Assert.Equal(-4, part.OffsetAt(part.Notes[0], 3), 6);
        var heard = Assert.Single(part.PitchNotes());
        Assert.Equal(-4, heard.Bar![0].Semitones, 6);
    }

    [Fact]
    public void A_curve_that_goes_on_from_the_last_joins_it()
    {
        var bar = new GuitarBar([Curve((0, 0), (1, -4)), Curve((1, -4), (2, 0))]);
        var use = Assert.Single(bar.Uses);
        Assert.Equal(BarShape.Dive, use.Shape);   // (two seconds down and back: longer than a dip)
        Assert.Equal(-4, bar.At(1), 6);
    }

    [Fact]
    public void Shaking_is_vibrato_and_pulling_up_is_a_pull()
    {
        var shake = new GuitarBar([Curve((0, 0), (0.1, 1), (0.2, -1), (0.3, 1), (0.4, -1), (0.5, 0))]);
        Assert.Equal(BarShape.Vibrato, Assert.Single(shake.Uses).Shape);
        var pull = new GuitarBar([Curve((0, 0), (0.5, 2), (1, 0))]);
        Assert.Equal((BarShape.Pull, 2.0), (Assert.Single(pull.Uses).Shape, pull.Uses[0].Depth));
    }

    [Fact]
    public void Retiming_moves_the_bar_with_the_notes()
    {
        var bar = new GuitarBar([Curve((1, 0), (1.5, -2), (2, 0))]).Retimed(t => t * 2);
        Assert.Equal((2.0, 4.0), (bar.Uses[0].Start, bar.Uses[0].End));
        Assert.Equal(-2, bar.At(3), 6);
    }

    [Fact]
    public void Guitar_pro_whammy_is_imported_as_the_parts_bar()
    {
        // (alphaTex: quarter tones, across the beat; 60 bpm, a beat a second.)
        var path = Path.Combine(_dir, "bar.atex");
        File.WriteAllText(path, """
            \title "Bar" \tempo 60
            \track "Lead"
            \staff {tabs}
            :4 3.3 {tb (0 -4 0)} 5.3 r 5.3 {tb (-8 0)}
            """);
        var warnings = new List<string>();
        var part = AlphaTabImporter.Import(path, warnings).GuitarParts()[0];
        Assert.Empty(warnings);
        Assert.Equal([BarShape.Dip, BarShape.Predive], part.Bar.Uses.Select(u => u.Shape));
        Assert.Equal(-2, part.Bar.At(0.5), 6);
        Assert.Equal(-4, part.Bar.At(3), 6);
        Assert.Equal(55 + 5 - 4, part.AttackPitch(part.Notes[2]));
        // A song without a bar has none.
        File.WriteAllText(path, "\\track \"Gtr\" \\staff {tabs} :4 0.6 1.6");
        Assert.False(AlphaTabImporter.Import(path, warnings).GuitarParts()[0].Bar.Any);
    }
}
