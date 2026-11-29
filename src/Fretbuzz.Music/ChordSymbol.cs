namespace Fretbuzz.Music;

/// <summary>
/// A kind of chord: what is written after the root ("m7"), its notes as semitones above the root and what follows a
/// Roman numeral ("7", "°", "ø7"; a numeral's case already says major or minor).
/// </summary>
public sealed record ChordQuality(string Suffix, int[] Tones, string NumeralSuffix)
{
    /// <summary>The kinds the application knows, plainest first: naming a chord from its notes picks the first that fits.</summary>
    public static readonly IReadOnlyList<ChordQuality> All =
    [
        new("", [0, 4, 7], ""), new("m", [0, 3, 7], ""), new("5", [0, 7], "5"), new("7", [0, 4, 7, 10], "7"),
        new("m7", [0, 3, 7, 10], "7"), new("maj7", [0, 4, 7, 11], "maj7"), new("sus4", [0, 5, 7], "sus4"),
        new("sus2", [0, 2, 7], "sus2"), new("dim", [0, 3, 6], "°"), new("aug", [0, 4, 8], "+"),
        new("6", [0, 4, 7, 9], "6"), new("m6", [0, 3, 7, 9], "6"), new("add9", [0, 4, 7, 2], "add9"),
        new("madd9", [0, 3, 7, 2], "add9"), new("9", [0, 4, 7, 10, 2], "9"), new("7sus4", [0, 5, 7, 10], "7sus4"),
        new("m7b5", [0, 3, 6, 10], "ø7"), new("dim7", [0, 3, 6, 9], "°7"),
        new("m9", [0, 3, 7, 10, 2], "9"), new("maj9", [0, 4, 7, 11, 2], "maj9"), new("7#9", [0, 4, 7, 10, 3], "7♯9"),
        new("7b9", [0, 4, 7, 10, 1], "7♭9"), new("11", [0, 4, 7, 10, 2, 5], "11"), new("13", [0, 4, 7, 10, 2, 9], "13"),
    ];

    /// <summary>
    /// The first ten of <see cref="All"/>: what the tuner guesses from sound, where a rarer kind would more often be a
    /// stray overtone than meant.
    /// </summary>
    public static readonly IReadOnlyList<ChordQuality> Common = [.. All.Take(10)];

    /// <summary>Whether the chord has a third at all (power chords and sus chords don't).</summary>
    public bool HasThird => Array.IndexOf(Tones, 3) >= 0 || Array.IndexOf(Tones, 4) >= 0;

    /// <summary>Whether the chord has a minor third and no major one: its Roman numeral is lower case.</summary>
    public bool IsMinor => Array.IndexOf(Tones, 3) >= 0 && Array.IndexOf(Tones, 4) < 0;

    public static ChordQuality Major => All[0];

    /// <summary>The kind written as <paramref name="suffix"/> ("", "m", "maj7"), or null.</summary>
    public static ChordQuality? Find(string suffix)
    {
        foreach (var q in All)
            if (q.Suffix == suffix) return q;
        return null;
    }

    /// <summary>Whether a note <paramref name="interval"/> semitones above the root belongs to the chord.</summary>
    public bool Has(int interval) => Array.IndexOf(Tones, ((interval % 12) + 12) % 12) >= 0;
}

/// <summary>
/// A chord by its notes, not by how it is fingered: root and bass are pitch classes (0 = C). The bass is the lowest
/// note; it is the root unless the chord is written with a slash ("D/F♯").
/// </summary>
public readonly record struct ChordSymbol(int Root, ChordQuality Quality, int Bass)
{
    public ChordSymbol(int root, ChordQuality quality) : this(root, quality, root) { }

    /// <summary>"Am", "D/F♯".</summary>
    public string Name(bool flats = false, bool signs = true)
    {
        var name = Notes.PitchClass(Root, flats, signs) + Quality.Suffix;
        return Bass == Root ? name : name + "/" + Notes.PitchClass(Bass, flats, signs);
    }

    /// <summary>Whether the pitch class or note belongs to the chord (the bass of a slash chord too).</summary>
    public bool Has(int note) => Quality.Has(note - Root) || ((note - Bass) % 12 + 12) % 12 == 0;

    /// <summary>Reads "Am", "F#m7", "Bb", "D/F#" (♯ and ♭ too). Null when it isn't a chord the application knows.</summary>
    public static ChordSymbol? Parse(string name)
    {
        var s = name.Trim();
        var slash = s.IndexOf('/');
        var bass = -1;
        if (slash >= 0)
        {
            if (!PitchClass(s.AsSpan(slash + 1), out bass, out var rest) || rest != s.Length - slash - 1) return null;
            s = s[..slash];
        }
        if (!PitchClass(s, out var root, out var used) || ChordQuality.Find(s[used..]) is not { } quality) return null;
        return new ChordSymbol(root, quality, bass < 0 ? root : bass);
    }

    private static bool PitchClass(ReadOnlySpan<char> s, out int pitchClass, out int length)
    {
        pitchClass = length = 0;
        if (s.IsEmpty) return false;
        pitchClass = s[0] switch { 'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11, _ => -1 };
        if (pitchClass < 0) return false;
        length = 1;
        // "b" is a flat only right after the letter: nothing the application knows starts with a b.
        for (; length < s.Length && s[length] is '#' or 'b' or '♯' or '♭'; length++) pitchClass += s[length] is '#' or '♯' ? 1 : -1;
        pitchClass = (pitchClass + 12) % 12;
        return true;
    }
}
