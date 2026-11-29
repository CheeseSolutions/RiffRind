using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 3: intervals (docs/learn.md §4, T3). Quizzes ask for the interval above a shown note, answered by
/// playing it: the pitch is judged, any string (detection can't tell strings apart, §2), the usual place shown after a
/// miss.
/// </summary>
internal static class T3
{
    /// <summary>Two notes, <paramref name="semitones"/> apart, from (s, fret): on the same string, labelled 1 and the interval.</summary>
    private static NeckFigure Pair(LessonBuilder b, int s, int fret, int semitones, bool across = false, bool named = true)
    {
        var c = b.Context;
        var upper = across ? Across(c, s, fret, semitones) : (s, fret + semitones);
        var frets = Math.Max(7, Math.Max(fret, upper.Item2) + 2);
        return new NeckFigure(frets,
            [new FigureDot(s, fret, c.NoteName(s, fret), DotKind.Root), new FigureDot(upper.Item1, upper.Item2, named ? IntervalShort(semitones) : c.NoteName(upper.Item1, upper.Item2))],
            Lit: upper.Item1 == s ? [s] : [s, upper.Item1],
            Sound: Both(b, (s, fret), upper));
    }

    /// <summary>The interval up from (s, fret), then turned over: the upper note, then the lower one an octave up.</summary>
    private static Songs.Song TurnedOver(LessonBuilder b, int s, int fret, int semitones)
    {
        var c = b.Context;
        var upper = Across(c, s, fret, semitones);
        var octave = Where(c, c.Pitch(s, fret) + 12, upper.Item1) ?? (s, fret + 12);
        var chart = new ChartBuilder(c, 70, countInBars: 0);
        chart.Note(0, s, fret, 1.5).Note(1.5, upper.Item1, upper.Item2, 2.5);
        chart.Note(5, upper.Item1, upper.Item2, 1.5).Note(6.5, octave.String, octave.Fret, 2.5);
        return chart.Build(b.LessonId, "");
    }

    /// <summary>Where the note <paramref name="semitones"/> above (s, fret) lies on the next string up (or the same one when there is none or it would lie below the nut).</summary>
    private static (int, int) Across(LessonContext c, int s, int fret, int semitones)
    {
        if (s + 1 > c.Highest) return (s, fret + semitones);
        var f = c.Pitch(s, fret) + semitones - c.Tuning[s + 1];
        return f >= 0 ? (s + 1, f) : (s, fret + semitones);
    }

    /// <summary>
    /// The lower note, then the upper one, each ringing, then both together. One string sounds one note at a time, so
    /// when both lie on the same string the upper one is played together from the next string up (where it can be).
    /// </summary>
    private static Songs.Song Both(LessonBuilder b, (int String, int Fret) low, (int String, int Fret) high)
    {
        var c = b.Context;
        var chart = new ChartBuilder(c, 70, countInBars: 0);
        chart.Note(0, low.String, low.Fret, 2).Note(2, high.String, high.Fret, 2);
        var together = high.String != low.String ? high : Where(c, c.Pitch(high.String, high.Fret), low.String + 1) ?? high;
        if (together.String != low.String)
            chart.Note(4.5, low.String, low.Fret, 3).Note(4.5, together.String, together.Fret, 3);
        return chart.Build(b.LessonId, "");
    }

    /// <summary>A quiz: the interval of one of <paramref name="kinds"/> above a note low on the neck, played.</summary>
    private static QuizStep PlayAbove(LessonBuilder b, string name, string title, string body, int count, int[] kinds)
    {
        var c = b.Context;
        return b.Quiz(name, title, body, count, (random, i) =>
        {
            var semis = kinds[i % kinds.Length];
            var (s, f) = LowNote(c, random);
            var pitch = c.Pitch(s, f) + semis;
            // Small intervals are shown on the root's own string; from a fourth up across to the next one.
            var where = semis < 5 ? (s, f + semis) : Across(c, s, f, semis);
            return new Question(b.Ask("above", "Play the {interval} above this {note}.", Arg("interval", IntervalWords(semis)), Arg("note", c.NoteName(s, f))),
                new PlayNote(pitch, false, where), b.Sound([(s, f)], 70, 2), Dot(c, s, f, 9));
        });
    }

