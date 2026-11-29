using Fretbuzz.Music;
using Fretbuzz.Songs;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 8: seventh chords and beyond (docs/learn.md §4, T8). Shapes are worked out for the tuning: closed shapes
/// rooted on a given string, shells (root, third, seventh), triads on the top three strings and drop-2 voicings on four
/// neighbouring strings are searched for, not written down. On a bass the exercises play the roots and the boxes are a
/// guitar's (the lessons say so). Quizzes answered by playing ask only for kinds the chord listener knows
/// (<see cref="ChordQuality.Common"/>); the rest are chosen or heard.
/// </summary>
internal static class T8
{
    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>A chord's name as written in the lessons: "Bm7♭5", "E7♯9".</summary>
    internal static string Pretty(string name) => name.Replace("b5", "♭5").Replace("#9", "♯9").Replace("b9", "♭9");

    internal static string Pretty(ChordSymbol chord, bool flats = false) => Pretty(chord.Name(flats));

    /// <summary>Chord boxes with the lessons' names, easiest fingering each, and their sound (on a bass: a guitar's).</summary>
    private static ChordFigure Boxes(LessonBuilder b, params string[] names)
    {
        var c = SoundContext(b.Context);
        return Figure(b, names.Select(n => (Pretty(n), Shape(c, Chord(n)))));
    }

    /// <summary>A figure of given shapes with a sound that strikes exactly them, one after the other.</summary>
    private static ChordFigure Figure(LessonBuilder b, IEnumerable<(string Name, ChordFingering? Shape)> shapes, double bpm = 70, double beats = 3)
    {
        var list = shapes.Where(x => x.Shape is not null).Select(x => (x.Name, x.Shape!)).ToList();
        var chart = new ChartBuilder(SoundContext(b.Context), bpm, countInBars: 0);
        for (var i = 0; i < list.Count; i++) chart.Chord(i * beats, list[i].Name, list[i].Item2.Frets, list[i].Item2.Fingers, beats);
        return new ChordFigure(list, list.Count > 0 ? b.Sound(chart) : null);
    }

    /// <summary>
    /// <paramref name="chord"/> as a closed shape (no open strings) with its root lowest, on string <paramref name="s"/>,
    /// as low on the neck as there is one; null when there is none within reach.
    /// </summary>
    internal static ChordFingering? Rooted(LessonContext c, ChordSymbol chord, int s)
    {
        if (c.IsBass || s >= c.Strings) return null;
        return ChordFingerings.For(chord, c.AsTuning, 16)
            .Where(f => Array.FindIndex(f.Frets, x => x >= 0) == s && !f.Frets.Contains(0) && f.Frets.Max() <= 15)
            .OrderBy(f => f.Position).FirstOrDefault();
    }

    /// <summary>
    /// One note of <paramref name="chord"/> per string from string <paramref name="from"/> up, the tones in
    /// <paramref name="tones"/> order (half steps above the root, lowest string first), within four frets, no open
    /// strings, as low as it goes from fret <paramref name="minFret"/>; null when the strings don't allow it.
    /// </summary>
    internal static ChordFingering? Stack(LessonContext c, ChordSymbol chord, int from, int[] tones, int minFret = 1)
    {
        if (c.IsBass || from < 0 || from + tones.Length > c.Strings) return null;
        for (var p = minFret; p <= 12; p++)
        {
            var frets = Enumerable.Repeat(-1, c.Strings).ToArray();
            var ok = true;
            for (var k = 0; k < tones.Length && ok; k++)
            {
                var s = from + k;
                var pc = (chord.Root + tones[k]) % 12;
                var f = Enumerable.Range(p, 4).FirstOrDefault(x => (c.Tuning[s] + x) % 12 == pc, -1);
                ok = f >= 0;
                frets[s] = f;
            }
            if (!ok || frets.Where(x => x >= 0).Min() != p) continue;
            var fingers = new int[c.Strings];
            if (ChordFingerings.Assign(frets, fingers)) return new ChordFingering(frets, fingers);
        }
        return null;
    }

    /// <summary>The third and seventh of a seventh chord (half steps above the root).</summary>
    private static (int Third, int Seventh) ThirdSeventh(ChordSymbol chord) =>
        (chord.Quality.Has(3) && !chord.Quality.Has(4) ? 3 : 4, chord.Quality.Has(11) ? 11 : chord.Quality.Has(9) && !chord.Quality.Has(10) ? 9 : 10);

