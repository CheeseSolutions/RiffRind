using static Fretbuzz.Learn.LessonBuilder;

namespace Fretbuzz.Learn.Lessons;

/// <summary>Theory unit 1: the fretboard and notes (docs/learn.md §4, T1).</summary>
internal static class T1
{
    /// <summary>The pitch classes without a sharp or flat: C D E F G A B.</summary>
    private static bool IsNatural(int pitch) => (((pitch % 12) + 12) % 12) is 0 or 2 or 4 or 5 or 7 or 9 or 11;

    public static IReadOnlyList<Step> StringsFretsTab(LessonBuilder b)
    {
        var c = b.Context;
        var all = Enumerable.Range(0, c.Strings).ToArray();
        var opens = all.Select(s => (s, 0)).ToArray();
        (int, int)[] frets = [(0, 0), (0, 1), (0, 2), (0, 3), (0, 5)];
        (int, int)[] tab = [(0, 0), (0, 3), (1, 0), (1, 2), (2, 0), (2, 2)];
        var chart = b.Chart(80);
        chart.Run(0, 2, [(0, 0), (0, 3), (1, 0), (1, 2), (2, 0), (2, 2), (1, 2), (1, 0)]);
        var exercise = b.Exercise(chart, new LessonView { Theory = false, Tab = true, FretNumbers = true });
        return
        [
            b.Read("strings", "The strings",
                "Your {instrument} has {strings} strings. From the thickest to the thinnest they are tuned {names}.\n\n" +
                "The thickest string sounds lowest: it is the low {low} string. Guitarists count strings from the thinnest, " +
                "so the thinnest ({high}) is string 1 and the low {low} is string {strings}.\n\n" +
                "In Fretbuzz every string has its own colour, the same on the highway, in the tab and in the tuner.",
                new NeckFigure(5, [], Lit: all, Sound: b.Sound(opens, 90))),
            b.Read("frets", "Frets",
                "Pressing a string down behind a fret wire makes the part that vibrates shorter, and the note higher.\n\n" +
                "Frets are counted from the nut: 0 is the open string, 1 is the first space, 2 the next, and so on. " +
                "Every fret is one step higher than the one before.",
                new NeckFigure(6, [.. frets.Select(n => new FigureDot(n.Item1, n.Item2, n.Item2.ToString()))], Lit: [0], Sound: b.Sound(frets))),
            b.Read("tab", "Reading tab",
                "Tab writes music the way it is played. Each line is a string, with the highest string on top, and a number on a line " +
                "is the fret to play on it (0: the open string).\n\n" +
                "Read it from left to right. Here: the low {low} string open, then at fret 3, the {s1} string open and at fret 2, " +
                "the {s2} string open and at fret 2.",
                new TabFigure(tab, b.Sound(tab))),
            b.Read("highway", "The highway",
                "On the highway the notes come toward you, each on its string and in its colour. Play a note when it reaches the line " +
                "at the front.\n\n" +
                "The number on a note is its fret. An open string is a wide bar across the frets the hand is over. " +
                "The tab under the highway shows the same notes."),
            b.Watch("watch", "Watch and listen",
                "This is the line from the tab, slowly, with a click on every beat. Watch the notes reach the line as you hear them."
                , exercise),
            b.Try("try", "Your turn",
                "Play the same line. Fretbuzz waits for each note at first, so take your time: look at the string and the fret, " +
                "then play. When that goes well, try it in time.", exercise),
        ];
    }

    public static IReadOnlyList<Step> Alphabet(LessonBuilder b)
    {
        var c = b.Context;
        var s = Math.Min(1, c.Highest);
        var naturals = Enumerable.Range(0, 13).Where(f => IsNatural(c.Pitch(s, f))).ToArray();
        var lowNaturals = Enumerable.Range(0, 13).Where(f => IsNatural(c.Pitch(0, f))).ToArray();
        static bool HalfStep(int pitch) => (((pitch % 12) + 12) % 12) is 4 or 5 or 11 or 0; // E F, B C
        var chart = b.Chart(80);
        var up = lowNaturals.Select(f => (0, f)).ToArray();
        var next = chart.Run(0, 2, up);
        chart.Run(next, 2, up[..^1].Reverse().ToArray());
        var climb = string.Join(' ', lowNaturals.Select(f => c.NoteName(0, f)));
        return
        [
            b.Read("letters", "Seven letters",
                "Music names notes with seven letters: A B C D E F G. After G it starts again at A, one octave higher: " +
                "the same note, only higher.\n\n" +
                "Here are the notes with plain letter names along the {string} string.",
                new NeckFigure(12, [.. naturals.Select(f => new FigureDot(s, f, c.NoteName(s, f)))], Lit: [s], Sound: b.Sound([.. naturals.Select(f => (s, f))], 120)),
                Arg("string", c.StringName(s))),
            b.Read("steps", "Half and whole steps",
                "One fret is a half step, the smallest step there is. Two frets are a whole step.\n\n" +
                "Between most neighbouring letters there is a whole step, so one fret is left out between them. Only E to F and " +
                "B to C are half steps: those letters sit on neighbouring frets (marked).",
                new NeckFigure(12, [.. naturals.Select(f => new FigureDot(s, f, c.NoteName(s, f), HalfStep(c.Pitch(s, f)) ? DotKind.Root : DotKind.Note))], Lit: [s]),
                Arg("string", c.StringName(s))),
            b.Read("sharps", "Sharps and flats",
                "The frets between the letters have two names. A half step above A is A♯ (A sharp). The same note is a half step " +
                "below B, so it is also B♭ (B flat). Which name is used depends on the key; the sound is the same.\n\n" +
                "With them there are twelve notes. Here they are on the low {low} string: at the 12th fret {low} comes back, an octave up.",
                new NeckFigure(12, [.. Enumerable.Range(0, 13).Select(f => new FigureDot(0, f, c.NoteName(0, f), f is 0 or 12 ? DotKind.Root : IsNatural(c.Pitch(0, f)) ? DotKind.Note : DotKind.Dim))], Lit: [0],
                    Sound: b.Sound([.. Enumerable.Range(0, 13).Select(f => (0, f))], 150))),
            b.Watch("watch", "Climbing the string",
                "The natural notes of the low {low} string, up to the 12th fret and back: {climb}. Say each name as it is played.",
                b.Exercise(chart, new LessonView { Theory = false, FretNumbers = true }), Arg("climb", climb)),
            b.Try("try", "Your turn",
                "Climb the {low} string the same way, saying the names: {climb}. One finger is enough; slide your hand along.",
                b.Exercise(chart, new LessonView { Theory = false, FretNumbers = true }), Arg("climb", climb)),
        ];
    }

