using RiffRind.Learn.Guitar;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn;

/// <summary>
/// The Reference (docs/learn.md §1): a chord dictionary, a scale explorer, an interval map and the keys, worked out for
/// the player's instrument like the lessons. Its figures and sounds are the lessons' too (T5–T7 draw scales and keys
/// with them).
/// </summary>
public static class Reference
{
    public static IReadOnlyList<string> Roots { get; } = [.. Enumerable.Range(0, 12).Select(pc => Notes.PitchClass(pc, pc is 1 or 3 or 8 or 10, signs: true))];

    /// <summary>An interval's short name ("m3") and its words ("minor third"), 0–12 half steps.</summary>
    public static string IntervalName(int semitones) => IntervalShort(semitones);
    public static string IntervalLongName(int semitones) => IntervalWords(semitones);

    /// <summary>The scales the explorer offers: <see cref="Scale.All"/> in the order a player meets them.</summary>
    public static IReadOnlyList<Scale> Scales { get; } =
    [
        Scale.Major, Scale.NaturalMinor, Scale.MinorPentatonic, Scale.MajorPentatonic, Scale.Blues, Scale.MajorBlues, Scale.Dorian,
        Scale.Mixolydian, Scale.Lydian, Scale.Phrygian, Scale.HarmonicMinor, Scale.Locrian, Scale.PhrygianDominant, Scale.MelodicMinor,
    ];

