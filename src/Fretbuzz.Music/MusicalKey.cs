namespace Fretbuzz.Music;

/// <summary>
/// A key: a tonic (pitch class, 0 = C) and major or minor. Spells notes the way its key signature does (flats in
/// F, B♭, E♭ major and D, G, C minor) and names chords by their degree (Roman numerals).
/// </summary>
public readonly record struct MusicalKey(int Tonic, bool Minor)
{
    // Tonics whose key signature has flats: D♭ E♭ F A♭ B♭ major; C D E♭ F G B♭ minor.
    private const int FlatMajors = 1 << 1 | 1 << 3 | 1 << 5 | 1 << 8 | 1 << 10;
    private const int FlatMinors = 1 << 0 | 1 << 2 | 1 << 3 | 1 << 5 | 1 << 7 | 1 << 10;

    private static readonly string[] Upper = ["I", "II", "III", "IV", "V", "VI", "VII"];
    private static readonly string[] Lower = ["i", "ii", "iii", "iv", "v", "vi", "vii"];

    // Per semitone above the tonic: the scale degree (0-based) and its accidental against the major or natural minor scale.
    private static readonly (int Degree, int Shift)[] MajorDegrees =
        [(0, 0), (1, -1), (1, 0), (2, -1), (2, 0), (3, 0), (4, -1), (4, 0), (5, -1), (5, 0), (6, -1), (6, 0)];
    private static readonly (int Degree, int Shift)[] MinorDegrees =
        [(0, 0), (1, -1), (1, 0), (2, 0), (2, 1), (3, 0), (4, -1), (4, 0), (5, 0), (5, 1), (6, 0), (6, 1)];

    // Whether the scale's own triad on each degree is minor (or diminished): ii iii vi vii° in major, i ii° iv v in minor.
    private static readonly bool[] MajorTriads = [false, true, true, false, false, true, true];
    private static readonly bool[] MinorTriads = [true, true, false, true, true, false, false];

    public bool PrefersFlats => ((Minor ? FlatMinors : FlatMajors) >> Tonic & 1) != 0;

    /// <summary>"G major", "E♭ minor".</summary>
    public string Name(bool signs = true) => Notes.PitchClass(Tonic, PrefersFlats, signs) + (Minor ? " minor" : " major");

    /// <summary>
    /// The chord's degree in this key: upper case for a major third, lower case for a minor one (without a third: the case of the key's own chord there), then what the
    /// kind adds ("V7", "ii", "vii°", "♭VII", "I5"). Degrees outside the scale get ♭ or ♯; in minor a diminished
    /// chord on the seventh counts from the raised seventh (harmonic minor's "vii°"; on the plain seventh "♭vii°").
    /// <see cref="Harmony.FromNumeral"/> reads it back. A slash chord's bass is left out.
    /// </summary>
    public string Numeral(ChordSymbol chord, bool signs = true)
    {
        var quality = chord.Quality;
        var (degree, shift, minor) = DegreeOf(chord.Root, quality);
        if (degree == 6 && RaisedSeventh(this, quality)) shift--;          // vii° counts from the raised seventh
        var accidental = shift switch { < 0 => signs ? "♭" : "b", > 0 => signs ? "♯" : "#", _ => "" };
        return accidental + (minor ? Lower : Upper)[degree] + quality.NumeralSuffix;
    }

    /// <summary>
    /// Which degree of the key (0–6) <paramref name="pitchClass"/> is, and its accidental against the key's scale
    /// (−1 lowered, +1 raised): what a numeral writes and what a spelling follows (<see cref="Harmony.Spell"/>).
    /// With a chord's <paramref name="quality"/>: whether its numeral is lower case, and a minor chord a tritone up is
    /// the raised fourth's (♯iv°), not the lowered fifth's.
    /// </summary>
    internal (int Degree, int Shift, bool Minor) DegreeOf(int pitchClass, ChordQuality? quality = null)
    {
        var interval = ((pitchClass - Tonic) % 12 + 12) % 12;
        var (degree, shift) = (Minor ? MinorDegrees : MajorDegrees)[interval];
        // Without a third (power chords, sus) the numeral takes the case of the key's own chord on that degree:
        // E5 in E minor is i5, G5 is III5; off the scale it is major, as borrowed chords mostly are (♭VII5).
        var minor = quality is null ? false : quality.HasThird ? quality.IsMinor : shift == 0 && (Minor ? MinorTriads : MajorTriads)[degree];
        if (interval == 6 && minor) (degree, shift) = (3, 1);                // ♯iv°, not ♭v°
        return (degree, shift, minor);
    }

    /// <summary>
    /// Whether a chord of <paramref name="quality"/> on the seventh degree of <paramref name="key"/> is the raised
    /// seventh's without an accidental: in minor, the diminished chords of the leading tone (harmonic minor's vii°).
    /// </summary>
    internal static bool RaisedSeventh(MusicalKey key, ChordQuality quality) => key.Minor && quality.Suffix is "dim" or "dim7" or "m7b5";

    /// <summary>The key with the same notes and the other mode (A minor for C major).</summary>
    /// <summary>Its name. (The record's own listing of members would go from <see cref="Relative"/> to its relative and back without end.)</summary>
    public override string ToString() => Name();

    public MusicalKey Relative => Minor ? new MusicalKey((Tonic + 3) % 12, false) : new MusicalKey((Tonic + 9) % 12, true);
}
