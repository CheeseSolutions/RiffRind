using System.Numerics;
using RiffRind.Views;

namespace RiffRind.Views.Tests;

/// <summary>The views' colours in each theme (CheeseHub D10): the words and marks on the tab and staff stay readable on their paper, and High contrast is higher.</summary>
public class ViewPaletteTests
{
    public static TheoryData<string> Papers => ["Dark", "Light", "HighContrast"];

    private static ViewPalette Paper(string name) => name switch
    {
        "Light" => ViewPalette.LightPaper,
        "HighContrast" => ViewPalette.HighContrastPaper,
        _ => ViewPalette.Stage,
    };

    /// <summary>Text needs 4.5:1, 7:1 in High contrast (CheeseHub theming.md).</summary>
    private static float Needed(ViewPalette p) => p.InkContrast >= 7 ? 7 : 4.5f;

    private static Vector3 Rgb(Vector4 c) => new(c.X, c.Y, c.Z);

    /// <summary>Strings' and hands' colours of every kind: the saturated hues, a pale grey and white.</summary>
    private static readonly Vector4[] PlayerColors =
    [
        new(1, 0.2f, 0.2f, 1), new(1, 0.6f, 0.1f, 1), new(1, 1, 0.2f, 1), new(0.3f, 1, 0.4f, 1), new(0.2f, 0.85f, 1, 1),
        new(0.3f, 0.45f, 1, 1), new(0.8f, 0.4f, 1, 1), new(1, 0.4f, 0.8f, 1), new(0.85f, 0.85f, 0.9f, 1), new(1, 1, 1, 1),
        new(0.36f, 0.8f, 0.62f, 1), new(0.1f, 0.1f, 0.4f, 1),
    ];

    [Theory]
    [MemberData(nameof(Papers))]
    public void Words_and_marks_on_the_paper_are_readable(string name)
    {
        var p = Paper(name);
        var needed = name == "Dark" ? 4.5f : Needed(p);
        foreach (var (what, c) in new[] { ("text", p.Text), ("dim", p.Dim), ("strong", p.Strong), ("mark", p.Mark), ("bend", p.Bend), ("bar", p.Bar), ("hit", p.Hit), ("miss", p.Miss), ("wrong", p.Wrong), ("fingering", p.Fingering) })
        {
            var ratio = ViewPalette.Contrast(Rgb(c), p.Background);
            Assert.True(ratio >= needed, $"{name} {what}: {ratio:0.00}:1, needs {needed}:1");
        }
    }

    [Theory]
    [MemberData(nameof(Papers))]
    public void The_lines_and_now_stand_out_from_the_paper(string name)
    {
        var p = Paper(name);
        foreach (var (what, c) in new[] { ("tab line", p.TabLine), ("staff line", p.StaffLine), ("now", p.NowLine with { W = 1 }) })
        {
            var ratio = ViewPalette.Contrast(Rgb(c), p.Background);
            Assert.True(ratio >= 1.8f, $"{name} {what}: {ratio:0.00}:1");
        }
    }

    [Fact]
    public void A_players_colour_is_brought_to_the_papers_contrast_and_keeps_its_hue()
    {
        foreach (var p in new[] { ViewPalette.LightPaper, ViewPalette.HighContrastPaper, ViewPalette.StageHighContrast })
        {
            foreach (var c in PlayerColors)
            {
                var ink = p.Ink(c);
                var ratio = ViewPalette.Contrast(Rgb(ink), p.Background);
                Assert.True(ratio >= p.InkContrast, $"{c} → {ink}: {ratio:0.00}:1, needs {p.InkContrast}:1");
                Assert.Equal(c.W, ink.W);
                if (p == ViewPalette.LightPaper && c.X + c.Y + c.Z > 0.1f)
                {
                    // Darkening scales each channel alike: the proportions (the hue) stay.
                    var k = ink.X / c.X;
                    Assert.Equal(c.Y * k, ink.Y, 3);
                    Assert.Equal(c.Z * k, ink.Z, 3);
                }
            }
        }
    }

    [Fact]
    public void The_dark_stage_leaves_a_players_colour_as_it_is()
    {
        foreach (var c in PlayerColors) Assert.Equal(c, ViewPalette.Stage.Ink(c));
    }

    [Fact]
    public void High_contrast_brightens_the_stage_s_lines()
    {
        var (dark, hc) = (ViewPalette.Stage, ViewPalette.StageHighContrast);
        foreach (var (what, d, h) in new[] { ("rail", dark.LaneRail, hc.LaneRail), ("downbeat", dark.Downbeat, hc.Downbeat), ("beat", dark.Beat, hc.Beat), ("fret", dark.FretLane, hc.FretLane), ("dim", dark.Dim, hc.Dim) })
        {
            var before = ViewPalette.Contrast(Rgb(d), dark.Background);
            var after = ViewPalette.Contrast(Rgb(h), hc.Background);
            Assert.True(after > before * 1.3f, $"{what}: {before:0.00}:1 → {after:0.00}:1");
        }
        Assert.True(ViewPalette.Contrast(Rgb(hc.Dim), hc.Background) >= 7);
    }
}
