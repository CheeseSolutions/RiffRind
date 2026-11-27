namespace Fretbuzz.Views;

/// <summary>
/// The shape of the highway's neck, in a real guitar's measures: the space between two strings at the nut and at the
/// bridge (strings fan out toward the bridge), and the fretboard's radius at the nut and at the bridge (the same on a
/// single radius, flatter toward the bridge on a compound one; <see cref="float.PositiveInfinity"/>: flat). The
/// highway maps them onto its own neck (<see cref="NeckGeometry"/>). Presets for players to choose from come later.
/// </summary>
public sealed record NeckShape(string Name, float NutGapMm, float BridgeGapMm, float NutRadiusMm, float BridgeRadiusMm)
{
    /// <summary>A Les Paul: 43 mm nut (about 35 mm from E to E), a Tune-o-matic's 10.4 mm at the bridge, 12" radius.</summary>
    public static NeckShape LesPaul { get; } = new("Les Paul", 7.0f, 10.4f, 304.8f, 304.8f);

    /// <summary>The highway before necks had a shape: parallel strings on a flat board.</summary>
    public static NeckShape Flat { get; } = new("Flat", 7.0f, 7.0f, float.PositiveInfinity, float.PositiveInfinity);
}

/// <summary>
/// Where a <see cref="NeckShape"/> puts the strings on the highway. Along the neck: the distance from the nut in
/// <see cref="FretScale"/> units, mapped to the real neck by its share of the way to the bridge. The string gap at the
/// nut is the highway's own (<see cref="Gap"/> grows from there); the lowest row stays where it is above the floor, so
/// the strings fan upward. The radius puts the middle strings behind the outer ones (z; or in front of them, with
/// <c>middleForward</c>), exaggerated
/// <see cref="ArchScale"/> times: a real 12" board drops its outer strings half a millimetre.
/// </summary>
internal readonly struct NeckGeometry(NeckShape shape, float nutGap, float baseY, int strings, bool middleForward = false)
{
    /// <summary>How much deeper than a real one the board's curve is drawn, so it shows.</summary>
    public const float ArchScale = 4f;

    /// <summary>Share of the way from the nut to the bridge (0 at the nut, 1 at the bridge).</summary>
    private static float Share(float along) => Math.Clamp(along / FretScale.Bridge, -0.05f, 1f);

    /// <summary>The space between two strings <paramref name="along"/> the neck.</summary>
    public float Gap(float along)
    {
        var u = Share(along);
        return nutGap * (shape.NutGapMm + (shape.BridgeGapMm - shape.NutGapMm) * u) / shape.NutGapMm;
    }

    /// <summary>The height of row <paramref name="row"/> (0 = the bottom row) <paramref name="along"/> the neck.</summary>
    public float RowY(float row, float along) => baseY + row * Gap(along);

    /// <summary>Where the board's curve puts a point at height <paramref name="y"/> <paramref name="along"/> the neck in
    /// depth: the outer strings stay at 0 and the middle lies behind them (or, middle forward, the middle stays at 0 and
    /// the edges lie behind it), so the now line stays where the strings meet the camera's eye.</summary>
    public float ArchZ(float y, float along)
    {
        var u = Share(along);
        var radius = shape.NutRadiusMm + (shape.BridgeRadiusMm - shape.NutRadiusMm) * u;
        if (!float.IsFinite(radius) || strings < 2) return 0;
        var middle = RowY((strings - 1) / 2f, along);
        var mmPerUnit = shape.NutGapMm / nutGap;
        var v = MathF.Min(MathF.Abs(y - middle) * mmPerUnit, radius);
        var sag = (radius - MathF.Sqrt(radius * radius - v * v)) / mmPerUnit * ArchScale;
        if (middleForward) return -sag;
        // Edges forward: the middle as far back as the outer strings are in the other curve.
        var edge = MathF.Min(MathF.Abs(RowY(0, along) - middle) * mmPerUnit, radius);
        return sag - (radius - MathF.Sqrt(radius * radius - edge * edge)) / mmPerUnit * ArchScale;
    }
}
