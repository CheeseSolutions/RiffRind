namespace Fretbuzz.Music;

/// <summary>
/// A key's scale and chords (docs/learn.md T5–T7): the scale's notes spelled with each letter once, the chords built on
/// each degree by stacking thirds of the scale, the key signature and the circle of fifths.
/// </summary>
public static class Harmony
{
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] NaturalMinor = [0, 2, 3, 5, 7, 8, 10];
    private static readonly int[] Natural = [0, 2, 4, 5, 7, 9, 11]; // C D E F G A B
    private const string Letters = "CDEFGAB";

    /// <summary>The key's scale as semitones above the tonic: major or natural minor.</summary>
    public static int[] ScaleOf(MusicalKey key) => key.Minor ? NaturalMinor : Major;

    /// <summary>The key's seven notes as pitch classes, from the tonic.</summary>
    public static int[] NotesOf(MusicalKey key) => [.. ScaleOf(key).Select(i => (key.Tonic + i) % 12)];

    /// <summary>
    /// The scale's notes spelled the way a key signature does: each letter once ("F♯ G♯ A♯ B C♯ D♯ E♯" in F♯ major).
    /// </summary>
    public static string[] Spelled(MusicalKey key, bool signs = true)
    {
        var tonicName = Notes.PitchClass(key.Tonic, key.PrefersFlats, signs: false);
        var letter = Letters.IndexOf(tonicName[0]);
        var scale = ScaleOf(key);
        var names = new string[7];
        for (var d = 0; d < 7; d++)
        {
            var l = (letter + d) % 7;
            var pc = (key.Tonic + scale[d]) % 12;
            var shift = ((pc - Natural[l]) % 12 + 18) % 12 - 6; // −2…+2
            var accidental = shift switch
            {
                -2 => signs ? "𝄫" : "bb", -1 => signs ? "♭" : "b", 1 => signs ? "♯" : "#", 2 => signs ? "𝄪" : "##", _ => "",
            };
            names[d] = Letters[l] + accidental;
        }
        return names;
    }

    /// <summary>
    /// The note <paramref name="pitchClass"/> as this key spells it: a scale note by its letter. A note from outside a
    /// major key is spelled as a lowered degree (the ♭VII and ♭VI it borrows: F and E♭ in G), in a minor key as a raised
    /// one (the ♯7 of its major V: G♯ in A minor).
    /// </summary>
    public static string Spell(MusicalKey key, int pitchClass, bool signs = true)
    {
        var pc = (pitchClass % 12 + 12) % 12;
        var notes = NotesOf(key);
        var i = Array.IndexOf(notes, pc);
        if (i >= 0) return Spelled(key, signs)[i];
        // The letter of the scale note above (lowered) or below (raised), with one accidental more.
        var spelled = Spelled(key, signs: false);
        var j = key.Minor ? Array.IndexOf(notes, (pc + 11) % 12) : Array.IndexOf(notes, (pc + 1) % 12);
        if (j < 0) return Notes.PitchClass(pc, !key.Minor, signs);
        var name = spelled[j] + (key.Minor ? "#" : "b");
        // Simplify a double accidental or a cancelled one (E♯♭ is E).
        name = name.Replace("#b", "").Replace("b#", "");
        if (name.Contains("##") || name.Contains("bb") || name.Length > 2) return Notes.PitchClass(pc, !key.Minor, signs);
        // The letter is upper case, so only the accidental is touched.
        return signs ? name.Replace("#", "♯").Replace("b", "♭") : name;
    }

    /// <summary>
    /// The chords on the seven degrees of <paramref name="intervals"/> (a seven-note scale from <paramref name="root"/>),
    /// built by stacking every other note: triads, or with <paramref name="sevenths"/> four-note chords.
    /// </summary>
    public static ChordSymbol[] Harmonize(int root, IReadOnlyList<int> intervals, bool sevenths = false)
    {
        var n = intervals.Count;
        var chords = new ChordSymbol[n];
        for (var d = 0; d < n; d++)
        {
            var bottom = intervals[d];
            var tones = new int[sevenths ? 4 : 3];
            for (var k = 0; k < tones.Length; k++)
            {
                var i = d + 2 * k;
                tones[k] = ((intervals[i % n] + 12 * (i / n) - bottom) % 12 + 12) % 12;
            }
            var quality = ChordQuality.All.FirstOrDefault(q => q.Tones.Length == tones.Length && tones.All(q.Has))
                ?? throw new InvalidOperationException($"No chord kind for {string.Join(' ', tones)}");
            chords[d] = new ChordSymbol((root + bottom) % 12, quality);
        }
        return chords;
    }

    /// <summary>The key's own chords, I to vii° (i to VII in minor).</summary>
    public static ChordSymbol[] ChordsOf(MusicalKey key, bool sevenths = false) => Harmonize(key.Tonic, ScaleOf(key), sevenths);

    /// <summary>The chord on degree <paramref name="degree"/> (1–7) of the key.</summary>
    public static ChordSymbol Degree(MusicalKey key, int degree, bool sevenths = false) => ChordsOf(key, sevenths)[(degree - 1) % 7];

    /// <summary>
    /// The chord a Roman numeral names in <paramref name="key"/>: "IV", "vi", "♭VII", "V7", "ii°", "i5". Case decides
    /// major or minor; a ♭ or ♯ moves the degree's root; what follows is the kind. Null when it isn't a numeral.
    /// </summary>
    public static ChordSymbol? FromNumeral(MusicalKey key, string numeral)
    {
        var s = numeral.Trim();
        var shift = 0;
        while (s.Length > 0 && s[0] is '♭' or 'b' or '♯' or '#')
        {
            shift += s[0] is '♭' or 'b' ? -1 : 1;
            s = s[1..];
        }
        string[] romans = ["VII", "III", "VI", "IV", "II", "V", "I"];
        int[] degrees = [7, 3, 6, 4, 2, 5, 1];
        for (var r = 0; r < romans.Length; r++)
        {
            if (!s.StartsWith(romans[r], StringComparison.OrdinalIgnoreCase)) continue;
            var written = s[..romans[r].Length];
            var minor = written.All(char.IsLower);
            var rest = s[romans[r].Length..];
            // In a minor key the numerals count from the minor scale (♭VI is the plain VI); here every key counts from the
            // major scale, the way the app names chords.
            var root = (key.Tonic + (key.Minor ? NaturalMinor : Major)[degrees[r] - 1] + shift + 12) % 12;
            var suffix = rest switch
            {
                "°" or "o" => "dim", "°7" or "o7" => "dim7", "ø7" or "ø" => "m7b5", "+" => "aug",
                "7" => minor ? "m7" : "7", "maj7" => "maj7", "" => minor ? "m" : "",
                _ => rest == "5" ? "5" : minor ? "m" + rest : rest,
            };
            return ChordQuality.Find(suffix) is { } q ? new ChordSymbol(root, q) : null;
        }
        return null;
    }

    /// <summary>The circle of fifths: C, G, D, A, E, B, F♯/G♭, D♭, A♭, E♭, B♭, F, as pitch classes.</summary>
    public static IReadOnlyList<int> Fifths { get; } = [.. Enumerable.Range(0, 12).Select(i => i * 7 % 12)];

    /// <summary>
    /// The key signature: sharps (positive) or flats (negative). The major key of the same notes decides it
    /// (A minor and C major have none); F♯ major is written with six sharps, G♭ with six flats.
    /// </summary>
    public static int Signature(MusicalKey key)
    {
        var major = key.Minor ? key.Relative : key;
        var steps = Fifths.ToList().IndexOf(major.Tonic); // 0 C, 1 G (1♯), … 11 F (1♭)
        return major.PrefersFlats || steps > 6 ? steps - 12 : steps;
    }

    /// <summary>Moves <paramref name="chord"/> by <paramref name="semitones"/>, keeping its kind (and its bass's place).</summary>
    public static ChordSymbol Transpose(ChordSymbol chord, int semitones) =>
        new(((chord.Root + semitones) % 12 + 12) % 12, chord.Quality, ((chord.Bass + semitones) % 12 + 12) % 12);
}
