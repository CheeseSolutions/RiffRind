namespace Fretbuzz.Views.Guitar;

/// <summary>
/// Where the frets lie on the highway's neck, like on a guitar: wide spaces low on the neck, narrower ones higher up.
/// A real neck's spaces shrink by 2^(−1/12) per fret (the 12th fret's space is half the 1st's, the 24th's a quarter);
/// the highway shrinks them by <see cref="Taper"/> of that. Positions are continuous in the fret (0 = nut, n = the
/// n-th fret wire, fractions in between), so a slide drawn in frets speeds up along the neck as a real one does.
/// Distances are world units, not mirrored. Part of a neck's shape (<see cref="NeckShape.FretWidening"/>,
/// <see cref="NeckGeometry.Frets"/>): a real neck's spacing, the classic wide one, or between.
/// </summary>
internal readonly struct FretScale
{
    /// <summary>The classic highway (<see cref="NeckShape.FretWidening"/> 1): the first fret's space in world units
    /// and how much of a real neck's narrowing is kept (the 24th fret's space still about 0.35 of the 1st's), so
    /// high notes stay readable.</summary>
    public const float ClassicFirst = 1.3f, ClassicTaper = 0.8f;

    /// <summary>How much of a real neck's narrowing the highway keeps (1 = a real neck, 0 = equal spaces).</summary>
    public float Taper { get; }
    /// <summary>The width of the first fret's space.</summary>
    public float First { get; }
    /// <summary>The width of the first fret's space on the real neck, in the highway's units (a string gap at the nut
    /// is the real neck's): what <see cref="First"/> is without widening.</summary>
    public float RealFirst { get; }
    private readonly float _ratio, _sum;

    public FretScale(float first, float taper, float realFirst)
    {
        (First, Taper, RealFirst) = (first, taper, realFirst);
        _ratio = MathF.Pow(2, -taper / 12);
        _sum = first / (1 - _ratio);
    }

    /// <summary>The classic highway's frets on a guitar's neck (a 648 mm scale, 7 mm between strings at the nut).</summary>
    public static FretScale Classic { get; } = Of(648, 0.2f / 7f, 1);

    /// <summary>
    /// The frets of a neck of <paramref name="scaleLengthMm"/> drawn at <paramref name="unitsPerMm"/>:
    /// <paramref name="widening"/> 0 spaces them as the real neck's are, 1 as the classic highway's, wider and
    /// narrowing less; between the two in between.
    /// </summary>
    public static FretScale Of(float scaleLengthMm, float unitsPerMm, float widening)
    {
        var real = scaleLengthMm * (1 - MathF.Pow(2, -1f / 12)) * unitsPerMm;
        return new(float.Lerp(real, ClassicFirst, widening), float.Lerp(1, ClassicTaper, widening), real);
    }

    /// <summary>The distance from the nut to the bridge: where the wires would end (a real neck's spaces add up to the scale length).</summary>
    public float Bridge => _sum;

    /// <summary>The distance from the nut to fret wire <paramref name="fret"/> (fractions allowed; below 0 continues past the nut).</summary>
    /// <remarks>The neck's own rule, as the fingering is planned with it (<see cref="Music.Guitar.HandReach.Wire(double, double)"/>),
    /// with each fret counting <see cref="Taper"/> of one; kept in floats here (a test holds the two together).</remarks>
    public float Wire(float fret) => _sum * (1 - MathF.Pow(_ratio, fret));

    /// <summary>The fret at <paramref name="along"/> the neck from the nut (the inverse of <see cref="Wire"/>): 6.5 is
    /// halfway through the seventh fret's space in frets.</summary>
    public float FretAt(float along) => MathF.Log(MathF.Max(1e-6f, 1 - along / _sum)) / MathF.Log(_ratio);

    /// <summary>The middle of fret <paramref name="fret"/>'s space (between wires fret − 1 and fret).</summary>
    public float Middle(float fret) => (Wire(fret - 1) + Wire(fret)) / 2;

    /// <summary>The width of fret <paramref name="fret"/>'s space.</summary>
    public float Width(float fret) => Wire(fret) - Wire(fret - 1);

    /// <summary>How many times wider fret <paramref name="fret"/>'s space is than the real neck's (1 without widening).</summary>
    public float Widened(float fret) => Width(fret) / (RealFirst * MathF.Pow(2, -(fret - 1) / 12));
}
