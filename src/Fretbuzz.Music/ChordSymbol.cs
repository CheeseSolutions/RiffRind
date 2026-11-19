namespace Fretbuzz.Music;

/// <summary>A kind of chord: what is written after the root ("m7") and its notes as semitones above the root.</summary>
public sealed record ChordQuality(string Suffix, int[] Tones)
{
    /// <summary>The kinds the application knows, plainest first.</summary>
    public static readonly IReadOnlyList<ChordQuality> All =
    [
        new("", [0, 4, 7]), new("m", [0, 3, 7]), new("5", [0, 7]), new("7", [0, 4, 7, 10]), new("m7", [0, 3, 7, 10]),
        new("maj7", [0, 4, 7, 11]), new("sus4", [0, 5, 7]), new("sus2", [0, 2, 7]), new("dim", [0, 3, 6]), new("aug", [0, 4, 8]),
    ];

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
