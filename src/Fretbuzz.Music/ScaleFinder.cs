namespace Fretbuzz.Music;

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
        new("lydian", [0, 2, 4, 6, 7, 9, 11]), new("melodic minor", [0, 2, 3, 5, 7, 9, 11]),
        new("phrygian dominant", [0, 1, 4, 5, 7, 8, 10]), new("locrian", [0, 1, 3, 5, 6, 8, 10]),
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
