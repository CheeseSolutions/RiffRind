namespace RiffRind.Music;

/// <summary>
/// A key's scale and chords (docs/learn.md T5–T7): the scale's notes spelled with each letter once, the chords built on
/// each degree by stacking thirds of the scale, the key signature and the circle of fifths.
/// </summary>
public static class Harmony
{
    private static readonly int[] Natural = Spelling.Naturals;
    private const string Letters = Spelling.Letters;

    /// <summary>The key's scale as semitones above the tonic: major or natural minor.</summary>
    public static int[] ScaleOf(MusicalKey key) => Scale.Of(key).Intervals;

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
                -2 => signs ? "𝄫" : "bb",
                -1 => signs ? "♭" : "b",
                1 => signs ? "♯" : "#",
                2 => signs ? "𝄪" : "##",
                _ => "",
            };
            names[d] = Letters[l] + accidental;
        }
        return names;
    }

    /// <summary>
    /// The note <paramref name="pitchClass"/> as this key spells it: a scale note by its letter, a note from outside the
    /// key as the degree its Roman numeral names (<see cref="MusicalKey.Numeral"/>), lowered or raised: F and E♭ in G
    /// major (♭VII, ♭VI), G♯ in A minor (the major V's third), F in E minor (♭II). With a chord's
    /// <paramref name="quality"/>, a minor chord a tritone up is the raised fourth's (C♯m in G major, ♯iv). A note
    /// that would need two accidentals is spelled plainly.
    /// </summary>
    public static string Spell(MusicalKey key, int pitchClass, bool signs = true, ChordQuality? quality = null) =>
        SpellingOf(key, pitchClass, quality).Name(signs);

    /// <summary><see cref="Spell"/> as a letter and its accidental, for whoever places the note (a staff) instead of naming it.</summary>
    public static Spelling SpellingOf(MusicalKey key, int pitchClass, ChordQuality? quality = null)
    {
        var pc = (pitchClass % 12 + 12) % 12;
        var (degree, shift, _) = key.DegreeOf(pc, quality);
        var scaleNote = Spelled(key, signs: false)[degree];
        // The scale note's accidental, moved by the shift.
        var accidentals = scaleNote.Length == 1 ? 0 : scaleNote[1] == '#' ? scaleNote.Length - 1 : -(scaleNote.Length - 1);
        accidentals += shift;
        if (Math.Abs(accidentals) > 1) return Spelling.Plain(pc, flats: !key.Minor);
        return new Spelling(Letters.IndexOf(scaleNote[0]), accidentals);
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
            var minor = s[..romans[r].Length].All(char.IsLower);
            var rest = s[romans[r].Length..].Replace('o', '°').Replace('b', '♭').Replace('#', '♯');
            if (rest == "ø") rest = "ø7";
            // The inverse of MusicalKey.Numeral: degrees count from the key's own scale (major or natural minor), the
            // kind is the one whose numeral suffix is written, its third the numeral's case (a kind without a third
            // takes either); a diminished chord on a minor key's seventh counts from the raised seventh.
            var quality = ChordQuality.All.FirstOrDefault(q => q.NumeralSuffix == rest && (!q.HasThird || q.IsMinor == minor))
                ?? ChordQuality.All.FirstOrDefault(q => q.NumeralSuffix == rest);
            if (quality is null) return null;
            var root = (key.Tonic + ScaleOf(key)[degrees[r] - 1] + shift + 12) % 12;
            if (degrees[r] == 7 && MusicalKey.RaisedSeventh(key, quality)) root = (root + 1) % 12;
            return new ChordSymbol(root, quality);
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
