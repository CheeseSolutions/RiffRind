using System.Numerics;

using Fretbuzz.Music.Guitar;

namespace Fretbuzz.Views.Guitar;

/// <summary>Which way the highway's neck looks.</summary>
public enum NeckFacing
{
    /// <summary>The player's own view, through the neck: the board is on the camera's side, the strings lie beyond the
    /// fret wires, fingers come from behind and press the strings toward the player. The board's middle is furthest away.</summary>
    Away,
    /// <summary>As in a mirror: the board faces the player, the strings lie in front of the fret wires, the hands are on
    /// the camera's side. The exact mirror image of <see cref="Away"/> in depth.</summary>
    Toward,
}

/// <summary>
/// Where a <see cref="NeckShape"/> puts the frets (<see cref="Frets"/>) and the strings on the highway. Along the neck:
/// the distance from the nut in <see cref="FretScale"/> units, mapped to the real neck by its share of the way to the bridge. The string gap at the
/// nut is the highway's own (<see cref="Gap"/> grows from there); the lowest row stays where it is above the floor, so
/// the strings fan upward. The radius puts the middle strings behind the outer ones (z; in front of them when the neck
/// faces the player), exaggerated <see cref="NeckShape.ArchScale"/> times.
/// </summary>
internal readonly struct NeckGeometry(NeckShape shape, float nutGap, float baseY, int strings, NeckFacing facing = NeckFacing.Away)
{
    /// <summary>The side of the strings the board is on, in depth: +1 toward the camera (<see cref="NeckFacing.Away"/>),
    /// -1 away from it.</summary>
    public float Face => facing == NeckFacing.Away ? 1f : -1f;

    /// <summary>Where the frets lie along the neck.</summary>
    public FretScale Frets { get; } = FretScale.Of(shape.ScaleLengthMm, nutGap / shape.NutGapMm, shape.FretWidening);

    /// <summary>Half the depth of a fret wire, and of the thickest string the highway draws.</summary>
    public const float WireHalf = 0.03f, ThickestString = 0.024f;

    /// <summary>Half the thickness of string <paramref name="s"/> (0 = lowest-pitched) of <paramref name="count"/>.</summary>
    public static float StringHalf(int s, int count) =>
        0.014f + (count > 1 ? 0.010f * (count - 1 - s) / (count - 1) : 0);

    /// <summary>The air between the thickest string and the fret wires' crowns <paramref name="along"/> the neck: the
    /// action, low at the nut and rising toward the bridge. Several times a real guitar's, like the board's curve: the
    /// camera looks nearly along the depth, and a real action would not show.</summary>
    public float Clearance(float along) => 0.06f + 0.04f * MathF.Max(0, Share(along));

    /// <summary>Where the fret wires' crowns are in depth at height <paramref name="y"/>: on the board's side of the
    /// strings, clear of the thickest one, following the board's curve.</summary>
    public float CrownZ(float y, float along) => ArchZ(y, along) + Face * (ThickestString + Clearance(along));

    /// <summary>The middle of a fret wire in depth, and the board's face it stands on.</summary>
    public float WireZ(float y, float along) => CrownZ(y, along) + Face * WireHalf;
    public float BoardZ(float y, float along) => CrownZ(y, along) + Face * 2 * WireHalf;

    /// <summary>How far toward the board the middle of string <paramref name="s"/> of <paramref name="count"/> is
    /// when it lies on the board <paramref name="along"/> the neck, and when it lies on a fret wire's crown there.</summary>
    public float BoardDepth(int s, int count, float along) => CrownDepth(s, count, along) + 2 * WireHalf;
    public float CrownDepth(int s, int count, float along) => ThickestString + Clearance(along) - StringHalf(s, count);

    /// <summary>World units per millimetre of the real neck (its string gap at the nut is the highway's).</summary>
    public float UnitsPerMm => nutGap / shape.NutGapMm;

    /// <summary>How far the neck's edges are past its outer strings (millimetres).</summary>
    private const float EdgeMm = 3.5f;

    /// <summary>The middle of the neck across the strings <paramref name="along"/> it, and half its width.</summary>
    public float MiddleY(float along) => RowY((strings - 1) / 2f, along);
    public float HalfWidth(float along) => (strings - 1) * Gap(along) / 2 + EdgeMm * UnitsPerMm;

    /// <summary>The neck from the board's face to the middle of its back <paramref name="along"/> it: thicker up the neck.</summary>
    public float Thickness(float along) =>
        (shape.ThicknessMm + shape.ThickerAtTwelfthMm * Math.Clamp((Frets.FretAt(MathF.Max(along, 0)) - 1) / 11, 0, 1.5f)) * UnitsPerMm;

    /// <summary>How square the back's shoulders are (a superellipse's exponent: 2 is half an ellipse).</summary>
    private float Squareness => shape.Profile switch { NeckProfile.D => 2.6f, NeckProfile.U => 3.4f, NeckProfile.V => 1.5f, _ => 2f };

    /// <summary>
    /// A point on the neck's back <paramref name="along"/> it: <paramref name="side"/> runs across it from −1 (the
    /// edge by the bottom row) over 0 (the middle of the back) to 1. Its height and depth, and the way out of the wood
    /// there (a unit vector in height and depth).
    /// </summary>
    public (float Y, float Z, Vector2 Out) Back(float along, float side)
    {
        float a = HalfWidth(along), t = Thickness(along), n = Squareness, middle = MiddleY(along);
        side = Math.Clamp(side, -1, 1);
        var deep = MathF.Pow(MathF.Max(0, 1 - MathF.Pow(MathF.Abs(side), n)), 1 / n);
        var normal = new Vector2(MathF.Sign(side) * MathF.Pow(MathF.Abs(side), n - 1) / a, Face * MathF.Pow(deep, n - 1) / t);
        normal = normal.LengthSquared() > 1e-12f ? Vector2.Normalize(normal) : new Vector2(0, Face);
        return (middle + side * a, BoardZ(middle, along) + Face * deep * t, normal);
    }

    /// <summary>How deep inside the neck's wood a point at height <paramref name="y"/> and depth <paramref name="z"/> is
    /// <paramref name="along"/> it (about; negative: outside, by about that much). The wood is behind the board's face.</summary>
    public float Within(float y, float z, float along)
    {
        float a = HalfWidth(along), t = Thickness(along), n = Squareness, middle = MiddleY(along);
        var deep = (z - BoardZ(middle, along)) * Face;
        // (In front of the board: as far from its face as it is, or from the face's edge when it is beside the neck.)
        if (deep < 0) return -MathF.Sqrt(deep * deep + MathF.Pow(MathF.Max(0, MathF.Abs(y - middle) - a), 2));
        var g = MathF.Pow(MathF.Abs(y - middle) / a, n) + MathF.Pow(deep / t, n);
        return MathF.Min(deep, (1 - MathF.Pow(g, 1 / n)) * MathF.Min(a, t));
    }

    /// <summary>Share of the way from the nut to the bridge (0 at the nut, 1 at the bridge).</summary>
    private float Share(float along) => Math.Clamp(along / Frets.Bridge, -0.05f, 1f);

    /// <summary>The space between two strings <paramref name="along"/> the neck.</summary>
    public float Gap(float along)
    {
        var u = Share(along);
        return nutGap * (shape.NutGapMm + (shape.BridgeGapMm - shape.NutGapMm) * u) / shape.NutGapMm;
    }

    /// <summary>The height of row <paramref name="row"/> (0 = the bottom row) <paramref name="along"/> the neck.</summary>
    public float RowY(float row, float along) => baseY + row * Gap(along);

    /// <summary>Where the board's curve puts a point at height <paramref name="y"/> <paramref name="along"/> the neck in
    /// depth: the outer strings stay at 0, so the now line stays where the strings meet the camera's eye, and the
    /// middle lies behind them (in front of them when the neck faces the player: the mirror image).</summary>
    public float ArchZ(float y, float along)
    {
        var u = Share(along);
        var radius = shape.NutRadiusMm + (shape.BridgeRadiusMm - shape.NutRadiusMm) * u;
        if (!float.IsFinite(radius) || strings < 2) return 0;
        var middle = RowY((strings - 1) / 2f, along);
        var mmPerUnit = shape.NutGapMm / nutGap;
        var v = MathF.Min(MathF.Abs(y - middle) * mmPerUnit, radius);
        var sag = (radius - MathF.Sqrt(radius * radius - v * v)) / mmPerUnit * shape.ArchScale;
        var edge = MathF.Min(MathF.Abs(RowY(0, along) - middle) * mmPerUnit, radius);
        return Face * (sag - (radius - MathF.Sqrt(radius * radius - edge * edge)) / mmPerUnit * shape.ArchScale);
    }
}

