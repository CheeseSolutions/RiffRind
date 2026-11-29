namespace Fretbuzz.Music;

/// <summary>A scale by its notes as semitones above the root; <see cref="Name"/> follows the root ("minor pentatonic").</summary>
public sealed record Scale(string Name, int[] Intervals)
{
    public static readonly Scale MinorPentatonic = new("minor pentatonic", [0, 3, 5, 7, 10]), MajorPentatonic = new("major pentatonic", [0, 2, 4, 7, 9]),
        Blues = new("blues", [0, 3, 5, 6, 7, 10]), MajorBlues = new("major blues", [0, 2, 3, 4, 7, 9]),
        NaturalMinor = new("natural minor", [0, 2, 3, 5, 7, 8, 10]), Major = new("major", [0, 2, 4, 5, 7, 9, 11]),
        Dorian = new("dorian", [0, 2, 3, 5, 7, 9, 10]), Mixolydian = new("mixolydian", [0, 2, 4, 5, 7, 9, 10]),
        HarmonicMinor = new("harmonic minor", [0, 2, 3, 5, 7, 8, 11]), Phrygian = new("phrygian", [0, 1, 3, 5, 7, 8, 10]),
        Lydian = new("lydian", [0, 2, 4, 6, 7, 9, 11]), MelodicMinor = new("melodic minor", [0, 2, 3, 5, 7, 9, 11]),
        PhrygianDominant = new("phrygian dominant", [0, 1, 4, 5, 7, 8, 10]), Locrian = new("locrian", [0, 1, 3, 5, 6, 8, 10]);

    /// <summary>The scales a passage is named by, fewest notes first.</summary>
    public static readonly IReadOnlyList<Scale> All =
    [
        MinorPentatonic, MajorPentatonic, Blues, MajorBlues, NaturalMinor, Major, Dorian, Mixolydian,
        HarmonicMinor, Phrygian, Lydian, MelodicMinor, PhrygianDominant, Locrian,
    ];

    /// <summary>The major or natural minor scale: a key's.</summary>
    public static Scale Of(MusicalKey key) => key.Minor ? NaturalMinor : Major;

    /// <summary>The scale called <paramref name="name"/> ("minor pentatonic"), or null.</summary>
    public static Scale? Named(string name)
    {
        foreach (var s in All)
            if (s.Name == name) return s;
        return null;
    }

    /// <summary>Whether the scale has a minor third (and so suits a minor key).</summary>
    public bool IsMinor => SoundsMinor(Intervals);

    /// <summary>Whether notes (semitones above a root) have a minor third and no major one: the one rule for "minor".</summary>
    public static bool SoundsMinor(IReadOnlyList<int> intervals) => intervals.Contains(3) && !intervals.Contains(4);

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
