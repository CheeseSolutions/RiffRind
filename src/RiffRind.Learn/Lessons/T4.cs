using RiffRind.Learn.Guitar;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Theory unit 4: chord basics (docs/learn.md §4, T4). Chords are fingered for the player's tuning by
/// <see cref="ChordFingerings"/>; on a bass the chord exercises play the roots and the reading is the same.
/// </summary>
internal static class T4
{
    /// <summary>A strummed chord per bar (4 beats each, down on every beat), <paramref name="times"/> round.</summary>
    private static GuitarChartBuilder Changes(LessonBuilder b, double bpm, int times, bool barre, params string[] names)
    {
        var chart = b.Guitar.Chart(bpm);
        var bar = 0;
        for (var k = 0; k < times; k++)
        {
            foreach (var name in names)
                Strum(chart, bar++, 1, Chord(name), [0, 1, 2, 3], barre: barre);
        }

        return chart;
    }

    /// <summary>A quiz: a chord name to play, any voicing; the easiest box shown after a miss.</summary>
    private static QuizStep PlayChords(LessonBuilder b, string name, string title, string body, string[] chords, bool barre = false)
    {
        var c = b.Guitar;
        var order = chords;
        return b.Quiz(name, title, body, chords.Length, (random, i) =>
        {
            // Every chord once, in an order shuffled when the quiz starts (questions are asked from 0 up).
            if (i == 0) order = [.. chords.Shuffled(random)];
            var chord = Chord(order[i % order.Length]);
            return new Question(b.Ask("play", "Play {chord}.", Arg("chord", chord.Name())), new PlayChord(chord, Shape(c, chord, barre)));
        });
    }

    /// <summary>An ear question: a chord of one of <paramref name="qualities"/> played on a random root; choose its kind.</summary>
    internal static Question KindByEar(LessonBuilder b, Random random, string[] qualities, string[] words)
    {
        var k = random.Next(qualities.Length);
        var root = random.Next(12);
        var chord = new ChordSymbol(root, ChordQuality.Find(qualities[k])!);
        var options = words.Select((w, i) => b.Shared("kind." + (qualities[i].Length == 0 ? "major" : qualities[i]), w)).ToArray();
        return new Question(b.Shared("q.kind", "What kind of chord is it?"), new Choose(options, k), b.Sound([chord], 70, 3), Ear: true);
    }

    /// <summary>The chord's notes one after the other from the root up, then together.</summary>
    private static Songs.Song Stacked(LessonBuilder b, params (int String, int Fret)[] notes)
    {
        var chart = b.Guitar.Phrase(70);
        for (var i = 0; i < notes.Length; i++) chart.Note(i, notes[i].String, notes[i].Fret, notes.Length + 0.5 - i);
        foreach (var (s, f) in notes) chart.Note(notes.Length + 1, s, f, 3);
        return chart.Build(b.LessonId, "");
    }