    /// <summary>A shell: root on string <paramref name="s"/>, third and seventh on the next two strings (whichever order lies lower).</summary>
    internal static ChordFingering? Shell(LessonContext c, ChordSymbol chord, int s)
    {
        var (third, seventh) = ThirdSeventh(chord);
        var a = Stack(c, chord, s, [0, third, seventh]);
        var b = Stack(c, chord, s, [0, seventh, third]);
        return a is null ? b : b is null ? a : a.Position <= b.Position ? a : b;
    }

    /// <summary>A drop-2 voicing in root position: root, fifth, seventh, third on four neighbouring strings from <paramref name="s"/>.</summary>
    internal static ChordFingering? Drop2(LessonContext c, ChordSymbol chord, int s)
    {
        var (third, seventh) = ThirdSeventh(chord);
        var fifth = chord.Quality.Has(6) && !chord.Quality.Has(7) ? 6 : 7;
        return Stack(c, chord, s, [0, fifth, seventh, third]);
    }

    /// <summary>The middle four strings (on six: the second to the fifth), where drop-2 voicings sit.</summary>
    private static int Middle(LessonContext c) => Math.Max(0, c.Strings >= 6 ? c.Strings - 5 : c.Strings - 4);

    /// <summary>The kinds, by the words the ear quizzes use for them (shared with E2.2).</summary>
    private static readonly Dictionary<string, string> KindWords = new()
    {
        ["7"] = "Dominant 7", ["maj7"] = "Major 7", ["m7"] = "Minor 7", ["m7b5"] = "Half-diminished", ["dim7"] = "Diminished 7",
        ["6"] = "Major 6", ["add9"] = "Add 9", ["sus4"] = "Sus4", ["sus2"] = "Sus2", ["9"] = "Dominant 9", ["m9"] = "Minor 9",
        ["maj9"] = "Major 9", ["7#9"] = "7♯9", ["7b9"] = "7♭9",
    };

    private static Question ByEar(LessonBuilder b, Random random, params string[] kinds) =>
        T4.KindByEar(b, random, kinds, [.. kinds.Select(k => KindWords[k])]);

    /// <summary>Roots the quizzes use: the common keys' roots.</summary>
    private static readonly int[] Roots = [0, 2, 4, 5, 7, 9, 10];

    /// <summary>"Which notes make X?": the chord's spelled notes against the same root's other kinds.</summary>
    private static Question NotesQuiz(LessonBuilder b, Random random, string[] kinds)
    {
        var root = Roots[random.Next(Roots.Length)];
        var kind = random.Next(kinds.Length);
        var chord = new ChordSymbol(root, ChordQuality.Find(kinds[kind])!);
        var flats = new MusicalKey(root, chord.Quality.IsMinor).PrefersFlats;
        var right = Text.Of(Reference.ChordNotes(chord));
        var wrong = kinds.Where((_, i) => i != kind).OrderBy(_ => random.Next()).Take(3)
            .Select(k => Text.Of(Reference.ChordNotes(new ChordSymbol(root, ChordQuality.Find(k)!))));
        var (options, correct) = Shuffle(random, right, wrong);
        return new Question(b.Ask("notes", "Which notes make {chord}?", Arg("chord", Pretty(chord, flats))), new Choose(options, correct));
    }

    /// <summary>A play question: chord <paramref name="chord"/>, any voicing, with the easiest shape shown.</summary>
    private static Question Play(LessonBuilder b, ChordSymbol chord) =>
        new(b.Ask("play", "Play {chord}, any voicing.", Arg("chord", Pretty(chord))), new PlayChord(chord, Shape(b.Context, chord)));

    /// <summary>On a bass: what the lesson's chords mean for the player (they play the roots).</summary>
    private static IEnumerable<Step> OnBass(LessonBuilder b) => b.Context.IsBass
        ?
        [
            b.Read("bass", "On a bass",
                "These are a guitarist's chords: the boxes show a guitar. On a bass you play their roots, as the exercises here do; " +
                "knowing the kind tells you which notes sound good on top of the root."),
        ]
        : [];

