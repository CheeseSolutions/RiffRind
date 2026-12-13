
namespace RiffRind.Analysis.Detection;

/// <summary>What verification measured for one expected note (S4's features).</summary>
/// <param name="Onset">Seconds from the expected onset to the nearest detected onset (signed; large when none).</param>
/// <param name="Salience">Harmonic salience of the expected pitch after the onset.</param>
/// <param name="Neighbor">The strongest unexpected pitch within ±2 semitones.</param>
/// <param name="Before">The expected pitch's salience just before the onset.</param>
/// <param name="Strike">The biggest jump of the pitch's partial energy around the onset.</param>
/// <param name="Level">dB of the signal after the onset over the input's noise floor (+∞ when not measured).</param>
/// <param name="Relative">dB of the pitch's strongest low partial under the strongest peak of the spectrum (0 = it is the loudest thing sounding).</param>
/// <param name="Sub">How far the pitch's own partials stand out over those of a lower note it could be an overtone of (the octave, twelfth or two octaves below, unless expected too); large when no lower note sounds.</param>
/// <param name="SubRise">How much <paramref name="Sub"/> rose from just before the onset: the pitch was struck over a lower note that already rang.</param>
/// <param name="Fresh">dB the pitch's partials rose at the attack, against the most any other sounding pitch rose (0 = as much; very negative: it only rang on while something else was struck); large when nothing else sounds.</param>
/// <param name="Rise">dB the pitch's own partials rose from just before the attack to after it (the second biggest rise of its first eight); +∞ when none sounds.</param>
/// <param name="Super">How much the pitch's partials that a higher note lacks stand out over those it shares with it (every 2nd, 3rd or 4th partial: the octave or fifth above and the like; the least of the three); very negative when only the higher note sounds.</param>
public readonly record struct NoteFeatures(double Onset, double Salience, double Neighbor, double Before, double Strike, double Level = double.PositiveInfinity,
    double Relative = 0, double Sub = double.PositiveInfinity, double SubRise = double.PositiveInfinity, double Fresh = double.PositiveInfinity, double Super = double.PositiveInfinity, double Rise = double.PositiveInfinity);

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

    /// <summary>
    /// The pitch's strongest low partial may be this many dB under the loudest thing sounding. A different note
    /// altogether has nothing but leakage and sympathetic strings where the expected one has its partials.
    /// </summary>
    public double Relative { get; init; } = -99;
    /// <summary>
    /// The pitch's partials stand out this much over those of a lower note it could be an overtone of
    /// (<see cref="NoteFeatures.Sub"/>), or stood out by <see cref="SubRise"/> more than just before (it was struck
    /// over a lower string that already rang). Without it a ringing low string passes for its octave and twelfth.
    /// </summary>
    public double Sub { get; init; } = -99;
    /// <inheritdoc cref="Sub"/>
    public double SubRise { get; init; } = 99;
    /// <summary>
    /// The pitch's partials rose at the attack at most this many dB less than another sounding pitch's
    /// (<see cref="NoteFeatures.Fresh"/>). Without it a note still ringing from before passes when any other string
    /// is struck: a skipped note of an arpeggio.
    /// </summary>
    public double Fresh { get; init; } = -999;
    /// <summary>
    /// The pitch's partials that a higher note lacks stand out at least this much over those it shares with it
    /// (<see cref="NoteFeatures.Super"/>). Without it the octave above passes for the note (its partials are the
    /// note's even ones), and the fifth or fourth above often does.
    /// </summary>
    public double Super { get; init; } = -99;
    /// <summary>
    /// The pitch's own partials rose at least this many dB at the attack (<see cref="NoteFeatures.Rise"/>). Without
    /// it a note still ringing passes for a new one at any small attack nearby (fret noise, a brushed string).
    /// </summary>
    public double PartialRise { get; init; } = -99;
    /// <summary>dB over the input's noise floor the signal must have after the attack.</summary>
    public double Level { get; init; } = MinLevel;

    public bool Accept(in NoteFeatures f) =>
        (Untimed || f.Onset >= -Early && f.Onset <= Late || f.Salience - f.Before >= Rise || f.Strike >= Strike)
        && f.Strike >= MinStrike && f.Salience - f.Before >= MinRise && f.Salience >= Absolute && f.Salience - f.Neighbor >= Margin
        && f.Relative >= Relative && (f.Sub >= Sub || f.SubRise >= SubRise) && f.Fresh >= Fresh && f.Super >= Super && f.Rise >= PartialRise
        && f.Level >= Level;

    /// <summary>
    /// The rules for a note played on purpose (<see cref="ExpectedGroup.Deliberate"/>, practice waiting for it):
    /// these, but loud enough to be meant (<see cref="DeliberateLevel"/>), not a note an octave, fifth or fourth
    /// above (<see cref="Super"/> −2) and standing out over the octave below (<see cref="Sub"/> 0.5, or struck over
    /// it: <see cref="SubRise"/> 2). Measured on single notes (2026-11-25, `IntervalStudy`): playing the octave above
    /// passed 78 % (GuitarSet) / 88 % (synthesized) under the normal rules, now under 1 %; the fifth above 13 % → 1 %,
    /// the octave below 12 → 4 % / 21 → 10 %; true notes 0.4-1.5 points fewer.
    /// </summary>
    /// <param name="partialRise">The <see cref="PartialRise"/> to ask for: 3 dB for a single note, less for a
    /// strummed dyad or chord, whose strings rise less when strummed again while they ring.</param>
    public Thresholds Deliberately(double partialRise = 3) => this with
    {
        Level = Math.Max(Level, DeliberateLevel),
        Super = Math.Max(Super, -2),
        Sub = Math.Max(Sub, 0.5),
        SubRise = Math.Max(SubRise, 2),
        PartialRise = Math.Max(PartialRise, partialRise),
    };

    public const double MinLevel = 6;
    /// <summary>
    /// For a note played on purpose (<see cref="ExpectedGroup.Deliberate"/>): the user's played notes in the technique
    /// tour takes are around 55 dB over the noise floor, the quietest tenth of them near 30 (`RiffRind.Takes --levels`).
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

    /// <summary>For notes played on purpose (<see cref="Thresholds.Deliberately"/>): at least the normal rules.</summary>
    public DetectionPreset Deliberate => ReferenceEquals(this, Strict) ? StrictDeliberate : NormalDeliberate;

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

    // Lenient's attack (2026-11-20): Rise was -0.3 and Strike 0.5-1, which a note ringing on passed ("re-strikes are
    // not checked"): with them a note that wasn't struck was rejected 23-37 % of the time, now 76-86 %.
    // Fresh (2026-11-22, `tools/spikes/S4.Detection --study`, the "rings" check): before it a note still ringing from the
    // groups before was accepted at the next attack half the time under every preset (the user's arpeggio: skipped
    // notes passed). Lenient single notes: rings rejected 49 → 70 %, other notes 85 → 90 %, true notes 90.4 → 86.4 %.
    // Relative / Sub / SubRise (2026-11-20, `tools/spikes/S4.Detection --study`): before them a different note altogether
    // was rejected 12-24 % of the time under the lenient rules and an overtone of the played note 4-11 %.
    public static readonly DetectionPreset Lenient = new(
        new Thresholds(Early: 0.06, Late: 0.09, Absolute: -0.2, Margin: -1.7, Rise: 0.5, MinRise: Any, Strike: 2, MinStrike: Any) { Relative = -30, Sub = 0, SubRise = 1, Fresh = -25 },
        new Thresholds(Early: 0.04, Late: 0.04, Absolute: 0, Margin: -1.6, Rise: 0.5, MinRise: Any, Strike: 2, MinStrike: 0.25) { Relative = -30, Sub = 0, SubRise = 1, Fresh = -30 },
        new Thresholds(Early: 0.04, Late: 0.06, Absolute: 0, Margin: -1.6, Rise: 0.5, MinRise: Any, Strike: 2, MinStrike: Any) { Relative = -30, Sub = 0, SubRise = 1, Fresh = -25 },
        HoldOf(0.3, -0.15));

    public static readonly DetectionPreset Normal = new(
        new Thresholds(Early: 0.06, Late: 0.09, Absolute: 0.9, Margin: -1.55, Rise: 0.5, MinRise: Any, Strike: 2, MinStrike: 0.25) { Relative = -30, Sub = 0.25, SubRise = 1, Fresh = -20 },
        new Thresholds(Early: 0.04, Late: 0.09, Absolute: 0.3, Margin: -1.15, Rise: 0.5, MinRise: Any, Strike: 2, MinStrike: 0.25) { Relative = -30, Sub = 0, SubRise = 1, Fresh = -25 },
        new Thresholds(Early: 0.06, Late: 0.09, Absolute: 0, Margin: -0.9, Rise: 0.5, MinRise: Any, Strike: Off, MinStrike: Any) { Relative = -30, Sub = 0, SubRise = 1, Fresh = -20 },
        HoldOf(0.5, 0));

    public static readonly DetectionPreset Strict = new(
        new Thresholds(Early: 0.02, Late: 0.02, Absolute: 1.95, Margin: 0.2, Rise: 0.55, MinRise: Any, Strike: 5.25, MinStrike: Any) { Relative = -30, Sub = 0.5, SubRise = 1, Fresh = -15 },
        new Thresholds(Early: 0.03, Late: 0.04, Absolute: 1.5, Margin: 0.125, Rise: Off, MinRise: Any, Strike: 2.25, MinStrike: 0.25) { Relative = -30, Sub = 0.25, SubRise = 1, Fresh = -20 },
        new Thresholds(Early: 0.04, Late: 0.02, Absolute: 0.6, Margin: 0.075, Rise: Off, MinRise: Any, Strike: Off, MinStrike: Any) { Relative = -30, Sub = 0.25, SubRise = 1, Fresh = -15 },
        HoldOf(0.8, 0.15));

    // Declared after the presets they are made from (static fields initialize in order).
    private static readonly DetectionPreset NormalDeliberate = Deliberately(Normal), StrictDeliberate = Deliberately(Strict);
    private static DetectionPreset Deliberately(DetectionPreset p) => new(p.Single.Deliberately(), p.Dyad.Deliberately(-1), p.Chord.Deliberately(-1), p.Hold);
}
