using RiffRind.Learn.Guitar;

using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>Theory unit 1: the fretboard and notes (docs/learn.md §4, T1).</summary>
internal static class T1
{
    /// <summary>The pitch classes without a sharp or flat: C D E F G A B.</summary>
    private static bool IsNatural(int pitch) => (((pitch % 12) + 12) % 12) is 0 or 2 or 4 or 5 or 7 or 9 or 11;

    public static IReadOnlyList<Step> StringsFretsTab(LessonBuilder b)
    {
        var c = b.Guitar;
        var all = Enumerable.Range(0, c.Strings).ToArray();
        var opens = all.Select(s => (s, 0)).ToArray();
        (int, int)[] frets = [(0, 0), (0, 1), (0, 2), (0, 3), (0, 5)];
        (int, int)[] tab = [(0, 0), (0, 3), (1, 0), (1, 2), (2, 0), (2, 2)];
        var chart = b.Guitar.Chart(80);
        chart.Run(0, 2, [(0, 0), (0, 3), (1, 0), (1, 2), (2, 0), (2, 2), (1, 2), (1, 0)]);
        var exercise = b.Exercise(chart, new LessonView { Theory = false, Tab = true, FretNumbers = true });
        return
        [
            b.Read("strings", "The strings",
                "Your {instrument} has {strings} strings. From the thickest to the thinnest they are tuned {names}.\n\n" +
                "The thickest string sounds lowest: it is the low {low} string. Guitarists count strings from the thinnest, " +
                "so the thinnest ({high}) is string 1 and the low {low} is string {strings}.\n\n" +
                "In RiffRind every string has its own colour, the same on the highway, in the tab and in the tuner.",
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
                "Play the same line. RiffRind waits for each note at first, so take your time: look at the string and the fret, " +
                "then play. When that goes well, try it in time.", exercise),
        ];
    }

