using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Ui;

/// <summary>
/// Where things are on a fretboard drawn by <see cref="Gui.Fretboard"/>, in units: a string's line, a fret's wire,
/// the middle of a fret's space (where a finger goes) and the peg a string is wound on. When the strings are too
/// close for a peg each in a line, the pegs stand in two staggered columns.
/// </summary>
public readonly record struct FretboardLayout(RectF Area, RectF Neck, int Strings, int Frets, bool Mirrored, bool LowStringOnTop, float Gap, float Peg, bool Staggered)
{
    private const float Margin = 6;

    /// <summary>The middle of string <paramref name="s"/>'s peg.</summary>
    public float PegX(int s)
    {
        var x = Margin + Peg / 2 + (Staggered && s % 2 == 1 ? Peg * 1.05f : 0);
        return Mirrored ? Area.Right - x : Area.X + x;
    }

    /// <summary>Where a peg's mark goes: past all the pegs, before the nut.</summary>
    public RectF MarkCell(int s)
    {
        var x = Margin + Peg * (Staggered ? 2.15f : 1.1f);
        return new RectF(Mirrored ? Area.Right - x - Peg : Area.X + x, StringY(s) - Peg / 2, Peg, Peg);
    }

    /// <summary>How wide the headstock is for pegs of <paramref name="peg"/> units, staggered or not.</summary>
    internal static float HeadWidth(float peg, bool staggered, float gap) => Margin + peg * (staggered ? 3.2f : 2.15f) + Math.Max(gap * 1.2f, 22);

    /// <summary>Strings lowest first; the low string at the bottom unless <see cref="LowStringOnTop"/>.</summary>
    public float StringY(int s) => Neck.Y + Gap * (0.5f + (LowStringOnTop ? s : Strings - 1 - s));

    /// <summary>The wire of fret <paramref name="f"/> (0 = the nut), spaced like a real neck: closer up the neck.</summary>
    public float FretX(int f)
    {
        // The share of the shown frets' length up to fret f, by the rule of 18 (2^(-f/12) of the string is left).
        var full = 1 - MathF.Pow(2, -Frets / 12f);
        var x = Neck.W * (1 - MathF.Pow(2, -f / 12f)) / full;
        return Mirrored ? Neck.Right - x : Neck.X + x;
    }

    /// <summary>Where a finger goes for fret <paramref name="f"/>: the middle of its space; 0 is just off the nut, on the headstock side.</summary>
    public float SpotX(int f) => f <= 0 ? FretX(0) + (Mirrored ? 1 : -1) * Math.Max(Gap * 0.6f, 11) : (FretX(f - 1) + FretX(f)) / 2;
}

public sealed partial class Gui
{
    /// <summary>The height a fretboard of <paramref name="strings"/> strings wants, in units.</summary>
    public static float FretboardHeight(int strings) => 28 * strings + 12;

    /// <summary>
    /// A guitar's neck seen from the player: the headstock with its pegs, the nut, <paramref name="frets"/> frets with inlays, and nothing on it yet.
    /// The strings, pegs and dots are drawn over it with <see cref="FretboardString"/>, <see cref="FretboardPeg"/> and
    /// <see cref="FretboardDot"/>, so the caller decides what is lit. A left-handed neck (<paramref name="mirrored"/>)
    /// has its headstock on the right.
    /// </summary>
    public FretboardLayout Fretboard(RectF area, int strings, int frets, bool mirrored = false, bool lowStringOnTop = false)
    {
        strings = Math.Max(1, strings);
        frets = Math.Max(1, frets);
        var gap = area.H / strings;
        // A peg must hold its note's name; strings closer than that get their pegs staggered.
        var peg = Math.Clamp(gap * 0.92f, 22, 30);
        var staggered = peg > gap * 1.02f;
        var head = Math.Min(area.W * 0.3f, FretboardLayout.HeadWidth(peg, staggered, gap));
        var neck = mirrored ? new RectF(area.X, area.Y, area.W - head, area.H) : new RectF(area.X + head, area.Y, area.W - head, area.H);
        var layout = new FretboardLayout(area, neck, strings, frets, mirrored, lowStringOnTop, gap, peg, staggered);

        var wood = Disabled ? Theme.Inset : Theme.Control;
        var wire = Disabled ? Theme.Control : Theme.TextDisabled;
        var headstock = mirrored ? new RectF(neck.Right - 6, area.Y - 4, head + 6, area.H + 8) : new RectF(area.X, area.Y - 4, head + 6, area.H + 8);
        Draw.Rect(Px(headstock), Theme.Inset, Math.Min(gap * 0.6f, 14) * Unit);
        Draw.Rect(Px(neck), wood);

        // Inlays between the middle strings, a pair at the 12th and 24th.
        var dot = Math.Min(gap * 0.55f, 14);
        for (var f = 3; f <= frets; f++)
        {
            var pair = f % 12 == 0;
            if (!pair && f % 12 is not (3 or 5 or 7 or 9)) continue;
            var x = layout.SpotX(f);
            ReadOnlySpan<float> ys = pair ? [neck.Y + neck.H * 0.3f, neck.Y + neck.H * 0.7f] : [neck.CenterY];
            foreach (var y in ys)
            {
                var r = Px(new RectF(x - dot / 2, y - dot / 2, dot, dot));
                Draw.Rect(r, Theme.Inset, r.W / 2);
            }
        }

        // Frets, then the nut in bone.
        var thin = MathF.Max(2, MathF.Round(2 * Unit));
        for (var f = 1; f <= frets; f++)
        {
            var x = MathF.Round(layout.FretX(f) * Unit);
            var r = Px(neck);
            Draw.Rect(new RectF(x - thin / 2, r.Y, thin, r.H), wire);
        }
        var nut = Px(new RectF(layout.FretX(0) - (mirrored ? 0 : 5), area.Y - 2, 5, area.H + 4));
        Draw.Rect(nut, Disabled ? Theme.TextDisabled : Theme.TextDim);
        return layout;
    }