    /// <summary>A scale's name with the first letter up ("Minor pentatonic").</summary>
    public static string Title(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    /// <summary>Whether a scale rooted on <paramref name="root"/> is spelled with flats: as the key it sounds like would.</summary>
    public static bool Flats(int root, Scale scale) => new MusicalKey(root, scale.IsMinor).PrefersFlats;

    // ---- Chords -------------------------------------------------------------------------------------------------

    /// <summary>The chord's notes from the root up, spelled ("C E G B♭").</summary>
    public static string ChordNotes(ChordSymbol chord)
    {
        var flats = new MusicalKey(chord.Root, chord.Quality.IsMinor).PrefersFlats;
        return string.Join("  ", chord.Quality.Tones.Order().Select(t => Notes.PitchClass(chord.Root + t, flats, signs: true)));
    }

    /// <summary>The chord's tones as degrees ("1 3 5 ♭7", "1 3 ♯5"; <see cref="ChordQuality.Degree"/>).</summary>
    public static string ChordDegrees(ChordSymbol chord) => string.Join("  ", chord.Quality.Tones.Order().Select(chord.Quality.Degree));

    /// <summary>Up to <paramref name="count"/> ways to finger <paramref name="chord"/> here, easiest first, with the first one's sound.</summary>
    public static ChordFigure? Fingerings(LessonBuilder b, ChordSymbol chord, int count = 4)
    {
        var c = b.Guitar.Sounds;
        var all = ChordFingerings.For(chord, c.AsTuning, count);
        if (all.Count == 0) return null;
        return new ChordFigure([.. all.Select(f => (f.Position > 1 ? $"{chord.Name()} · {f.Position}" : chord.Name(), f))], b.Sound([chord], 70, 3));
    }

    /// <summary>The chord's notes over the neck's first frets (a bass's view of a chord: where to find its notes).</summary>
    public static NeckFigure ChordTones(GuitarContext c, ChordSymbol chord, int frets = 12) =>
        new(frets, [.. ScaleShapes.Everywhere(c.Tuning, chord.Root, chord.Quality.Tones, frets)
            .Select(n => new FigureDot(n.String, n.Fret, chord.Quality.Degree(n.Interval), n.Interval == 0 ? DotKind.Root : DotKind.Note))]);

    // ---- Scales -------------------------------------------------------------------------------------------------

    /// <summary>
    /// The scale on the neck: one of its five shapes (<paramref name="shape"/> 0–4), or with −1 every note from the nut
    /// to the 15th fret. Labels are degrees, or note names with <paramref name="names"/>; roots gold.
    /// </summary>
    public static NeckFigure ScaleNeck(LessonBuilder b, int root, Scale scale, int shape = -1, bool names = false)
    {
        var c = b.Guitar;
        var flats = Flats(root, scale);
        IReadOnlyList<ShapeNote> notes;
        if (shape >= 0) notes = ScaleShapes.For(c.Tuning, root, scale.Intervals)[shape].Notes;
        else notes = ScaleShapes.Everywhere(c.Tuning, root, scale.Intervals, 15);
        var frets = Math.Max(12, notes.Max(n => n.Fret) + 1);
        var dots = notes.Select(n => new FigureDot(n.String, n.Fret,
            names ? Notes.PitchClass(c.Pitch(n.String, n.Fret), flats, signs: true) : ScaleShapes.Degree(n.Interval, scale.Intervals),
            n.Interval == 0 ? DotKind.Root : DotKind.Note)).ToList();
        Song? sound = null;
        if (shape >= 0)
        {
            // The shape up and down, as it is practised.
            var ordered = notes.OrderBy(n => c.Pitch(n.String, n.Fret)).Select(n => (n.String, n.Fret)).ToList();
            sound = b.Sound([.. ordered, .. Enumerable.Reverse(ordered).Skip(1)], 140, 0.5);
            // The dots in the order they sound (up only: the figure lights each once).
            dots = [.. notes.OrderBy(n => c.Pitch(n.String, n.Fret)).Select(n => dots[notes.ToList().IndexOf(n)])];
        }
        return new NeckFigure(frets, dots, Sound: sound) { MarkTimes = shape >= 0 ? At(140, Enumerable.Range(0, dots.Count).Select(i => i * 0.5)) : null };
    }

    /// <summary>The scale as a strip: notes from the root to its octave, degrees, steps; its sound one octave up.</summary>
    public static ScaleFigure ScaleStrip(LessonBuilder b, int root, Scale scale)
    {
        var c = b.Guitar;
        var intervals = scale.Intervals;
        string[] notes;
        if (scale.Name == Scale.Major.Name || scale.Name == Scale.NaturalMinor.Name)
        {
            var spelled = Harmony.Spelled(new MusicalKey(root, scale.Name == Scale.NaturalMinor.Name));
            notes = [.. spelled, spelled[0]];
        }
        else
        {
            var flats = Flats(root, scale);
            notes = [.. intervals.Select(i => Notes.PitchClass(root + i, flats, signs: true)), Notes.PitchClass(root, flats, signs: true)];
        }
        var degrees = intervals.Select(i => ScaleShapes.Degree(i, intervals)).Append("1").ToArray();
        var steps = intervals.Select((x, i) => (i + 1 < intervals.Length ? intervals[i + 1] : 12) - x).ToArray();
        // One octave up from the root's lowest place, on whatever strings carry it.
        var (s0, f0) = c.Lowest(root, 7);
        var start = c.Pitch(s0, f0);
        var run = intervals.Append(12).Select(i => c.Where(start + i, s0) ?? (s0, f0 + i)).ToArray();
        return new ScaleFigure(notes, degrees, steps, b.Sound(run, 100, 1));
    }

    // ---- Intervals ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Every interval up to the octave around a root at (<paramref name="s"/>, <paramref name="fret"/>): each in its
    /// nearest place on the root's string or a higher one, labelled m2, M3, P5…
    /// </summary>
    public static NeckFigure IntervalMap(GuitarContext c, int s, int fret)
    {
        var root = c.Pitch(s, fret);
        var dots = new List<FigureDot> { new(s, fret, "1", DotKind.Root) };
        for (var i = 1; i <= 12; i++)
        {
            (int String, int Fret)? best = null;
            for (var t = s; t < c.Strings; t++)
            {
                var f = root + i - c.Tuning[t];
                if (f < 0 || f > 15) continue;
                if (best is null || Math.Abs(f - fret) < Math.Abs(best.Value.Fret - fret) - 1) best = (t, f);
            }
            if (best is { } p) dots.Add(new FigureDot(p.String, p.Fret, IntervalShort(i)));
        }
        return new NeckFigure(Math.Max(12, dots.Max(d => d.Fret) + 1), dots);
    }

    /// <summary>Two notes, the root then <paramref name="semitones"/> above it, then together.</summary>
    public static Song IntervalSound(LessonBuilder b, int s, int fret, int semitones)
    {
        var c = b.Guitar;
        var root = c.Pitch(s, fret);
        var up = c.Where(root + semitones, s + 1 <= c.Highest && semitones > 0 ? s + 1 : s) ?? c.Where(root + semitones, s) ?? (s, fret + semitones);
        var chart = b.Guitar.Phrase(80);
        chart.Note(0, s, fret, 1).Note(1, up.String, up.Fret, 1);
        if (up.String != s) chart.Note(2.5, s, fret, 2).Note(2.5, up.String, up.Fret, 2);
        return b.Sound(chart);
    }

    // ---- Keys ---------------------------------------------------------------------------------------------------

    /// <summary>The key on the circle of fifths, sounding its I–IV–V–I (i–iv–v–i, with the major V, in minor).</summary>
    public static KeyFigure Key(LessonBuilder b, MusicalKey key)
    {
        var chords = Harmony.ChordsOf(key);
        ChordSymbol[] played = key.Minor
            ? [chords[0], chords[3], new ChordSymbol(chords[4].Root, ChordQuality.Major), chords[0]]
            : [chords[0], chords[3], chords[4], chords[0]];
        return new KeyFigure(key, played, b.Sound(played, 80, 2));
    }

    /// <summary>A chord on the circle of fifths: its place (0 at the top, clockwise), its name, whether it belongs to
    /// the key (then its numeral) and whether it is the key's tonic chord.</summary>
    public readonly record struct WheelChord(int Place, ChordSymbol Chord, string Name, bool InKey, bool Tonic, string Numeral);

    /// <summary>
    /// The circle of fifths around <paramref name="key"/>: per place a major chord outside and its relative minor inside,
    /// each named as its own key spells it (F♯ or G♭ at the bottom as the key's side of the circle does).
    /// </summary>
    public static IReadOnlyList<WheelChord> Wheel(MusicalKey key)
    {
        var major = key.Minor ? key.Relative : key;
        var own = Harmony.ChordsOf(key);
        var list = new List<WheelChord>(24);
        for (var place = 0; place < 12; place++)
        {
            for (var ring = 0; ring < 2; ring++)
            {
                var minor = ring == 1;
                var pc = Harmony.Fifths[place];
                var root = minor ? (pc + 9) % 12 : pc;
                var chord = new ChordSymbol(root, ChordQuality.Triad(minor));
                var inKey = Array.IndexOf(own, chord) >= 0;
                var flats = new MusicalKey(root, minor).PrefersFlats || (!minor && root == 6 && major.PrefersFlats);
                list.Add(new WheelChord(place, chord, Notes.PitchClass(root, flats, signs: true) + (minor ? "m" : ""), inKey,
                    chord.Root == key.Tonic && minor == key.Minor, inKey ? key.Numeral(chord) : ""));
            }
        }

        return list;
    }

    private static readonly string[] SharpOrder = ["F♯", "C♯", "G♯", "D♯", "A♯", "E♯", "B♯"], FlatOrder = ["B♭", "E♭", "A♭", "D♭", "G♭", "C♭", "F♭"];

    /// <summary>The sharps or flats of the key's signature, in the order they are written (F♯ C♯ ...; B♭ E♭ ...).</summary>
    public static IReadOnlyList<string> SignatureNotes(MusicalKey key)
    {
        var n = Harmony.Signature(key);
        return (n >= 0 ? SharpOrder : FlatOrder)[..Math.Abs(n)];
    }

    /// <summary>A signature of <paramref name="n"/> sharps (negative: flats) in a lesson's words: "2 sharps", "1 flat", "no sharps or flats".</summary>
    public static string SignatureCount(int n)
    {
        if (n == 0) return "no sharps or flats";
        var count = Math.Abs(n);
        return $"{count} {(n > 0 ? count == 1 ? "sharp" : "sharps" : count == 1 ? "flat" : "flats")}";
    }
}