    /// <summary>The chords one bar each with a strum <paramref name="pattern"/>, in the shapes given (on a bass: their roots).</summary>
    private static ChartBuilder Voiced(LessonBuilder b, double bpm, IEnumerable<(ChordSymbol Chord, ChordFingering? Shape)> bars, double[] pattern)
    {
        var chart = b.Chart(bpm);
        var bar = 0;
        foreach (var (chord, shape) in bars)
        {
            for (var i = 0; i < pattern.Length; i++)
            {
                var beat = bar * 4 + pattern[i];
                var next = i + 1 < pattern.Length ? pattern[i + 1] : 4;
                var stroke = Math.Abs(pattern[i] - Math.Round(pattern[i])) < 1e-6 ? Stroke.Down : Stroke.Up;
                if (shape is not null && !b.Context.IsBass) chart.Chord(beat, Pretty(chord), shape.Frets, shape.Fingers, next - pattern[i], stroke);
                else chart.Chord(beat, chord, next - pattern[i], stroke);
            }
            bar++;
        }
        return chart;
    }

    // ---- T8.1 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> ThreeSevenths(LessonBuilder b)
    {
        var c = b.Context;
        var s = SoundContext(c);
        var g = new MusicalKey(7, false);
        var prog = T6.Prog(g, "Imaj7 vi7 ii7 V7");
        var chart = T6.Changes(b, 70, 2, [prog]);
        // Closed shapes with the root on the two lowest strings: G on the lowest, C on the next.
        // (A maj7 rooted low skips a string in its barre form; the four-string voicing stands in for it.)
        var low = new[] { "G7", "Gmaj7", "Gm7" }.Select(n => (Pretty(n), Rooted(s, Chord(n), 0) ?? Drop2(s, Chord(n), 0)));
        var next = new[] { "C7", "Cmaj7", "Cm7" }.Select(n => (Pretty(n), Rooted(s, Chord(n), 1) ?? Drop2(s, Chord(n), 1)));
        string[] playable = ["7", "maj7", "m7"];
        return
        [
            b.Read("sound", "Three sevenths",
                "Add a seventh to a triad and it gets a colour of its own. The dominant 7 (a major chord with a minor seventh) is " +
                "bluesy and restless; maj7 (a major seventh on a major chord) is soft and dreamy; m7 (a minor seventh on a minor " +
                "chord) is mellow.\n\nHear A7, Amaj7 and Am7.",
                Boxes(b, "A7", "Amaj7", "Am7")),
            b.Read("job", "The dominant's job",
                "The dominant 7 lives on the V of a key, and it wants to go home: its third and seventh are a tritone apart, and " +
                "they lean into the root and third of the I. Hear E7 resolve to A.",
                Boxes(b, "E7", "A")),
            b.Read("shapes", "Shapes that move",
                "Closed shapes (no open strings) move anywhere: the root names the chord. Here, with the root on the {r0} string: " +
                "G7, Gmaj7, Gm7; on the {r1} string: C7, Cmaj7, Cm7.",
                Figure(b, low.Concat(next)), Arg("r0", s.StringName(0)), Arg("r1", s.StringName(1))),
            .. OnBass(b),
            b.Watch("watch", "Sevenths in G", "Gmaj7, Em7, Am7, D7: a bar each, twice. The D7 pulls back to Gmaj7.", b.Exercise(chart, T6.Numerals)),
            b.Try("try", "Your turn", "Gmaj7, Em7, Am7 and D7, a bar each, twice.", b.Exercise(chart, T6.Numerals)),
            b.Quiz("ear", "Which seventh?", "A seventh chord is played on a random root. Which kind is it?", 8, (random, i) => ByEar(b, random, "7", "maj7", "m7")),
            c.IsBass
                ? b.Quiz("notes", "Which notes?", "The notes of a seventh chord, from the root up.", 6, (random, i) => NotesQuiz(b, random, ["7", "maj7", "m7"]))
                : b.Quiz("play", "Play it", "Play the chord named, any voicing.", 6, (random, i) =>
                    Play(b, new ChordSymbol(Roots[random.Next(Roots.Length)], ChordQuality.Find(playable[random.Next(playable.Length)])!))),
        ];
    }

