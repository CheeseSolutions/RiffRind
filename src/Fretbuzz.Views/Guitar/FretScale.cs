namespace Fretbuzz.Views.Guitar;

/// <summary>
/// Where the frets lie on the highway's neck, like on a guitar: wide spaces low on the neck, narrower ones higher up.
/// A real neck's spaces shrink by 2^(−1/12) per fret (the 12th fret's space is half the 1st's, the 24th's a quarter);
/// the highway shrinks them by <see cref="Taper"/> of that (the 24th still about 0.35 of the 1st) so high notes stay
/// readable. Positions are continuous in the fret (0 = nut, n = the n-th fret wire, fractions in between), so a slide
/// drawn in frets speeds up along the neck as a real one does. Distances are world units, not mirrored.
/// </summary>
internal static class FretScale
{
    /// <summary>How much of a real neck's narrowing the highway keeps (1 = a real neck, 0 = equal spaces).</summary>
    public const float Taper = 0.8f;
    /// <summary>The width of the first fret's space.</summary>
    public const float First = 1.3f;
    private static readonly float Ratio = MathF.Pow(2, -Taper / 12);
    private static readonly float Sum = First / (1 - Ratio);

    /// <summary>The distance from the nut to the bridge: where the wires would end (a real neck's spaces add up to the scale length).</summary>
    public static float Bridge => Sum;

    /// <summary>The distance from the nut to fret wire <paramref name="fret"/> (fractions allowed; below 0 continues past the nut).</summary>
    public static float Wire(float fret) => Sum * (1 - MathF.Pow(Ratio, fret));

    /// <summary>The fret at <paramref name="along"/> the neck from the nut (the inverse of <see cref="Wire"/>): 6.5 is
    /// halfway through the seventh fret's space in frets.</summary>
    public static float FretAt(float along) => MathF.Log(MathF.Max(1e-6f, 1 - along / Sum)) / MathF.Log(Ratio);

    /// <summary>The middle of fret <paramref name="fret"/>'s space (between wires fret − 1 and fret).</summary>
    public static float Middle(float fret) => (Wire(fret - 1) + Wire(fret)) / 2;

    /// <summary>The width of fret <paramref name="fret"/>'s space.</summary>
    public static float Width(float fret) => Wire(fret) - Wire(fret - 1);
}
