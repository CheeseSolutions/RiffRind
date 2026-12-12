namespace RiffRind.Music;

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
