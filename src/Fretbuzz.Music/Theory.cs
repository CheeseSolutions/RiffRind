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
    /// kind adds ("V7", "ii", "vii°", "♭VII", "I5"). Degrees outside the scale get ♭ or ♯; in minor the raised seventh
    /// of a diminished chord is the plain "vii°" of harmonic minor. A slash chord's bass is left out.
    /// </summary>
    public string Numeral(ChordSymbol chord, bool signs = true)
    {
        var interval = ((chord.Root - Tonic) % 12 + 12) % 12;
        var (degree, shift) = (Minor ? MinorDegrees : MajorDegrees)[interval];
        var quality = chord.Quality;
        // Without a third (power chords, sus) the numeral takes the case of the key's own chord on that degree:
        // E5 in E minor is i5, G5 is III5; off the scale it is major, as borrowed chords mostly are (♭VII5).
        var minor = quality.HasThird ? quality.IsMinor : shift == 0 && (Minor ? MinorTriads : MajorTriads)[degree];
        if (interval == 6 && minor) (degree, shift) = (3, 1);                // ♯iv°, not ♭v°
        if (Minor && interval == 11 && quality.Suffix is "dim" or "dim7" or "m7b5") shift = 0;
        var accidental = shift switch { < 0 => signs ? "♭" : "b", > 0 => signs ? "♯" : "#", _ => "" };
        return accidental + (minor ? Lower : Upper)[degree] + quality.NumeralSuffix;
    }

    /// <summary>The key with the same notes and the other mode (A minor for C major).</summary>
    public MusicalKey Relative => Minor ? new MusicalKey((Tonic + 3) % 12, false) : new MusicalKey((Tonic + 9) % 12, true);
}

/// <summary>Names a chord from the notes that sound in it: the chart's frets are exact, so nothing is guessed.</summary>
public static class ChordNamer
{
    /// <summary>
    /// The chord that <paramref name="midis"/> (MIDI notes, any order) spell, or null when they are fewer than two
    /// pitch classes or no known kind holds them. Every sounding note must belong to the chord and every note of the
    /// chord must sound, except the fifth of a chord of four or more. A chord on its lowest note wins over a slash
    /// chord (C6, not Am7/C), then the plainer kind, then the one with its fifth.
    /// </summary>
    public static ChordSymbol? FromPitches(ReadOnlySpan<int> midis)
    {
        var mask = 0;
        var lowest = int.MaxValue;
        foreach (var m in midis)
        {
            mask |= 1 << (m % 12 + 12) % 12;
            lowest = Math.Min(lowest, m);
        }
        if (System.Numerics.BitOperations.PopCount((uint)mask) < 2) return null;
        var bass = (lowest % 12 + 12) % 12;

        (int Score, ChordSymbol Chord)? best = null;
        for (var root = 0; root < 12; root++)
        {
            if ((mask >> root & 1) == 0) continue; // a chord needs its root
            for (var q = 0; q < ChordQuality.All.Count; q++)
            {
                var quality = ChordQuality.All[q];
                var chordMask = 0;
                foreach (var t in quality.Tones) chordMask |= 1 << (root + t) % 12;
                if ((mask & ~chordMask) != 0) continue;
                var missing = chordMask & ~mask;
                var fifth = 1 << (root + 7) % 12;
                var withoutFifth = missing == fifth && quality.Tones.Length >= 4;
                if (missing != 0 && !withoutFifth) continue;
                var score = (root == bass ? 0 : 1000) + q * 2 + (withoutFifth ? 1 : 0);
                if (best is null || score < best.Value.Score) best = (score, new ChordSymbol(root, quality, bass));
            }
        }
        return best?.Chord;
    }

    /// <summary>Whether every note of <paramref name="midis"/> belongs to <paramref name="chord"/> (a chart's own name fits its frets).</summary>
    public static bool Fits(ChordSymbol chord, ReadOnlySpan<int> midis)
    {
        foreach (var m in midis)
            if (!chord.Has(m)) return false;
        return midis.Length > 0;
    }
}