/// <summary>
/// A finger pressing a string down <paramref name="Along"/> the neck (from the nut), by <paramref name="Amount"/>
/// (0: not at all, 1: onto the board). The string then runs from the nut over the crown of the wire behind the finger,
/// down to the board at the finger, up onto the crown of the wire in front of it (where it sounds from), and from
/// there straight to the bridge.
/// </summary>
internal readonly record struct StringPress(float Along, float Amount)
{
    /// <summary>The wires behind the finger (the nut: 0) and in front of it, along the neck.</summary>
    public float Behind(in FretScale frets) => frets.Wire(MathF.Max(0, MathF.Ceiling(frets.FretAt(Along)) - 1));
    public float Ahead(in FretScale frets) => frets.Wire(MathF.Max(1, MathF.Ceiling(frets.FretAt(Along))));

    /// <summary>How far toward the board string <paramref name="s"/> of <paramref name="count"/> is pressed at
    /// <paramref name="at"/> on <paramref name="neck"/>.</summary>
    public float Depth(in NeckGeometry neck, float at, int s, int count)
    {
        var frets = neck.Frets;
        if (Amount <= 0 || at <= 0 || at >= frets.Bridge) return 0;
        float behind = Behind(frets), ahead = Ahead(frets);
        var onBehind = behind > 0 ? neck.CrownDepth(s, count, behind) : 0;
        var onBoard = neck.BoardDepth(s, count, Along);
        var onAhead = neck.CrownDepth(s, count, ahead);
        float depth;
        if (at <= behind) depth = onBehind * at / behind;
        else if (at <= Along) depth = float.Lerp(onBehind, onBoard, (at - behind) / MathF.Max(1e-5f, Along - behind));
        else if (at <= ahead) depth = float.Lerp(onBoard, onAhead, (at - Along) / MathF.Max(1e-5f, ahead - Along));
        else depth = onAhead * (frets.Bridge - at) / (frets.Bridge - ahead);
        return depth * Amount;
    }
}