    public static IReadOnlyList<Step> LowStrings(LessonBuilder b)
    {
        var c = b.Context;
        var s1 = Math.Min(1, c.Highest);
        int[] marks = [3, 5, 7, 9, 12];
        string Names(int s) => string.Join(", ", marks.Select(f => c.NoteName(s, f)));
        FigureDot[] Naturals(int s) => [.. Enumerable.Range(0, 13).Where(f => IsNatural(c.Pitch(s, f))).Select(f => new FigureDot(s, f, c.NoteName(s, f), f is 0 or 12 ? DotKind.Root : DotKind.Note))];
        // A walk between the two strings by name, as low on the neck as each note goes (open strings left out).
        int[] targets = [7, 0, 9, 2, 4, 5]; // G C A D E F
        var walk = new List<(int, int)>();
        for (var i = 0; i < targets.Length; i++)
        {
            var s = i % 2 == 0 ? 0 : s1;
            walk.Add((s, c.FretOf(s, targets[i], 1)));
        }
        var chart = b.Chart(70);
        var at = chart.Run(0, 2, [.. walk]);
        chart.Run(at, 2, [.. walk]);
        var said = string.Join(", ", walk.Select(n => c.NoteName(n.Item1, n.Item2)));
        return
        [
            b.Read("why", "Why the two lowest strings",
                "Most chord shapes have their root, the note the chord is named after, on one of the two lowest strings. Know the " +
                "notes on the {s0} and {s1} strings and you can name a power chord or a barre chord by where your first finger is.\n\n" +
                "Here are their natural notes up to the 12th fret.",
                new NeckFigure(12, [.. Naturals(0), .. Naturals(s1)], Lit: [0, s1])),
            b.Read("landmarks", "Landmarks",
                "The dots on the neck help. At the 3rd, 5th, 7th, 9th and 12th fret the {s0} string plays {marks0}, and the {s1} string " +
                "plays {marks1}.\n\n" +
                "The 12th fret is the open string again, an octave higher, so everything above it repeats.",
                new NeckFigure(12, [.. marks.SelectMany(f => new[] { new FigureDot(0, f, c.NoteName(0, f), f == 12 ? DotKind.Root : DotKind.Note), new FigureDot(s1, f, c.NoteName(s1, f), f == 12 ? DotKind.Root : DotKind.Note) })], Lit: [0, s1]),
                Arg("marks0", Names(0)), Arg("marks1", Names(s1))),
            b.Read("count", "Counting from a landmark",
                "To find a note, start at the nearest landmark and count half steps (frets). C is a half step above B, so on the {s0} " +
                "string it is fret {c0}; on the {s1} string it is fret {c1}.\n\n" +
                "Remember the two half steps of the alphabet: E–F and B–C.",
                new NeckFigure(12, [new FigureDot(0, c.FretOf(0, 0, 1), "C", DotKind.Root), new FigureDot(s1, c.FretOf(s1, 0, 1), "C", DotKind.Root)], Lit: [0, s1]),
                Arg("c0", c.FretOf(0, 0, 1)), Arg("c1", c.FretOf(s1, 0, 1))),
            b.Watch("watch", "Notes by name",
                "The chart plays {said}, twice, moving between the two strings. Say each name as it is played.",
                b.Exercise(chart, new LessonView { Theory = false, FretNumbers = true }), Arg("said", said)),
            b.Try("try", "Your turn",
                "Play {said}, saying each name. Think of the name first, then find the fret from a landmark.",
                b.Exercise(chart, new LessonView { Theory = false, FretNumbers = true }), Arg("said", said)),
        ];
    }
}
