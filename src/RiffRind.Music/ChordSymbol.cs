namespace RiffRind.Music;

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
    public bool IsMinor => Scale.SoundsMinor(Tones);

    public static ChordQuality Major => All[0];
    public static ChordQuality Minor => All[1];
    public static ChordQuality Power => All[2];
    public static ChordQuality Dominant7 => All[3];
    public static ChordQuality Minor7 => All[4];
    public static ChordQuality Major7 => All[5];
    public static ChordQuality Diminished => All[8];

    /// <summary>The major or minor triad.</summary>
    public static ChordQuality Triad(bool minor) => minor ? Minor : Major;

    /// <summary>The kind written as <paramref name="suffix"/> ("", "m", "maj7"), or null.</summary>
    public static ChordQuality? Find(string suffix)
    {
        foreach (var q in All)
            if (q.Suffix == suffix) return q;
        return null;
    }

    /// <summary>Whether a note <paramref name="interval"/> semitones above the root belongs to the chord.</summary>
    public bool Has(int interval) => Array.IndexOf(Tones, ((interval % 12) + 12) % 12) >= 0;

    /// <summary>The third and seventh of a seventh chord (half steps above the root): the notes that say what it is.</summary>
    public (int Third, int Seventh) Guides() => (Has(3) && !Has(4) ? 3 : 4, Has(11) ? 11 : Has(9) && !Has(10) ? 9 : 10);

    /// <summary>
    /// How many letters above the root the chord's note <paramref name="interval"/> semitones up is written (0 the
    /// root, 2 a third, 4 a fifth, 6 a seventh; a ninth is a second): the augmented fifth is a fifth, the ♯9 a second,
    /// the ♯11 a fourth, a diminished seventh a seventh.
    /// </summary>
    public int Letters(int interval)
    {
        var i = (interval % 12 + 12) % 12;
        bool Has(int t) => Array.IndexOf(Tones, t) >= 0;
        return i switch
        {
            0 => 0,
            1 or 2 => 1,
            3 => Has(4) ? 1 : 2,       // ♯9 beside a major third
            4 => 2,
            5 => 3,
            6 => Has(7) ? 3 : 4,       // ♯11 beside a fifth, else ♭5
            7 => 4,
            8 => Has(7) ? 5 : 4,       // ♭13 beside a fifth, else ♯5
            9 => Has(10) || Has(11) || !Has(6) ? 5 : 6, // 6 or 13; 𝄫7 of a diminished seventh
            _ => 6,
        };
    }

    private static readonly int[] MajorScale = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// The chord's note <paramref name="interval"/> semitones above the root as a degree of the chord: "1", "♭3", "♯5",
    /// "♭7", "𝄫7" (a diminished seventh); a second is "9" in a chord with a seventh or a 9 in its name ("2" in sus2),
    /// a fourth "11" in an 11 chord, a sixth "13" in a 13 chord (<see cref="Letters"/>).
    /// </summary>
    public string Degree(int interval)
    {
        var i = (interval % 12 + 12) % 12;
        var letters = Letters(i);
        var shift = i - MajorScale[letters];
        if (shift > 6) shift -= 12;
        var seventh = Array.IndexOf(Tones, 10) >= 0 || Array.IndexOf(Tones, 11) >= 0 || (Array.IndexOf(Tones, 9) >= 0 && Array.IndexOf(Tones, 6) >= 0);
        var number = letters switch
        {
            1 when seventh || Suffix.Contains('9') => 9,
            3 when Suffix.Contains("11") => 11,
            5 when Suffix.Contains("13") => 13,
            _ => letters + 1,
        };
        var mark = shift switch { -2 => "𝄫", -1 => "♭", 1 => "♯", 2 => "𝄪", _ => "" };
        return mark + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The suffix as written: with <paramref name="signs"/> its flats and sharps as ♭ and ♯ ("m7♭5", "7♯9").</summary>
    public string Written(bool signs = true)
    {
        if (!signs || (Suffix.IndexOf('#') < 0 && Suffix.IndexOf('b') < 0)) return Suffix;
        // (A "b" before a digit is a flat: no suffix has the letter otherwise.)
        return string.Create(Suffix.Length, Suffix, static (span, suffix) =>
        {
            for (var i = 0; i < suffix.Length; i++)
                span[i] = suffix[i] == '#' ? '♯' : suffix[i] == 'b' && i + 1 < suffix.Length && char.IsAsciiDigit(suffix[i + 1]) ? '♭' : suffix[i];
        });
    }
}

/// <summary>
/// A chord by its notes, not by how it is fingered: root and bass are pitch classes (0 = C). The bass is the lowest
/// note; it is the root unless the chord is written with a slash ("D/F♯").
/// </summary>
public readonly record struct ChordSymbol(int Root, ChordQuality Quality, int Bass)
{
    public ChordSymbol(int root, ChordQuality quality) : this(root, quality, root) { }

    /// <summary>"Am", "D/F♯", "Bm7♭5": the notes with sharps, or with <paramref name="flats"/>.</summary>
    public string Name(bool flats = false, bool signs = true)
    {
        var name = Notes.PitchClass(Root, flats, signs) + Quality.Written(signs);
        return Bass == Root ? name : name + "/" + Notes.PitchClass(Bass, flats, signs);
    }

    /// <summary>
    /// The chord as <paramref name="key"/> spells it (<see cref="Harmony.Spell"/>): its own notes by the key's letters,
    /// a borrowed one as a lowered or raised degree (E♭ in G major, not D♯). The one way chords are named in a key.
    /// </summary>
    public string Name(MusicalKey key, bool signs = true)
    {
        var root = Harmony.Spell(key, Root, signs, Quality);
        var name = root + Quality.Written(signs);
        if (Bass == Root) return name;
        // A bass that is a chord tone is spelled as the chord's (D♯5/A♯, its fifth), any other as the key's.
        var interval = Bass - Root;
        return name + "/" + (Quality.Has(interval) && Notes.Above(root, Bass, Quality.Letters(interval), signs) is { } tone ? tone : Harmony.Spell(key, Bass, signs));
    }

    /// <summary>Whether <paramref name="other"/> is the same chord by root and kind, whatever its bass (Em/G is an Em).</summary>
    public bool SameChord(ChordSymbol other) => (Root % 12 + 12) % 12 == (other.Root % 12 + 12) % 12 && Quality.Suffix == other.Quality.Suffix;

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
        if (!PitchClass(s, out var root, out var used) || ChordQuality.Find(s[used..].Replace('♭', 'b').Replace('♯', '#')) is not { } quality) return null;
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