    public static IReadOnlyList<Step> Triads(LessonBuilder b)
    {
        var c = b.Guitar;
        var r = Enumerable.Range(0, c.Strings - 1).FirstOrDefault(x => c.Tuning[x + 1] - c.Tuning[x] == 5);
        var f = c.FretOf(r, 0, 1); // C
        var e = (r, f + 4);
        var g = (r + 1, c.Pitch(r, f) + 7 - c.Tuning[r + 1]);
        var chart = b.Guitar.Chart(70);
        chart.Note(0, r, f, 1).Note(1, e.r, e.Item2, 1).Note(2, g.Item1, g.Item2, 2);
        chart.Chord(4, Chord("C"), 4);
        var gf = c.FretOf(r, 7, 1);
        chart.Note(8, r, gf, 1).Note(9, r, gf + 4, 1).Note(10, r + 1, c.Pitch(r, gf) + 7 - c.Tuning[r + 1], 2);
        chart.Chord(12, Chord("G"), 4);
        return
        [
            b.Read("stack", "Stacked thirds",
                "A chord is three or more notes sounding together. The basic chord, the triad, is built by stacking thirds: a root, " +
                "the third above it and the fifth above that.\n\n" +
                "C major is C, E and G: C up a major third to E, E up a minor third to G.",
                new NeckFigure(7, [new FigureDot(r, f, "C", DotKind.Root), new FigureDot(e.r, e.Item2, "E"), new FigureDot(g.Item1, g.Item2, "G")], Lit: [r, r + 1],
                    Sound: Stacked(b, (r, f), e, g))),
            b.Read("names", "Root, third, fifth",
                "Each note of a triad has a job. The root names the chord. The third decides major or minor (the next lesson). The " +
                "fifth makes it solid.\n\n" +
                "A chord shape on the {instrument} plays these three notes, some of them twice in different octaves.",
                c.IsBass ? null : Boxes(b, "C", "G")),
            b.Watch("watch", "Build it, then strum it", "C, E, G one by one, then a C chord; the same for G (G, B, D).", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Build each triad note by note, then strum the chord.", b.Exercise(chart, Chords)),
            b.Quiz("quiz", "Which notes?", "Choose the notes of the triad.", 6, (random, i) =>
            {
                var root = random.Next(12);
                var minor = random.Next(2) == 1;
                var key = new MusicalKey(root, minor);
                var flats = key.PrefersFlats;
                string Name(int pc) => Notes.PitchClass(pc, flats, signs: true);
                string Triad(int third) => $"{Name(root)} {Name(root + third)} {Name(root + 7)}";
                var right = Text.Of(Triad(minor ? 3 : 4));
                var wrong = new[] { Text.Of(Triad(minor ? 4 : 3)), Text.Of($"{Name(root)} {Name(root + 5)} {Name(root + 7)}"), Text.Of($"{Name(root)} {Name(root + 4)} {Name(root + 8)}") };
                var (options, correct) = Shuffle(random, right, wrong);
                var chord = new ChordSymbol(root, ChordQuality.Triad(minor));
                return new Question(b.Ask("notes", "Which notes make {chord}?", Arg("chord", chord.Name(flats))), new Choose(options, correct));
            }),
        ];
    }

    public static IReadOnlyList<Step> MajorMinor(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = Changes(b, 70, 2, false, "E", "Em", "A", "Am");
        return
        [
            b.Read("third", "One note apart",
                "Major and minor triads differ in one note: the third. A major third (4 half steps) above the root makes a major " +
                "chord, bright and settled. A minor third (3) makes a minor chord, darker and sadder.\n\n" +
                "A chord name with nothing after the letter is major (E); a small m means minor (Em).",
                c.IsBass ? null : Boxes(b, "E", "Em")),
            b.Read("pairs", "Pairs to switch",
                "On the {instrument} the change is often one finger: E to Em lifts one finger, A to Am moves one. Listen to the " +
                "colour change while everything else stays.",
                c.IsBass ? null : Boxes(b, "A", "Am", "D", "Dm")),
            b.Watch("watch", "Major, minor", "E, Em, A, Am, a bar each. Listen for the bright and the dark.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Switch between the major and minor chords.", b.Exercise(chart, Chords)),
            b.Quiz("ear", "Major or minor?", "A chord is played. Is it major or minor? Hear it again as often as you like.", 8,
                (random, i) => KindByEar(b, random, ["", "m"], ["Major", "Minor"])),
        ];
    }

    public static IReadOnlyList<Step> ChordNames(LessonBuilder b)
    {
        var c = b.Guitar;
        string[] playable = ["C", "Am", "G", "D", "E", "Em", "A", "Dm", "E5", "A5"];
        return
        [
            b.Read("parts", "What a chord name says",
                "A chord name is the root and then what kind it is. The letter is the root. After it: nothing (major), m (minor), " +
                "5 (power chord), 7, maj7, m7 (sevenths), sus2, sus4 (suspended), dim, aug.\n\n" +
                "After a slash comes the bass note: C/G is a C chord with G lowest.",
                c.IsBass ? null : Boxes(b, "C", "Cm", "C7", "Cmaj7")),
            b.Read("table", "The common kinds",
                "C: major (root, major third, fifth)\nCm: minor (root, minor third, fifth)\nC5: power chord (root and fifth)\n" +
                "C7: dominant seventh (major with a minor seventh)\nCmaj7: major seventh (major with a major seventh)\n" +
                "Cm7: minor seventh (minor with a minor seventh)\nCsus4, Csus2: suspended (the third replaced by the fourth or the second)\n" +
                "Cdim, Caug: diminished and augmented (T4.6)"),
            b.Quiz("box", "Name the box", "A chord box is shown. What's the chord?", 6, (random, i) =>
            {
                string[] boxes = ["C", "G", "D", "A", "E", "Am", "Em", "Dm", "E7", "A7", "D7", "Cmaj7", "Dsus4", "Asus2"];
                var name = boxes[random.Next(boxes.Length)];
                var shape = Shape(c, Chord(name));
                var wrong = boxes.Where(x => x != name).Shuffled(random).Take(3).Select(Text.Of);
                var (options, correct) = Shuffle(random, Text.Of(name), wrong);
                var chord = Shape(GuitarContext.Standard, Chord(name));
                return new Question(b.Ask("box", "Which chord is this?"), new Choose(options, correct), b.Sound([Chord(name)], 70, 3),
                    new ChordFigure([("?", shape ?? chord!)]));
            }),
            PlayChords(b, "play", "Play it", "A chord is named: play it, any way you know.", [.. playable.Take(6)]),
        ];
    }

    public static IReadOnlyList<Step> PowerChords(LessonBuilder b)
    {
        var c = b.Guitar;
        var r = 0;
        var five = c.Tuning[r] + 7 - c.Tuning[r + 1];
        var chart = b.Guitar.Chart(80);
        var bar = 0;
        foreach (var pc in new[] { 4, 7, 9, 2 }) // E5 G5 A5 D5 on the low string (or A string for D)
        {
            var s = pc == 2 && c.FretOf(0, 2) > 7 ? 1 : 0;
            var f = c.FretOf(s, pc);
            var up = c.Pitch(s, f) + 7 - c.Tuning[s + 1];
            var top = up == f ? 1 : 3; // a fifth apart (drop tuning): one finger across both
            for (var k = 0; k < 4; k++) chart.Chord(bar * 4 + k, Notes.PitchClass(pc, signs: true) + "5", [.. Enumerable.Repeat(-1, s), f, up], [.. Enumerable.Repeat(-1, s), 1, top], 1, Stroke.Down, Technique.PalmMute);
            bar++;
        }
        return
        [
            b.Read("what", "Root and fifth",
                "A power chord is only the root and the fifth (often with the root's octave on top). It has no third, so it's neither " +
                "major nor minor: it fits under both. Its name is the root and a 5: E5, A5.\n\n" +
                "Distortion turns a full chord into mud, but root and fifth stay clear. That's why rock and metal riffs are made of them.",
                new NeckFigure(7, [new FigureDot(r, 3, c.NoteName(r, 3), DotKind.Root), new FigureDot(r + 1, 3 + five, "5")], Lit: [r, r + 1], Sound: b.Together([(r, 3), (r + 1, 3 + five)]))),
            five == 0
                ? b.Read("moving.drop", "One finger",
                    "Your two lowest strings are a fifth apart, so the power chord on them is one finger across both at the same fret. " +
                    "Anywhere on the neck the root's name is the chord's name: knowing the notes on the {s0} string (T1.3) names them all.")
                : b.Read("moving", "A moving shape",
                    "The shape stays the same anywhere on the neck: first finger on the root, third finger two frets up on the next string. " +
                    "The root's name is the chord's name, so knowing the notes on the {s0} string (T1.3) names every power chord on it."),
            b.Watch("watch", "Moving the shape", "E5, G5, A5, D5: the same shape, palm muted.", b.Exercise(chart, Hands)),
            b.Try("try", "Your turn", "Move the shape between the roots. Rest the side of your picking hand on the strings by the bridge for the chug.", b.Exercise(chart, Hands)),
            PlayChords(b, "quiz", "Play the power chord", "Play the named power chord anywhere.", ["E5", "A5", "G5", "C5", "D5", "F5"]),
        ];
    }

    public static IReadOnlyList<Step> Suspended(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = Changes(b, 70, 2, false, "Dsus4", "D", "Dsus2", "D");
        return
        [
            b.Read("sus", "Leaving the third out",
                "A suspended chord swaps the third for its neighbour: sus4 takes the fourth, sus2 the second. Without a third the chord " +
                "floats, neither major nor minor, and wants to settle back.\n\n" +
                "Dsus4 → D and Dsus2 → D are among the most used moves on the {instrument}.",
                c.IsBass ? null : Boxes(b, "Dsus4", "D", "Dsus2")),
            b.Watch("watch", "Suspend and resolve", "Dsus4, D, Dsus2, D. Hear the pull back to D each time.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Play the four chords; only one finger moves.", b.Exercise(chart, Chords)),
        ];
    }

    public static IReadOnlyList<Step> DimAug(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = Changes(b, 60, 1, false, "C", "Cdim", "C", "Caug");
        return
        [
            b.Read("dim", "Diminished",
                "A diminished triad stacks two minor thirds: root, minor third, diminished fifth (a tritone above the root). Written " +
                "Cdim or C°. It's tense and unstable, a chord that wants to move on.",
                c.IsBass ? null : Boxes(b, "C", "Cdim")),
            b.Read("aug", "Augmented",
                "An augmented triad stacks two major thirds: root, major third, augmented fifth. Written Caug or C+. It sounds " +
                "dreamy and unresolved, like a question.",
                c.IsBass ? null : Boxes(b, "C", "Caug")),
            b.Watch("watch", "Hear the tension", "C, Cdim, C, Caug.", b.Exercise(chart, Chords)),
            b.Quiz("ear", "Which kind?", "Major, minor, diminished or augmented? Hear it again as often as you like.", 8,
                (random, i) => KindByEar(b, random, ["", "m", "dim", "aug"], ["Major", "Minor", "Diminished", "Augmented"])),
        ];
    }

    public static IReadOnlyList<Step> SlashChords(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = Changes(b, 70, 2, false, "C", "G/B", "Am", "C/G");
        return
        [
            b.Read("bass", "The lowest note",
                "Usually the root is the lowest note of a chord. When another chord note is lowest, the chord is inverted: C with E " +
                "lowest is C/E (\"C over E\"), the first inversion; with G lowest, C/G.\n\n" +
                "The chord is still C; the bass note changes how it leans.",
                c.IsBass ? null : Boxes(b, "C", "C/E", "C/G")),
            b.Read("walk", "Walking bass lines",
                "Slash chords let the bass walk step by step while the chords change: C, G/B, Am, C/G has the bass going C, B, A, G.",
                c.IsBass ? null : Boxes(b, "C", "G/B", "Am", "C/G")),
            b.Watch("watch", "Hear the bass walk", "C, G/B, Am, C/G. Listen to the lowest note going down.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Play the four chords; pick the bass note first, then strum the rest.", b.Exercise(chart, Chords)),
        ];
    }

    /// <summary>An open chord and the barre made from it, or null on a bass (or where either can't be fingered).</summary>
    private static ChordFigure? Pair(GuitarContext c, string open, string barre) =>
        Shape(c, Chord(open)) is { } o && Shape(c, Chord(barre), true) is { } x ? new ChordFigure([(open, o), (Chord(barre).Name(), x)]) : null;

    public static IReadOnlyList<Step> Barres(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = Changes(b, 70, 2, true, "F", "Bb", "C", "F");
        return
        [
            b.Read("eshape", "The E shape",
                "Play an E chord with fingers 2, 3 and 4, then slide it up and lay the first finger across all the strings behind it: " +
                "a barre. The root is under the first finger on the {s0} string, so the chord is named by that note: at fret {ff} " +
                "it's F, at fret {fg} G.",
                Pair(c, "E", "F"), Arg("ff", c.FretOf(0, 5, 1)), Arg("fg", c.FretOf(0, 7, 1))),
            b.Read("ashape", "The A shape",
                "The same with A: the root is on the {s1} string. At fret {fb} it's B♭, at fret {fc} C. Minor versions come from Em " +
                "and Am the same way.",
                Pair(c, "A", "Bb"), Arg("fb", c.FretOf(Math.Min(1, c.Highest), 10, 1)), Arg("fc", c.FretOf(Math.Min(1, c.Highest), 0, 1))),
            b.Watch("watch", "Barres along the neck", "F, B♭, C, F as barres.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Barres are hard at first: press with the side of the first finger, close to the fret. Wait mode helps.", b.Exercise(chart, Chords)),
            PlayChords(b, "quiz", "Barre chords", "Play the named chord as a barre.", ["F", "Bbm", "C#", "G", "Bm", "C"], barre: true),
        ];
    }
}