    /// <summary>
    /// A string from its peg to the end of the neck, thicker the lower it is. <paramref name="lit"/> (0–1) brightens it
    /// and puts a glow around it; <paramref name="ringing"/> (0–1) widens the glow, as if it were sounding. The
    /// colour's alpha scales the whole string (lower it to push strings back).
    /// </summary>
    public void FretboardString(in FretboardLayout layout, int s, Vector4 color, float lit = 0, float ringing = 0)
    {
        var y = layout.StringY(s);
        var low = 1 - (float)s / Math.Max(1, layout.Strings - 1);
        var thick = 1.5f + 2f * low + 1.5f * lit;
        float a = layout.Mirrored ? layout.Neck.X : layout.PegX(s), b = layout.Mirrored ? layout.PegX(s) : layout.Neck.Right;
        if (Disabled) color = Theme.TextDisabled;
        if (lit > 0)
        {
            var glow = thick + layout.Gap * (0.25f + 0.35f * ringing);
            var g = Px(new RectF(a, y - glow / 2, b - a, glow));
            Draw.Rect(g, color with { W = color.W * 0.3f * lit }, g.H / 2);
        }
        var r = Px(new RectF(a, y - thick / 2, b - a, thick));
        Draw.Rect(r with { H = MathF.Max(1, r.H) }, color with { W = color.W * (0.35f + 0.65f * lit) });
    }

    /// <summary>
    /// The peg a string is wound on, with the string's note in it. Lit, it is filled in the string's colour;
    /// <paramref name="mark"/> is written between the pegs and the nut (an arrow to turn it, a tick when done).
    /// </summary>
    public void FretboardPeg(in FretboardLayout layout, int s, ReadOnlySpan<char> name, Vector4 color, bool lit, ReadOnlySpan<char> mark = default, Vector4 markColor = default)
    {
        var y = layout.StringY(s);
        var size = layout.Peg;
        var cell = new RectF(layout.PegX(s) - size / 2, y - size / 2, size, size);
        var px = Px(cell);
        if (Disabled) { color = Theme.TextDisabled; lit = false; }
        if (lit) Draw.Rect(px, color, px.W / 2);
        else
        {
            Draw.Rect(px, Theme.Surface, px.W / 2);
            Draw.Border(px, color with { W = 0.6f }, MathF.Max(1, MathF.Round(1.5f * Unit)), px.W / 2);
        }
        TextIn(cell, name, lit ? Theme.Background : Theme.TextDim, TextStyle.Small, Align.Center);
        if (mark.IsEmpty) return;
        TextIn(layout.MarkCell(s), mark, markColor, TextStyle.Body, Align.Center);
    }

    /// <summary>A finger on string <paramref name="s"/> at fret <paramref name="fret"/>; at 0 a ring off the nut (the open string).</summary>
    public void FretboardDot(in FretboardLayout layout, int s, int fret, Vector4 color, ReadOnlySpan<char> label = default)
    {
        if (fret < 0 || fret > layout.Frets) return;
        var size = Math.Min(layout.Gap * 0.85f, 26);
        var cell = new RectF(layout.SpotX(fret) - size / 2, layout.StringY(s) - size / 2, size, size);
        var px = Px(cell);
        if (Disabled) color = Theme.TextDisabled;
        if (fret <= 0) Draw.Border(px, color, MathF.Max(2, MathF.Round(2.5f * Unit)), px.W / 2);
        else Draw.Rect(px, color, px.W / 2);
        if (!label.IsEmpty) TextIn(cell, label, fret <= 0 ? color : Theme.Background, TextStyle.Small, Align.Center);
    }
}