    // ---- T8.2 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> HalfDiminished(LessonBuilder b)
    {
        var am = new MusicalKey(9, true);
        var prog = new[] { Chord("Bm7b5"), Chord("E7"), Chord("Am"), Chord("Am") };
        var chart = T6.Changes(b, 70, 2, [prog]);
        return
        [
            b.Read("what", "Two diminished sevenths",
                "Half-diminished, m7♭5 (written ø7): a diminished triad with a minor seventh, 1 ♭3 ♭5 ♭7. It is the vii of a major " +
                "key and the ii of a minor one.\n\nFully diminished, dim7 (°7): 1 ♭3 ♭5 and a seventh lowered twice (it sounds as a " +
                "6). Every step is a minor third, so the shape repeats every three frets.\n\nHear Bm7♭5, then Bdim7.",
                Boxes(b, "Bm7b5", "Bdim7")),
            b.Read("minor", "The minor ii–V–i",
                "In a minor key the ii is half-diminished and the V borrows a major third: iiø7–V7–i. In A minor: Bm7♭5–E7–Am. Hear it.",
                Boxes(b, "Bm7b5", "E7", "Am")),
            b.Read("leading", "Leading in",
                "A dim7 a half step below a chord leads into it, like a V7 with its root left out: G♯dim7 to Am. Hear it.",
                Boxes(b, "G#dim7", "Am")),
            .. OnBass(b),
            b.Watch("watch", "ii–V–i in A minor", "Bm7♭5, E7, then Am for two bars; twice.", b.Exercise(chart, T6.Numerals)),
            b.Try("try", "Your turn", "Bm7♭5, E7, Am: hear the E7 pull into the Am.", b.Exercise(chart, T6.Numerals)),
            b.Quiz("ear", "Which kind?", "A chord is played on a random root. Which kind is it?", 8, (random, i) => ByEar(b, random, "m7b5", "dim7", "m7")),
            b.Quiz("same", "Every three frets", "A dim7 has the same notes as the dim7s three, six and nine half steps up.", 6, (random, i) =>
            {
                var root = random.Next(12);
                string Name(int pc) => Notes.PitchClass(pc, pc is 3 or 8 or 10, signs: true) + "dim7";
                var right = Text.Of(Name((root + 3) % 12));
                var wrong = new[] { 1, 2, 5 }.Select(d => Text.Of(Name((root + d) % 12)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("same", "Which chord has the same notes as {chord}?", Arg("chord", Name(root))), new Choose(options, correct));
            }),
        ];
    }

    // ---- T8.3 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> KeyInSevenths(LessonBuilder b)
    {
        var key = new MusicalKey(0, false);
        var g = new MusicalKey(7, false);
        var chords = Harmony.ChordsOf(key, sevenths: true);
        string Names(MusicalKey k, IEnumerable<ChordSymbol> list) => string.Join(" ", list.Select(ch => Pretty(T6.Named(k, ch))));
        var all = T6.Changes(b, 70, 1, [[.. chords, chords[0]]]);
        var twoFive = T6.Changes(b, 70, 2, [T6.Prog(key, "ii7 V7 Imaj7 Imaj7"), T6.Prog(g, "ii7 V7 Imaj7 Imaj7")]);
        int[] easy = [0, 7, 2, 5, 9];
        return
        [
            b.Read("stack", "Four notes on every degree",
                "Stack one more third on each chord of a key and you get its sevenths. In a major key: Imaj7 ii7 iii7 IVmaj7 V7 vi7 " +
                "viiø7. Only the V is a dominant 7.\n\nIn C: {chords}. Hear them up the scale.",
                Figure(b, chords.Select(ch => (Pretty(T6.Named(key, ch)), Shape(SoundContext(b.Context), ch)))),
                Arg("chords", Names(key, chords))),
            b.Read("twofive", "ii7–V7–Imaj7",
                "The progression jazz is built on, and many soul and pop songs too: Dm7–G7–Cmaj7 in C. The bass falls by fifths, " +
                "each chord leading into the next. Hear it.",
                Boxes(b, "Dm7", "G7", "Cmaj7")),
            .. OnBass(b),
            b.Watch("watch", "The key of C in sevenths", "Each seventh chord of C for a bar, up the scale and home to Cmaj7.", b.Exercise(all, T6.Numerals)),
            b.Try("try", "ii–V–I in two keys", "Dm7, G7, Cmaj7 in C, then Am7, D7, Gmaj7 in G; the I for two bars, each key twice.", b.Exercise(twoFive, T6.Numerals)),
            b.Quiz("which", "Which seventh chord?", "Count up the key: maj7 on 1 and 4, m7 on 2, 3 and 6, 7 on 5, ø7 on 7.", 8, (random, i) =>
            {
                var k = new MusicalKey(easy[random.Next(easy.Length)], false);
                var sevenths = Harmony.ChordsOf(k, sevenths: true);
                var d = random.Next(7);
                var right = Text.Of(Pretty(T6.Named(k, sevenths[d])));
                // Wrong: the same root as another kind of seventh, and two other chords of the key.
                string[] kinds = ["maj7", "m7", "7", "m7b5"];
                var other = kinds.First(x => x != sevenths[d].Quality.Suffix);
                var wrong = new[] { Text.Of(Pretty(T6.Named(k, new ChordSymbol(sevenths[d].Root, ChordQuality.Find(other)!)))) }
                    .Concat(sevenths.Where((_, x) => x != d).OrderBy(_ => random.Next()).Take(2).Select(ch => Text.Of(Pretty(T6.Named(k, ch)))));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "What is seventh chord {n} in {key}?", Arg("n", d + 1), Arg("key", k.Name())), new Choose(options, correct));
            }),
        ];
    }

    // ---- T8.4 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Colours(LessonBuilder b)
    {
        var c = b.Context;
        var prog = new[] { Chord("G"), Chord("Cadd9"), Chord("Dsus4"), Chord("D") };
        var chart = T6.Changes(b, 76, 2, [prog], [0, 1, 1.5, 2.5, 3]);
        string[] playable = ["Dsus4", "Dsus2", "Asus4", "Asus2", "Esus4", "Gsus4", "Csus2"];
        return
        [
            b.Read("six", "Sixths",
                "A 6 adds the sixth note of the scale on top: 1 3 5 6. C6 is sweet and a little old-fashioned; Am6 (1 ♭3 5 6) is " +
                "dark and mysterious. A 6 has no seventh, so it doesn't want to move like a 7 does.\n\nHear C6, then Am6.",
                Boxes(b, "C6", "Am6")),
            b.Read("add9", "Add 9",
                "add9 puts the ninth (the 2, an octave up) on a triad without a seventh: bright and open, the sound of a lot of " +
                "acoustic rock. Cadd9 next to G is a classic.\n\nHear Cadd9, then Emadd9.",
                Boxes(b, "Cadd9", "Emadd9")),
            b.Read("sus", "Suspended",
                "A sus chord leaves the third out: sus4 takes the 4 instead, sus2 the 2. With no third it is neither major nor minor, " +
                "and a sus4 wants to fall back to the third. 7sus4 does the same over a dominant 7.\n\nHear Dsus4 to D, then A7sus4 to A7.",
                Boxes(b, "Dsus4", "D", "A7sus4", "A7")),
            .. OnBass(b),
            b.Watch("watch", "A rock change", "G, Cadd9, Dsus4, D: a bar each, twice.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "G, Cadd9, Dsus4, D. Between Dsus4 and D only one finger moves.", b.Exercise(chart, Chords)),
            b.Quiz("ear", "Which colour?", "A chord is played on a random root. Which kind is it?", 8, (random, i) => ByEar(b, random, "6", "add9", "sus4", "sus2")),
            c.IsBass
                ? b.Quiz("notes", "Which notes?", "The notes of the chord, from the root up.", 6, (random, i) => NotesQuiz(b, random, ["6", "add9", "sus4", "sus2"]))
                : b.Quiz("play", "Play it", "Play the sus chord named, any voicing.", 6, (random, i) => Play(b, Chord(playable[random.Next(playable.Length)]))),
        ];
    }

    // ---- T8.5 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Ninths(LessonBuilder b)
    {
        var s = SoundContext(b.Context);
        var d9 = Chord("D9");
        var g9 = Chord("G9");
        // The funk shape: root, 3, ♭7, 9 on four strings from the second-lowest.
        ChordFingering? Funk(ChordSymbol ch) => Stack(s, ch, 1, [0, 4, 10, 2]) ?? Rooted(s, ch, 1) ?? Shape(s, ch, true);
        // Funk: closed 9 shapes, short stabs on the sixteenths.
        double[] funk = [0, 0.5, 1.5, 2, 2.75, 3.5];
        var chart = Voiced(b, 90, [(d9, Funk(d9)), (d9, Funk(d9)), (g9, Funk(g9)), (d9, Funk(d9))], funk);
        return
        [
            b.Read("what", "Past the seventh",
                "Keep stacking thirds past the seventh and you reach the 9, the 11 and the 13: the 2, 4 and 6 an octave up. A 9 " +
                "chord is a 7 with the 9 on top; an 11 adds the 11 too, a 13 the 13.\n\nHear C9, then C13.",
                Boxes(b, "C9", "C13")),
            b.Read("leave", "What to leave out",
                "Six notes don't fit under four fingers, and they'd blur. Players leave out the fifth first; in a 13, the 9 and the " +
                "11 as well (root, 3, ♭7, 13 is enough); in an 11, the 3, which clashes with the 11. What stays: the root, the " +
                "seventh, the colour note on top, and the third unless it clashes."),
            b.Read("minor", "Minor 9 and major 9",
                "The same on the other sevenths: m9 is an m7 with the 9 (smooth, soul), maj9 a maj7 with the 9 (lush). Hear Am9, then Fmaj9.",
                Boxes(b, "Am9", "Fmaj9")),
            b.Read("funk", "The funk 9",
                "A dominant 9 in a closed shape, struck short and muted between hits, is the funk guitarist's chord. Hear D9 with its " +
                "root on the {r1} string.",
                Figure(b, [("D9", Funk(d9))]), Arg("r1", s.StringName(1))),
            .. OnBass(b),
            b.Watch("watch", "A funk vamp", "D9 for two bars, G9 for one, D9 again: short stabs on the sixteenths.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "D9, D9, G9, D9: keep the strums short and the hand moving.", b.Exercise(chart, Chords)),
            b.Quiz("ear", "Which ninth?", "A ninth chord is played on a random root. Which kind is it?", 8, (random, i) => ByEar(b, random, "9", "m9", "maj9")),
            b.Quiz("notes", "Which notes?", "The notes of the chord, from the root up (the 9 is written as the 2, the 13 as the 6).", 6,
                (random, i) => NotesQuiz(b, random, ["9", "m9", "maj9", "13"])),
        ];
    }

    // ---- T8.6 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Voicings(LessonBuilder b)
    {
        var c = b.Context;
        var s = SoundContext(c);
        var key = new MusicalKey(0, false);
        var prog = T6.Prog(key, "ii7 V7 Imaj7 Imaj7");
        var middle = Middle(s);
        // Shells: the root on the lowest string, or the next where that doesn't fit.
        ChordFingering? ShellOf(ChordSymbol ch) => Shell(s, ch, 0) ?? Shell(s, ch, 1);
        var easy = prog.Select(ch => (ch, Shape(s, ch)));
        var shells = prog.Select(ch => (ch, ShellOf(ch) ?? Shape(s, ch, true)));
        var drops = prog.Select(ch => (ch, Drop2(s, ch, middle) ?? Shape(s, ch, true)));
        var chart = Voiced(b, 70, easy.Concat(shells).Concat(drops), [0, 2]);
        // Triads on the top three strings: C, then with E lowest, then with G lowest.
        var top = s.Strings - 3;
        var cMajor = Chord("C");
        (string, ChordFingering?)[] triads =
        [
            ("C", Stack(s, cMajor, top, [0, 4, 7])), ("C/E", Stack(s, cMajor, top, [4, 7, 0])), ("C/G", Stack(s, cMajor, top, [7, 0, 4])),
        ];
        var g7 = Chord("G7");
        var cmaj7 = Chord("Cmaj7");
        string[] kinds = ["7", "maj7", "m7"];
        return
        [
            b.Read("what", "The same chord, many ways",
                "A voicing is which notes of a chord you play, and in what order from low to high. A Cmaj7 can be five strings near " +
                "the nut or three notes high on the neck: the same chord, a different weight. Choosing voicings is how players stay " +
                "out of each other's way."),
            b.Read("shells", "Shells",
                "A shell is the root, the third and the seventh, nothing else: the third says major or minor, the seventh which " +
                "seventh. Light, and easy to move. Hear G7 and Cmaj7 as shells, the root on the low string.",
                Figure(b, [("G7", ShellOf(g7)), ("Cmaj7", ShellOf(cmaj7))])),
            b.Read("triads", "Triads on three strings",
                "On the top three strings a triad fits under three fingers, in three orders: the root lowest, the third lowest, the " +
                "fifth lowest. Each sits higher up the neck than the one before. Hear C, C/E and C/G.",
                Figure(b, triads)),
            b.Read("drop2", "Four strings, one note each",
                "Four neighbouring strings, one chord tone on each: root, fifth, seventh, third from low to high. Jazz players call " +
                "it drop-2 (the second note from the top of a close chord dropped an octave). Hear G7 and Cmaj7 this way.",
                Figure(b, [("G7", Drop2(s, g7, middle)), ("Cmaj7", Drop2(s, cmaj7, middle))])),
            .. OnBass(b),
            b.Watch("watch", "One progression, three places", "Dm7, G7, Cmaj7 three times: easy shapes, then shells, then four-string voicings.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "ii–V–I in C in three voicings. Listen to how the weight changes.", b.Exercise(chart, Chords)),
            b.Quiz("shell", "What a shell keeps", "A shell is root, third and seventh. Which notes are the chord's shell?", 6, (random, i) =>
            {
                var root = Roots[random.Next(Roots.Length)];
                var chord = new ChordSymbol(root, ChordQuality.Find(kinds[random.Next(kinds.Length)])!);
                var flats = new MusicalKey(root, chord.Quality.IsMinor).PrefersFlats;
                var (third, seventh) = ThirdSeventh(chord);
                string Spell(params int[] tones) => string.Join("  ", tones.Select(t => Notes.PitchClass(root + t, flats, signs: true)));
                var right = Text.Of(Spell(0, third, seventh));
                Text[] wrong = [Text.Of(Spell(0, 7, seventh)), Text.Of(Spell(0, third, 7)), Text.Of(Spell(third, 7, seventh))];
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("shell", "The shell of {chord}?", Arg("chord", Pretty(chord, flats))), new Choose(options, correct));
            }),
        ];
    }

    // ---- T8.7 ---------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Altered(LessonBuilder b)
    {
        var s = SoundContext(b.Context);
        var e = Chord("E7#9");
        // Root, 3, ♭7, ♯9 on four strings from the second-lowest: the fifth left out.
        var eShape = Stack(s, e, 1, [0, 4, 10, 3]) ?? Rooted(s, e, 1) ?? Shape(s, e, true);
        var eFlat9 = Chord("E7b9");
        var am = Chord("Am");
        double[] stabs = [0, 1.5, 2.5, 3];
        var chart = Voiced(b, 80, [(e, eShape), (e, eShape), (eFlat9, Shape(s, eFlat9)), (am, Shape(s, am))], stabs);
        return
        [
            b.Read("sharp9", "The 7♯9",
                "A dominant 7 with a ♯9 on top: the ♯9 is the minor third an octave up, sounding against the major third below it. " +
                "Major and minor at once: the sound of blues-rock and funk, often called the Hendrix chord.\n\nHear E7♯9 in its usual " +
                "shape: the root on the {r1} string, the fifth left out.",
                Figure(b, [("E7♯9", eShape)]), Arg("r1", s.StringName(1))),
            b.Read("flat9", "The 7♭9",
                "A dominant 7 with a ♭9, a half step above the root an octave up: darker and tenser. It mostly sits on the V of a minor " +
                "key and falls into the i. Hear E7♭9 resolve to Am.",
                Boxes(b, "E7b9", "Am")),
            b.Read("where", "Where they go",
                "Altered chords are dominants with extra tension: the ♯9 and ♭9 (and the ♯5, ♭5 jazz adds) only make sense where a V7 " +
                "would be, or as a one-chord vamp. They resolve like any V7: the tension is there to be let go."),
            .. OnBass(b),
            b.Watch("watch", "E7♯9", "E7♯9 for two bars, then E7♭9 into Am, stabbed.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "E7♯9, E7♯9, E7♭9, Am: short, hard stabs.", b.Exercise(chart, Chords)),
            b.Quiz("ear", "Which dominant?", "A dominant chord is played on a random root. Plain, ♯9 or ♭9?", 8, (random, i) => ByEar(b, random, "7", "7#9", "7b9")),
            b.Quiz("notes", "Which notes?", "The notes of the chord, from the root up (the ♯9 and ♭9 are written as the ♭3 and ♭2).", 6,
                (random, i) => NotesQuiz(b, random, ["7", "7#9", "7b9", "9"])),
        ];
    }
}