    public static IReadOnlyList<Step> Alphabet(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(1, c.Highest);
        var naturals = Enumerable.Range(0, 13).Where(f => IsNatural(c.Pitch(s, f))).ToArray();
        var lowNaturals = Enumerable.Range(0, 13).Where(f => IsNatural(c.Pitch(0, f))).ToArray();
        static bool HalfStep(int pitch) => (((pitch % 12) + 12) % 12) is 4 or 5 or 11 or 0; // E F, B C
        var chart = b.Guitar.Chart(80);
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
        var c = b.Guitar;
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
        var chart = b.Guitar.Chart(70);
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

    public static IReadOnlyList<Step> Octaves(LessonBuilder b)
    {
        var c = b.Guitar;
        var root = (S: 0, F: 3);
        var up = c.OctaveUp(root.S, root.F);
        // The shift: where two strings up crosses a pair tuned a third apart (G–B in standard), the octave is a fret further.
        var shifted = Enumerable.Range(0, Math.Max(0, c.Strings - 2)).Select(s => (S: s, Gap: c.Tuning[s + 2] - c.Tuning[s])).FirstOrDefault(x => x.Gap < 10, (S: -1, Gap: 10));
        var dots = new List<FigureDot> { new(root.S, root.F, c.NoteName(root.S, root.F), DotKind.Root), new(root.S, root.F + 12, c.NoteName(root.S, root.F), DotKind.Root) };
        if (up is { } u) dots.Add(new FigureDot(u.String, u.Fret, c.NoteName(u.String, u.Fret), DotKind.Root));
        var chart = b.Guitar.Chart(70);
        var beat = 0.0;
        foreach (var pc in new[] { 7, 9, 0, 2 }) // G A C D
        {
            var s0 = pc is 0 or 2 ? Math.Min(1, c.Highest) : 0;
            var f0 = c.FretOf(s0, pc, 1);
            // (The shape: the index on the root, the ring finger two frets up, the little finger three.)
            var octave = c.OctaveUp(s0, f0);
            var apart = octave is { } a ? a.Fret - f0 : 0;
            chart.Note(beat, s0, f0, 2, finger: apart is >= 1 and <= 3 ? 1 : -1);
            if (octave is { } o) chart.Note(beat + 2, o.String, o.Fret, 2, finger: apart is 2 or 3 ? apart + 1 : -1);
            beat += 4;
        }
        var exercise = b.Exercise(chart, Hands);
        var shapeRead = b.Read("shape", "The octave shape",
            "An octave is the same note, higher: its name doesn't change. On the {instrument} there is a shape for it: two strings " +
            "up and two frets up. Here {note} on the {s0} string and its octave on the {up} string.\n\n" +
            "The first and third fingers play it, the string between them is muted by the first finger touching it lightly.",
            new NeckFigure(8, dots.Take(1).Concat(dots.Skip(2)).ToList(), Lit: up is { } uu ? [root.S, uu.String] : [root.S], Sound: up is { } x ? b.Sound([(root.S, root.F), (x.String, x.Fret)], 70, 2) : null),
            Arg("note", c.NoteName(root.S, root.F)), Arg("up", up is { } w ? c.StringName(w.String) : "-"));
        return
        [
            shapeRead,
            b.Read("twelve", "The 12th fret",
                "The 12th fret is half of the string: it sounds the open string an octave up. Twelve frets are twelve half steps, " +
                "one octave, so every note comes back twelve frets higher on the same string.\n\n" +
                "{note} at fret {f} is also at fret {f12}.",
                new NeckFigure(15, [dots[0], dots[1]], Lit: [root.S], Sound: b.Sound([(root.S, root.F), (root.S, root.F + 12)], 70, 2)),
                Arg("note", c.NoteName(root.S, root.F)), Arg("f", root.F), Arg("f12", root.F + 12)),
            shifted.S >= 0
                ? b.Read("shift", "The shift",
                    "Two strings and two frets works as long as the strings are a fourth apart. The {a} and {b} strings are closer than " +
                    "that, so when the shape crosses the {b} string the octave is one fret further: two strings and three frets.\n\n" +
                    "Here {note} on the {s} string, and its octave.",
                    ShiftFigure(c, shifted.S),
                    Arg("a", c.StringName(shifted.S + 1)), Arg("b", c.StringName(Math.Min(c.Highest, shifted.S + 2))), Arg("s", c.StringName(shifted.S)),
                    Arg("note", c.NoteName(shifted.S, 2)))
                : b.Read("shift.none", "The same everywhere",
                    "Your strings are all a fourth apart, so the octave shape is the same on every pair of strings: two strings up, two frets up."),
            b.Watch("watch", "Notes and their octaves",
                "Each note, then its octave two strings up: {said}. Watch the shape: two strings, two frets.", exercise,
                Arg("said", "G, A, C, D")),
            b.Try("try", "Your turn", "Play each note and then its octave. The shape stays the same; only where it starts moves.", exercise),
            b.Quiz("quiz", "Find the octave", "A note is shown. Play it an octave higher, anywhere you like.", 6, (random, i) =>
            {
                var (s, f) = LowNote(c, random);
                var pitch = c.Pitch(s, f) + 12;
                return new Question(b.Ask("octave", "Play the octave above this {note}.", Arg("note", c.NoteName(s, f))),
                    new PlayNote(pitch, false, c.OctaveUp(s, f) ?? (s, f + 12)), b.Sound([(s, f)], 70, 2), Dot(c, s, f, 8));
            }),
        ];
    }

    private static NeckFigure ShiftFigure(GuitarContext c, int s)
    {
        var f = 2;
        var o = c.OctaveUp(s, f);
        List<FigureDot> dots = [new(s, f, c.NoteName(s, f), DotKind.Root)];
        if (o is { } x) dots.Add(new FigureDot(x.String, x.Fret, c.NoteName(x.String, x.Fret), DotKind.Root));
        return new NeckFigure(7, dots, Lit: o is { } y ? [s, y.String] : [s]);
    }

    public static IReadOnlyList<Step> EveryNote(LessonBuilder b)
    {
        var c = b.Guitar;
        var cs = new List<FigureDot>();
        for (var s = 0; s < c.Strings; s++)
        {
            for (var f = 0; f <= 12; f++)
                if (((c.Pitch(s, f) % 12) + 12) % 12 == 0) cs.Add(new FigureDot(s, f, "C", s < 2 ? DotKind.Root : DotKind.Note));
        }

        var chart = b.Guitar.Chart(70);
        var beat = 0.0;
        foreach (var d in cs.OrderBy(d => c.Pitch(d.String, d.Fret)).ThenBy(d => d.String))
        {
            chart.Note(beat, d.String, d.Fret, 2);
            beat += 2;
        }
        return
        [
            b.Read("map", "From the root strings",
                "You know the notes on the two lowest strings. Every other note on the neck is an octave of one of them: find the " +
                "note on the {s0} or {s1} string, then use the octave shapes to jump up.\n\n" +
                "Here is every C up to the 12th fret. The ones on the root strings are gold; the others are their octaves.",
                new NeckFigure(12, cs, Lit: [.. Enumerable.Range(0, c.Strings)], Sound: b.Sound([.. cs.OrderBy(d => c.Pitch(d.String, d.Fret)).Select(d => (d.String, d.Fret))], 100))),
            b.Read("patterns", "Patterns repeat",
                "The same picture appears for every note, only moved along the neck: move it two frets up and every C becomes a D.\n\n" +
                "Learn one note's picture well and you have all of them."),
            b.Watch("watch", "Every C", "All the Cs from the lowest up. Watch the octave shapes connect them.", b.Exercise(chart, Drill)),
            b.Try("try", "Your turn", "Play every C from the lowest to the highest.", b.Exercise(chart, Drill)),
            b.Quiz("quiz", "Find the note", "Play the named note anywhere on the neck. Any octave counts.", 8, (random, i) =>
            {
                var pc = random.Next(12);
                var name = Music.Notes.PitchClass(pc, signs: true);
                var at = c.Lowest(pc);
                return new Question(b.Ask("find", "Play any {note}.", Arg("note", name)), new PlayNote(c.Pitch(at.String, at.Fret), true, at));
            }),
        ];
    }

    public static IReadOnlyList<Step> WhyTuning(LessonBuilder b)
    {
        var c = b.Guitar;
        var pairs = Enumerable.Range(0, c.Strings - 1).Select(s => (S: s, Fret: c.Tuning[s + 1] - c.Tuning[s])).ToArray();
        var odd = pairs.Where(p => p.Fret != 5).ToArray();
        var chart = b.Guitar.Chart(60);
        var beat = 0.0;
        foreach (var (s, fret) in pairs)
        {
            if (fret < 0 || fret > 12) continue;
            chart.Note(beat, s, fret, 2);
            chart.Note(beat + 2, s + 1, 0, 2);
            beat += 4;
        }
        var figureDots = pairs.Where(p => p.Fret is >= 0 and <= 12).Select(p => new FigureDot(p.S, p.Fret, c.NoteName(p.S, p.Fret), p.Fret == 5 ? DotKind.Note : DotKind.Root)).ToList();
        return
        [
            b.Read("unison", "Two strings, one note",
                "Fret a string at the 5th fret and it plays the same note as the next string up, open. That's how the strings are " +
                "tuned: each a fourth (five half steps) above the one below.\n\n" +
                "Two strings playing the same note are in unison. When they're slightly apart you hear a slow wobble, the beating; " +
                "when they match, it stops.",
                new NeckFigure(7, figureDots, Lit: [.. Enumerable.Range(0, c.Strings)])),
            odd.Length > 0
                ? b.Read("odd", "Where it's different",
                    "Not every pair is five frets apart in your tuning: {odd}. The gold dots show where the unison is for those.",
                    new NeckFigure(7, figureDots, Lit: [.. Enumerable.Range(0, c.Strings)]),
                    Arg("odd", string.Join(", ", odd.Select(p => $"{c.StringName(p.S)}–{c.StringName(p.S + 1)}: fret {p.Fret}"))))
                : b.Read("same", "Every pair the same", "In your tuning every pair of strings is five frets apart."),
            b.Read("a440", "A = 440",
                "Somewhere it has to start: the note A above middle C is agreed to be 440 vibrations a second. The tuner measures " +
                "against it. Tune one string with the tuner and the others can follow it by unisons."),
            b.Watch("watch", "Listen to the unisons", "Each fretted note, then the open string above it. They should sound the same.", b.Exercise(chart, Drill)),
            b.Try("try", "Your turn",
                "Play each pair and listen: same note, or a wobble? If one is off, tune the higher string until the wobble stops, " +
                "then check with the tuner.", b.Exercise(chart, Drill)),
            b.Tool("tuner", "Check with the tuner", "Open the tuner and see how close you got by ear.", LessonTool.Tuner),
        ];
    }
}
