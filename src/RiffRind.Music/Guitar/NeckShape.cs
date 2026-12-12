namespace RiffRind.Music.Guitar;

/// <summary>The shape of a neck's back, as guitar makers name it: a round C, a flatter D with fuller shoulders, a deep
/// U, a V with a ridge down the middle.</summary>
public enum NeckProfile { C, D, U, V }

/// <summary>
/// The shape of the highway's neck, in a real guitar's measures: the space between two strings at the nut and at the
/// bridge (strings fan out toward the bridge), the fretboard's radius at the nut and at the bridge (the same on a
/// single radius, flatter toward the bridge on a compound one; <see cref="float.PositiveInfinity"/>: flat), the neck's
/// thickness from the board to its back (where the ghost hand's thumb lies) and how many times deeper than a real one
/// the board's curve is drawn, so it shows (a real 12" board drops its outer strings half a millimetre). The highway
/// maps them onto its own neck (the view's <c>NeckGeometry</c>).
/// </summary>
public sealed record NeckShape(string Name, float NutGapMm, float BridgeGapMm, float NutRadiusMm, float BridgeRadiusMm,
    float ThicknessMm = 21f, float ArchScale = 4f)
{
    /// <summary>What settings call it; empty for a shape made by hand.</summary>
    public string Id { get; init; } = "";

    /// <summary>Nut to bridge in millimetres, on a guitar (Fender's 25.5" unless the neck has its own; a bass's 34"
    /// is 864): how far apart the frets are.</summary>
    public float ScaleLengthMm { get; init; } = (float)HandReach.GuitarScale;

    /// <summary>How the frets are spaced along the highway (the view's <c>FretScale</c>): 0 as on the real neck, 1 as
    /// on the classic highway (wider, and narrowing less up the neck).</summary>
    public float FretWidening { get; init; }

    /// <summary>The shape of the neck's back (not drawn: the ghost hand's thumb rests on it and its palm stays out of
    /// it), and how much thicker the neck is at the 12th fret than at the 1st, where <see cref="ThicknessMm"/> is
    /// measured (necks grow about 2 mm).</summary>
    public NeckProfile Profile { get; init; } = NeckProfile.C;
    public float ThickerAtTwelfthMm { get; init; } = 2f;

    /// <summary>The fret where the neck meets the body's heel on most electric guitars (16th on a Les Paul, 17th on a
    /// Stratocaster): from here on the thumb stays behind. [EST for the hand: a little before.]</summary>
    public const int Heel = 15;

    private const float Inch = 25.4f;

    /// <summary>A Les Paul: 43 mm nut (about 35 mm from E to E), a Tune-o-matic's 10.4 mm at the bridge, 12" radius,
    /// Gibson's shorter 24.75" scale.</summary>
    public static NeckShape LesPaul { get; } = new("Les Paul (12\")", 7.0f, 10.4f, 12 * Inch, 12 * Inch, 22f) { Id = "lespaul", ThickerAtTwelfthMm = 3f, ScaleLengthMm = (float)HandReach.GibsonScale };

    /// <summary>A Stratocaster: 42 mm nut, 10.5 mm saddles, the round 9.5" board, a slimmer neck.</summary>
    public static NeckShape Strat { get; } = new("Stratocaster (9.5\")", 7.0f, 10.5f, 9.5f * Inch, 9.5f * Inch, 21f) { Id = "strat" };

    /// <summary>A modern flat, thin neck: 16" radius.</summary>
    public static NeckShape Modern { get; } = new("Modern (16\")", 7.1f, 10.5f, 16 * Inch, 16 * Inch, 19f) { Id = "modern", Profile = NeckProfile.D, ThickerAtTwelfthMm = 1.5f };

    /// <summary>A compound radius: round for chords at the nut (10"), flat for bends up the neck (16").</summary>
    public static NeckShape Compound { get; } = new("Compound (10\"-16\")", 7.0f, 10.5f, 10 * Inch, 16 * Inch, 20f) { Id = "compound" };

    /// <summary>A classical guitar: a wide, flat board on a thick neck, a 650 mm scale.</summary>
    public static NeckShape Classical { get; } = new("Classical (flat)", 8.6f, 11.6f, float.PositiveInfinity, float.PositiveInfinity, 24f) { Id = "classical", Profile = NeckProfile.D, ThickerAtTwelfthMm = 1f, ScaleLengthMm = (float)HandReach.ClassicalScale };

    /// <summary>The highway before necks had a shape: parallel strings on a flat board.</summary>
    public static NeckShape Flat { get; } = new("Flat", 7.0f, 7.0f, float.PositiveInfinity, float.PositiveInfinity) { Id = "flat" };

    /// <summary>The necks a player chooses from; the first is the default.</summary>
    public static IReadOnlyList<NeckShape> Presets { get; } = [LesPaul, Strat, Modern, Compound, Classical, Flat];
}
