using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui.Guitar;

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