/// <summary>
/// Finds the key that a set of notes is in: how long each pitch class sounds, compared (correlation) with the
/// Krumhansl–Kessler key profiles of all 24 keys.
/// </summary>
public static class KeyFinder
{
    private static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    /// <summary>How well <paramref name="weights"/> (12 pitch classes, from C) fit <paramref name="key"/>: −1 to 1.</summary>
    public static double Fit(ReadOnlySpan<double> weights, MusicalKey key)
    {
        var profile = key.Minor ? MinorProfile : MajorProfile;
        double meanW = 0, meanP = 0;
        for (var i = 0; i < 12; i++) { meanW += weights[i]; meanP += profile[i]; }
        meanW /= 12;
        meanP /= 12;
        double cross = 0, ww = 0, pp = 0;
        for (var i = 0; i < 12; i++)
        {
            var w = weights[(i + key.Tonic) % 12] - meanW;
            var p = profile[i] - meanP;
            cross += w * p;
            ww += w * w;
            pp += p * p;
        }
        return ww <= 0 ? 0 : cross / Math.Sqrt(ww * pp);
    }

    /// <summary>The best fitting key and its fit; null when nothing sounds.</summary>
    public static (MusicalKey Key, double Fit)? Best(ReadOnlySpan<double> weights)
    {
        (MusicalKey, double)? best = null;
        for (var tonic = 0; tonic < 12; tonic++)
            foreach (var minor in (ReadOnlySpan<bool>)[false, true])
            {
                var key = new MusicalKey(tonic, minor);
                var fit = Fit(weights, key);
                if (best is null || fit > best.Value.Item2) best = (key, fit);
            }
        return best is { Item2: > 0 } ? best : null;
    }
}

/// <summary>A scale by its notes as semitones above the root; <see cref="Name"/> follows the root ("minor pentatonic").</summary>
public sealed record Scale(string Name, int[] Intervals)
{
    /// <summary>The scales a passage is named by, fewest notes first.</summary>
    public static readonly IReadOnlyList<Scale> All =
    [
        new("minor pentatonic", [0, 3, 5, 7, 10]), new("major pentatonic", [0, 2, 4, 7, 9]),
        new("blues", [0, 3, 5, 6, 7, 10]), new("major blues", [0, 2, 3, 4, 7, 9]),
        new("natural minor", [0, 2, 3, 5, 7, 8, 10]), new("major", [0, 2, 4, 5, 7, 9, 11]),
        new("dorian", [0, 2, 3, 5, 7, 9, 10]), new("mixolydian", [0, 2, 4, 5, 7, 9, 10]),
        new("harmonic minor", [0, 2, 3, 5, 7, 8, 11]), new("phrygian", [0, 1, 3, 5, 7, 8, 10]),
        new("lydian", [0, 2, 4, 6, 7, 9, 11]),
    ];

    /// <summary>Whether the scale has a minor third (and so suits a minor key).</summary>
    public bool IsMinor => Array.IndexOf(Intervals, 3) >= 0 && Array.IndexOf(Intervals, 4) < 0;

    public bool Has(int interval) => Array.IndexOf(Intervals, (interval % 12 + 12) % 12) >= 0;
}

/// <summary>
/// Names the scale a single-note passage (a riff, a solo) comes from: the scale with the fewest notes that holds what
/// is played, rooted on the key's tonic when it can be. A note or two outside it (a passing note, the ♭5 of a blues
/// lick) is allowed up to a tenth of the passage, at a price.
/// </summary>
public static class ScaleFinder
{
    private const double MaxOutside = 0.1;

    /// <summary>
    /// The best scale for <paramref name="weights"/> (12 pitch classes from C, e.g. seconds each sounds) in
    /// <paramref name="key"/> (null: any root); null when it is too few notes or no scale holds them.
    /// </summary>
    public static (int Root, Scale Scale)? Best(ReadOnlySpan<double> weights, MusicalKey? key)
    {
        double total = 0;
        var distinct = 0;
        for (var pc = 0; pc < 12; pc++)
        {
            total += weights[pc];
            if (weights[pc] > 0) distinct++;
        }
        if (distinct < 4 || total <= 0) return null;

        (double Cost, int Root, Scale Scale)? best = null;
        for (var root = 0; root < 12; root++)
        {
            if (weights[root] <= 0) continue; // a scale's root is played
            foreach (var scale in Scale.All)
            {
                double outside = 0;
                for (var pc = 0; pc < 12; pc++)
                    if (weights[pc] > 0 && !scale.Has(pc - root)) outside += weights[pc];
                outside /= total;
                if (outside > MaxOutside) continue;
                var cost = scale.Intervals.Length + 40 * outside;
                if (key is { } k)
                {
                    if (root != k.Tonic) cost += 3;
                    if (scale.IsMinor != k.Minor) cost += 0.5;
                }
                if (best is null || cost < best.Value.Cost) best = (cost, root, scale);
            }
        }
        return best is { } b ? (b.Root, b.Scale) : null;
    }
}