    /// <summary>A quiz: which interval do two dots make? Chosen from <paramref name="kinds"/>.</summary>
    private static QuizStep NameShape(LessonBuilder b, string name, string title, string body, int count, int[] kinds, bool across)
    {
        var c = b.Context;
        return b.Quiz(name, title, body, count, (random, i) =>
        {
            var semis = kinds[random.Next(kinds.Length)];
            var (s, f) = LowNote(c, random);
            var figure = Pair(b, s, f, semis, across, named: false);
            var wrong = kinds.Where(k => k != semis).OrderBy(_ => random.Next()).Take(3).Select(k => Interval(b, k));
            var (options, correct) = Shuffle(random, Interval(b, semis), wrong);
            return new Question(b.Ask("name", "What interval is this, from the gold note up?"), new Choose(options, correct), figure.Sound, figure with { Sound = null });
        });
    }

    /// <summary>The lowest string a fourth below the next (the low string in standard tuning, the next one in drop D).</summary>
    private static int Base(LessonContext c) => Enumerable.Range(0, c.Strings - 1).FirstOrDefault(x => c.Tuning[x + 1] - c.Tuning[x] == 5);

    public static IReadOnlyList<Step> WhatIs(LessonBuilder b)
    {
        var c = b.Context;
        var s = 0;
        var f = 3;
        var chart = b.Chart(70);
        var beat = 0.0;
        foreach (var n in new[] { 2, 4, 5, 7 })
        {
            chart.Note(beat, s, f, 1).Note(beat + 1, s, f + n, 1);
            beat += 4;
        }
        return
        [
            b.Read("distance", "The distance between notes",
                "An interval is the distance between two notes. Counted in half steps (frets on one string) it is exact: here the " +
                "second note is four frets, four half steps, above the first.\n\n" +
                "What matters in music is mostly not which notes, but how far apart they are: that's why a melody still sounds like " +
                "itself in another key.",
                Pair(b, s, f, 4)),
            b.Read("number", "Named by number",
                "Intervals are also named by counting letters, the first one included: from C to E is C D E, three letters, a " +
                "third. From C to G is a fifth (C D E F G).\n\n" +
                "Because some letters are a half step apart and some a whole step, two thirds can differ by a half step: a minor " +
                "third has three half steps, a major third four. The next lessons go through them all.",
                Pair(b, c.Lowest(0).String, c.Lowest(0).Fret, 7)),
            b.Watch("watch", "Two notes at a time", "A note, then one 2, 4, 5 and 7 frets above it. Listen to how each distance sounds.", b.Exercise(chart, Drill)),
            b.Try("try", "Your turn", "Play the pairs. Count the frets between the two notes as you go.", b.Exercise(chart, Drill)),
            b.Quiz("quiz", "Count the frets", "Play the note the given number of half steps above the shown one.", 6, (random, i) =>
            {
                var n = 1 + random.Next(7);
                var (qs, qf) = LowNote(c, random);
                return new Question(b.Ask("frets", "Play the note {n} half steps above this {note}.", Arg("n", n), Arg("note", c.NoteName(qs, qf))),
                    new PlayNote(c.Pitch(qs, qf) + n, false, (qs, qf + n)), b.Sound([(qs, qf)], 70, 2), Dot(c, qs, qf, 12));
            }),
        ];
    }

    public static IReadOnlyList<Step> Seconds(LessonBuilder b)
    {
        var c = b.Context;
        var r = Base(c);
        var f = 3;
        var chart = b.Chart(70);
        var beat = 0.0;
        foreach (var n in new[] { 1, 2, 3, 4 })
        {
            chart.Note(beat, r, f, 1).Note(beat + 1, r, f + n, 1);
            var (us, uf) = Across(c, r, f, n);
            chart.Note(beat + 2, r, f, 1).Note(beat + 3, us, uf, 1);
            beat += 4;
        }
        return
        [
            b.Read("seconds", "Seconds",
                "A minor second (m2) is one half step: neighbouring frets. It sounds tense, like the shark in Jaws.\n\n" +
                "A major second (M2) is two half steps, a whole step: the first two notes of a scale. Most melodies move by seconds.",
                Pair(b, r, f, 2)),
            b.Read("thirds", "Thirds",
                "A minor third (m3) is three half steps, a major third (M3) four. Thirds are what chords are made of, and they " +
                "decide whether a chord is major (bright) or minor (dark).\n\n" +
                "Across strings a third is close: the major third is one string up and one fret back.",
                Pair(b, r, f, 4, across: true)),
            b.Watch("watch", "On one string, then across", "Each interval on one string, then the same interval reaching across to the next string.", b.Exercise(chart, Drill)),
            b.Try("try", "Your turn", "Play the pairs: m2, M2, m3, M3, each on one string and across.", b.Exercise(chart, Drill)),
            PlayAbove(b, "quiz", "Play the interval", "Play the interval above the shown note. Any string will do.", 8, [1, 2, 3, 4]),
        ];
    }

