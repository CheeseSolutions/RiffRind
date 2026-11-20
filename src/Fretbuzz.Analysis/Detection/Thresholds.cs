
namespace Fretbuzz.Analysis.Detection;

/// <summary>What verification measured for one expected note (S4's features).</summary>
/// <param name="Onset">Seconds from the expected onset to the nearest detected onset (signed; large when none).</param>
/// <param name="Salience">Harmonic salience of the expected pitch after the onset.</param>
/// <param name="Neighbor">The strongest unexpected pitch within ±2 semitones.</param>
/// <param name="Before">The expected pitch's salience just before the onset.</param>
/// <param name="Strike">The biggest jump of the pitch's partial energy around the onset.</param>
/// <param name="Level">dB of the signal after the onset over the input's noise floor (+∞ when not measured).</param>
public readonly record struct NoteFeatures(double Onset, double Salience, double Neighbor, double Before, double Strike, double Level = double.PositiveInfinity);

/// <summary>
/// Accept a note when it was struck now (an onset within [-Early, Late], or its salience rose by Rise, or its
/// partials jumped by Strike; and at least MinRise / MinStrike) and its pitch is there (salience ≥ Absolute and
/// beating unexpected neighbours by Margin), and something is playing at all: <see cref="MinLevel"/> dB over the
/// input's noise floor (S4's data had no "nothing played" case; without it silence passes the lenient rules).
/// </summary>
public sealed record Thresholds(double Early, double Late, double Absolute, double Margin, double Rise, double MinRise, double Strike, double MinStrike)
{
    /// <summary>No attack to test (holds): only the pitch and level rules apply.</summary>
    public bool Untimed { get; init; }

    public bool Accept(in NoteFeatures f) =>
        (Untimed || f.Onset >= -Early && f.Onset <= Late || f.Salience - f.Before >= Rise || f.Strike >= Strike)
        && f.Strike >= MinStrike && f.Salience - f.Before >= MinRise && f.Salience >= Absolute && f.Salience - f.Neighbor >= Margin
        && f.Level >= MinLevel;

    public const double MinLevel = 6;
    /// <summary>
    /// For a note played on purpose (<see cref="ExpectedGroup.Deliberate"/>): the user's played notes in the technique
    /// tour takes are around 55 dB over the noise floor, the quietest tenth of them near 30 (`Fretbuzz.Takes --levels`).
    /// </summary>
    public const double DeliberateLevel = 25;
}

public enum Strictness { Lenient, Normal, Strict }

/// <summary>
/// Thresholds per group size, from S4 on GuitarSet (tuned on players 00–02, checked on 03–05; see
/// docs/spikes/S4-detection.md): lenient accepts ≥ 97 % of correct notes, normal ≥ 95 %, strict is the balanced one.
/// </summary>
public sealed record DetectionPreset(Thresholds Single, Thresholds Dyad, Thresholds Chord, Thresholds Hold)
{
    public Thresholds For(int notes) => notes <= 1 ? Single : notes == 2 ? Dyad : Chord;

    public static DetectionPreset Of(Strictness s) => s switch
    {
        Strictness.Strict => Strict,
        Strictness.Normal => Normal,
        _ => Lenient,
    };

    private const double Off = 99, Any = -99;

    // Holds (sustains, bends, slide ends, tied notes; stage 4): only salience and the margin over ±1–2 semitones count.
    // Provisional: set by hand on synthetic plucks until the user's recorded takes tune them.
    private static Thresholds HoldOf(double absolute, double margin) => new(Off, Off, absolute, margin, Any, Any, Any, Any) { Untimed = true };

    public static readonly DetectionPreset Lenient = new(
        new Thresholds(0.06, 0.09, -0.2, -1.7, -0.3, Any, 0.5, Any),
        new Thresholds(0.04, 0.04, 0, -1.6, -0.3, Any, 1, 0.25),
        new Thresholds(0.04, 0.06, 0, -1.6, -0.25, Any, Off, Any),
        HoldOf(0.3, -0.15));

    public static readonly DetectionPreset Normal = new(
        new Thresholds(0.06, 0.09, 0.9, -1.55, -0.2, Any, 1.25, 0.25),
        new Thresholds(0.04, 0.09, 0.3, -1.15, 0, Any, 1.25, 0.25),
        new Thresholds(0.06, 0.09, 0, -0.9, -0.2, Any, Off, Any),
        HoldOf(0.5, 0));

    public static readonly DetectionPreset Strict = new(
        new Thresholds(0.02, 0.02, 1.95, 0.2, 0.55, Any, 5.25, Any),
        new Thresholds(0.03, 0.04, 1.5, 0.125, Off, Any, 2.25, 0.25),
        new Thresholds(0.04, 0.02, 0.6, 0.075, Off, Any, Off, Any),
        HoldOf(0.8, 0.15));
}
