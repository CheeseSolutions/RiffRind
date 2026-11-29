namespace Fretbuzz.Music;

/// <summary>
/// Named ways to voice a chord on any tuning (docs/learn.md T8): closed shapes with the root lowest on a given string,
/// a stack of chosen tones one per string, shells (root, third, seventh) and drop-2 voicings. Strings count from the
/// lowest (0); null when the tuning has no such voicing within reach.
/// </summary>
public static class ChordVoicings
{
    /// <summary>The voicings looked for go up to this fret.</summary>
    private const int HighestFret = 15, HighestPosition = 12;

    /// <summary>
    /// <paramref name="chord"/> as a closed shape (no open strings) with its root lowest, on string
    /// <paramref name="lowest"/>, as low on the neck as there is one.
    /// </summary>
    public static ChordFingering? Rooted(Tuning tuning, ChordSymbol chord, int lowest)
    {
        if (lowest >= tuning.StringCount) return null;
        return ChordFingerings.For(chord, tuning, 16)
            .Where(f => Array.FindIndex(f.Frets, x => x >= 0) == lowest && !f.Frets.Contains(0) && f.Frets.Max() <= HighestFret)
            .OrderBy(f => f.Position).FirstOrDefault();
    }

    /// <summary>
    /// One note of <paramref name="chord"/> per string from string <paramref name="from"/> up, the tones in
    /// <paramref name="tones"/> order (half steps above the root, lowest string first), within a hand's frets
    /// (<see cref="FretHand.Frets"/>), no open strings, as low as it goes from fret <paramref name="minFret"/>.
    /// </summary>
    public static ChordFingering? Stack(Tuning tuning, ChordSymbol chord, int from, int[] tones, int minFret = 1)
    {
        var strings = tuning.Strings;
        if (from < 0 || from + tones.Length > strings.Length) return null;
        for (var p = minFret; p <= HighestPosition; p++)
        {
            var frets = Enumerable.Repeat(-1, strings.Length).ToArray();
            var ok = true;
            for (var k = 0; k < tones.Length && ok; k++)
            {
                var s = from + k;
                var pc = (chord.Root + tones[k]) % 12;
                var f = Enumerable.Range(p, FretHand.Frets).FirstOrDefault(x => (strings[s] + x) % 12 == pc, -1);
                ok = f >= 0;
                frets[s] = f;
            }
            if (!ok || frets.Where(x => x >= 0).Min() != p) continue;
            var fingers = new int[strings.Length];
            if (ChordFingerings.Assign(frets, fingers)) return new ChordFingering(frets, fingers);
        }
        return null;
    }

    /// <summary>The third and seventh of a seventh chord (half steps above the root): the notes that say what it is.</summary>
    public static (int Third, int Seventh) Guides(ChordQuality quality) =>
        (quality.Has(3) && !quality.Has(4) ? 3 : 4, quality.Has(11) ? 11 : quality.Has(9) && !quality.Has(10) ? 9 : 10);

    /// <summary>A shell: root on string <paramref name="lowest"/>, third and seventh on the next two strings (whichever order lies lower).</summary>
    public static ChordFingering? Shell(Tuning tuning, ChordSymbol chord, int lowest)
    {
        var (third, seventh) = Guides(chord.Quality);
        var a = Stack(tuning, chord, lowest, [0, third, seventh]);
        var b = Stack(tuning, chord, lowest, [0, seventh, third]);
        return a is null ? b : b is null ? a : a.Position <= b.Position ? a : b;
    }

    /// <summary>A drop-2 voicing in root position: root, fifth, seventh, third on four neighbouring strings from <paramref name="lowest"/>.</summary>
    public static ChordFingering? Drop2(Tuning tuning, ChordSymbol chord, int lowest)
    {
        var (third, seventh) = Guides(chord.Quality);
        var fifth = chord.Quality.Has(6) && !chord.Quality.Has(7) ? 6 : 7;
        return Stack(tuning, chord, lowest, [0, fifth, seventh, third]);
    }
}