    public static IReadOnlyList<Step> Fifths(LessonBuilder b)
    {
        var c = b.Context;
        var r = Base(c);
        var f = 3;
        var chart = b.Chart(70);
        var beat = 0.0;
        foreach (var pc in new[] { 9, 0, 2, 7 })
        {
            var rf = c.FretOf(r, pc, 1);
            var (fs, ff) = Across(c, r, rf, 7);
            chart.Note(beat, r, rf, 1).Note(beat + 1, fs, ff, 1);
            if (c.OctaveUp(r, rf) is { } o) chart.Note(beat + 2, o.String, o.Fret, 2);
            beat += 4;
        }
        return
        [
            b.Read("fourth", "The fourth",
                "A perfect fourth (P4) is five half steps. Most strings are tuned a fourth apart, so it's the same fret on the next " +
                "string up.",
                Pair(b, r, f, 5, across: true)),
            b.Read("fifth", "The fifth",
                "A perfect fifth (P5) is seven half steps: one string up and two frets up. It's the most stable interval after the " +
                "octave: open, strong, neither happy nor sad.\n\n" +
                "Root and fifth together are the power chord, the sound of rock.",
                Pair(b, r, f, 7, across: true)),
            b.Read("octave", "The octave",
                "Twelve half steps, the same note again (T1.4). Root, fifth and octave make the three-note power chord.",
                Pair(b, r, f, 12, across: true)),
            b.Watch("watch", "Root, fifth, octave", "For four roots: the root, its fifth, its octave.", b.Exercise(chart, Hands)),
            b.Try("try", "Your turn", "Root, fifth, octave, from each root. The shape doesn't change.", b.Exercise(chart, Hands)),
            PlayAbove(b, "quiz", "Play the interval", "Play the fourth, fifth or octave above the shown note.", 8, [5, 7, 12, 7]),
        ];
    }

    public static IReadOnlyList<Step> Sixths(LessonBuilder b)
    {
        var c = b.Context;
        var r = Base(c);
        var f = 3;
        var chart = b.Chart(70);
        var beat = 0.0;
        foreach (var n in new[] { 8, 9, 10, 11, 6 })
        {
            var (us, uf) = Across(c, r, f, n);
            chart.Note(beat, r, f, 1).Note(beat + 1, us, uf, 1);
            beat += 2;
        }
        return
        [
            b.Read("sixths", "Sixths",
                "A minor sixth (m6) is eight half steps, a major sixth (M6) nine. Sixths are sweet and wide; they are thirds " +
                "turned upside down (T3.6).",
                Pair(b, r, f, 9, across: true)),
            b.Read("sevenths", "Sevenths",
                "A minor seventh (m7) is ten half steps, a major seventh (M7) eleven, one short of the octave. The m7 is the bluesy " +
                "note of a 7 chord, the M7 the dreamy one of a maj7.",
                Pair(b, r, f, 10, across: true)),
            b.Read("tritone", "The tritone",
                "Six half steps, exactly half an octave: the tritone (also an augmented fourth or diminished fifth). It's the most " +
                "restless interval, the \"devil in music\" of metal riffs.",
                Pair(b, r, f, 6, across: true)),
            b.Watch("watch", "Listen to each", "m6, M6, m7, M7 and the tritone, each from the same root.", b.Exercise(chart, Drill)),
            b.Try("try", "Your turn", "Play the pairs.", b.Exercise(chart, Drill)),
            PlayAbove(b, "quiz", "Play the interval", "Play the interval above the shown note.", 8, [8, 9, 10, 11, 6]),
        ];
    }

    public static IReadOnlyList<Step> Shapes(LessonBuilder b)
    {
        var c = b.Context;
        var f = 3;
        int[] all = [2, 3, 4, 5, 6, 7, 9, 10, 12];
        // A pair of strings a fourth apart (A–D in standard and drop tunings), and the pair a third apart if there is one.
        var lo = Enumerable.Range(0, c.Strings - 1).FirstOrDefault(x => c.Tuning[x + 1] - c.Tuning[x] == 5);
        var third = Enumerable.Range(0, c.Strings - 1).Where(x => c.Tuning[x + 1] - c.Tuning[x] < 5).Select(x => (int?)x).FirstOrDefault();
        FigureDot Up(int fret) => new(lo + 1, fret, IntervalShort(c.Pitch(lo + 1, fret) - c.Pitch(lo, f)));
        return
        [
            b.Read("adjacent", "Shapes across two strings",
                "On two neighbouring strings a fourth apart (here {a} and {bs}) every interval has a fixed shape: the same fret is a " +
                "fourth, one fret up a tritone, two up a fifth, one back a major third, two back a minor third.\n\n" +
                "The shapes move anywhere on the neck. Learn them as pictures.",
                new NeckFigure(7, [new FigureDot(lo, f, c.NoteName(lo, f), DotKind.Root), Up(f - 2), Up(f - 1), Up(f), Up(f + 1), Up(f + 2)], Lit: [lo, lo + 1]),
                Arg("a", c.StringName(lo)), Arg("bs", c.StringName(lo + 1))),
            third is { } t
                ? b.Read("bshift", "Where strings are closer",
                    "The {g} and {bs} strings are tuned a major third apart instead of a fourth, so every shape that crosses from the " +
                    "{g} to the {bs} string moves one fret further up. The intervals are the same; only the picture shifts.",
                    null, Arg("g", c.StringName(t)), Arg("bs", c.StringName(t + 1)))
                : b.Read("bshift.none", "The same everywhere", "Your strings are all a fourth apart: the shapes are the same on every pair."),
            NameShape(b, "name", "Name the shape", "Two notes are shown. Which interval is it, from the gold one up?", 8, all, across: true),
            PlayAbove(b, "play", "Play the shape", "Play the interval above the shown note, using the shapes.", 8, all),
        ];
    }

    public static IReadOnlyList<Step> Inversions(LessonBuilder b)
    {
        var c = b.Context;
        var r = Base(c);
        var f = 3;
        return
        [
            b.Read("invert", "Turning an interval over",
                "Put the lower note an octave up and the interval turns over: a third becomes a sixth, a second a seventh, a fourth a " +
                "fifth. The numbers always add up to nine, and minor turns major (a m3 over is a M6).\n\n" +
                "{a} up to {b} is a major third; {b} up to {a} is a minor sixth.",
                Pair(b, r, f, 4, across: true) with { Sound = TurnedOver(b, r, f, 4) }, Arg("a", c.NoteName(r, f)), Arg("b", c.NoteName(r, f + 4))),
            b.Read("compound", "Past the octave",
                "Intervals wider than an octave count on: a ninth is an octave and a second, an eleventh an octave and a fourth, a " +
                "thirteenth an octave and a sixth. They sound like their small versions, spread wide, and give chords their names " +
                "(C9, C11, C13).",
                null),
            b.Quiz("turn", "Turn it over", "What does each interval become when it's turned over?", 6, (random, i) =>
            {
                int[] kinds = [1, 2, 3, 4, 5, 7, 8, 9, 10, 11];
                var semis = kinds[random.Next(kinds.Length)];
                var wrong = kinds.Where(k => k != 12 - semis && k != semis).OrderBy(_ => random.Next()).Take(3).Select(k => Interval(b, k));
                var (options, correct) = Shuffle(random, Interval(b, 12 - semis), wrong);
                return new Question(b.Ask("turn", "A {interval} turned over is a...", Arg("interval", IntervalWords(semis))), new Choose(options, correct));
            }),
            b.Quiz("ninth", "Ninths", "Play the ninth above the shown note: an octave and a whole step.", 5, (random, i) =>
            {
                var (s, qf) = LowNote(c, random);
                var pitch = c.Pitch(s, qf) + 14;
                return new Question(b.Ask("ninth", "Play the ninth above this {note}.", Arg("note", c.NoteName(s, qf))),
                    new PlayNote(pitch, false, Where(c, pitch, s + 1)), b.Sound([(s, qf)], 70, 2), Dot(c, s, qf, 9));
            }),
        ];
    }
}
