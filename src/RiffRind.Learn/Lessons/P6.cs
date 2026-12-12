using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Technique unit 6: bends and vibrato (docs/learn.md §4, P6). Each Listen step plays the bend in tune and its usual
/// mistakes; after a try the take is measured (bends in cents, vibrato's rate, width and evenness).
/// </summary>
internal static class P6
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    /// <summary>The string bends are played on: the G string on a guitar (the 4th lowest), the highest on anything with fewer.</summary>
    private static int BendString(GuitarContext c) => Math.Min(3, c.Highest);

    /// <summary>A bend of <paramref name="semitones"/> from <paramref name="fret"/> on the bend string: up over half a beat, held.</summary>
    private static GuitarChartBuilder Bent(GuitarChartBuilder chart, double beat, GuitarContext c, int fret, double semitones, double beats = 2, double up = 0.5) =>
        chart.Note(beat, BendString(c), fret, beats, 3, Stroke.Down).Bend((0, 0), (up, semitones), (beats - 0.2, semitones));

    private static Song Bends(LessonBuilder b, double semitones, int times = 2, double up = 0.5)
    {
        var p = b.Guitar.Phrase(80);
        for (var k = 0; k < times; k++) Bent(p, k * 2.5, b.Guitar, 7, semitones, 2, up);
        return b.Sound(p);
    }

    /// <summary>Fret the target, then bend up to it from below: the ear learns where the bend goes.</summary>
    private static GuitarChartBuilder TargetThenBend(LessonBuilder b, double semitones)
    {
        var c = b.Guitar;
        var s = BendString(c);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5);
        var target = 7 + (int)Math.Round(semitones);
        for (var k = 0; k < 4; k++)
        {
            chart.Note(k * 4, s, target, 1.5, semitones < 1.5 ? 4 : 4, Stroke.Down);
            Bent(chart, k * 4 + 2, c, 7, semitones);
        }
        return chart;
    }

    public static IReadOnlyList<Step> HalfStep(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        return
        [
            b.Read("push", "Pushing the string",
                "A bend pushes the string across the fret (up toward the ceiling on the higher strings), stretching it: the pitch " +
                "rises. A half-step bend raises it one fret's worth.\n\n" +
                "Use three fingers: the third frets the note, the first and second sit behind it on the same string and push " +
                "with it. The push comes from turning the wrist, as if turning a door knob, not from the fingers alone.",
                new NeckFigure(10, [new FigureDot(s, 5, "1"), new FigureDot(s, 6, "2"), new FigureDot(s, 7, "3")], Lit: [s])),
            b.Listen("hear", "In tune or not", "A bend has a target pitch. Hear it reached, then short of it.",
                [
                    ("right", "Right: a half step up", Bends(b, 1)),
                    ("flat", "Short: a quarter step flat", Bends(b, 0.5)),
                ]),
            b.Try("try", "Fret it, then bend to it", "Play fret 8 to hear the target, then bend fret 7 up to the same pitch.", b.Exercise(TargetThenBend(b, 1), View)),
        ];
    }

    public static IReadOnlyList<Step> WholeStep(LessonBuilder b) =>
    [
        b.Read("whole", "The standard bend",
            "The whole-step bend raises the note by two frets' worth: the bend of nearly every rock solo. It takes more push. " +
            "Keep the three fingers together and turn the wrist further; the thumb can hook over the neck to pull against.\n\n" +
            "In tune is what matters: a bend that falls short sounds sour. Fret the target first and match it."),
        b.Listen("hear", "Right, short, too far", "The same bend, in tune, a quarter step short and past the target.",
            [
                ("right", "Right: a whole step", Bends(b, 2)),
                ("flat", "Short: a quarter step flat", Bends(b, 1.5)),
                ("sharp", "Too far: past the target", Bends(b, 2.4)),
                ("slow", "Too slow to get there", Bends(b, 2, up: 1.5)),
            ]),
        b.Try("try", "Fret it, then bend to it", "Fret 9 for the target, then bend 7 up to it. The result after the try says how close the bends came.", b.Exercise(TargetThenBend(b, 2), View)),
    ];

    public static IReadOnlyList<Step> Release(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5);
        for (var k = 0; k < 4; k++)
        {
            chart.Note(k * 4, s, 7, 3, 3, Stroke.Down).Bend((0, 0), (0.5, 2), (1.5, 2), (2.2, 0));
            chart.Note(k * 4 + 3, s, 5, 1, 1, techniques: Technique.PullOff);
        }
        var p = b.Guitar.Phrase(80);
        p.Note(0, s, 7, 3, 3, Stroke.Down).Bend((0, 0), (0.5, 2), (1.5, 2), (2.2, 0));
        var held = b.Guitar.Phrase(80);
        held.Note(0, s, 7, 3, 3, Stroke.Down).Bend((0, 0), (0.5, 2), (1.5, 2), (1.55, 0));
        return
        [
            b.Read("back", "Coming back down",
                "After a bend, let the string back down to where it started while it still rings: the release. Control it: the " +
                "pitch should fall smoothly, not drop at once, and land back on the fretted note.\n\n" +
                "The classic lick: bend, release, pull off to the note below."),
            b.Listen("hear", "Smooth and dropped", "A controlled release, then one that just drops.",
                [("smooth", "Smooth release", b.Sound(p)), ("drop", "Dropped at once", b.Sound(held))]),
            b.Try("try", "Bend, release, pull off", "Bend 7 up a whole step, release, pull off to 5.", b.Exercise(chart, View)),
        ];
    }

    /// <summary>Vibrato written as a bend that wobbles: <paramref name="rate"/> swings a second, <paramref name="width"/> semitones, a little irregular when <paramref name="jitter"/>.</summary>
    private static Song Wobble(LessonBuilder b, double rate, double width, double jitter = 0, double from = 0)
    {
        var p = b.Guitar.Phrase(60);
        var points = new List<(double, double)> { (0, from), (0.3, from) };
        var random = new Random(4);
        var beat = 0.3;
        // At 60 bpm a beat is a second.
        while (beat < 3)
        {
            var half = 0.5 / rate * (1 + jitter * (random.NextDouble() - 0.5));
            beat += half;
            points.Add((beat, from + width * (1 + jitter * (random.NextDouble() - 0.5))));
            beat += half;
            points.Add((beat, from));
        }
        p.Note(0, BendString(b.Guitar), 7, 3.5, 3, Stroke.Down).Bend([.. points]);
        return b.Sound(p);
    }

    public static IReadOnlyList<Step> Vibrato(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        var chart = b.Guitar.Chart(60);
        chart.Hand(0, 5);
        for (var k = 0; k < 4; k++) chart.Note(k * 4, s, 7, 3.5, 3, Stroke.Down, Technique.Vibrato);
        return
        [
            b.Read("what", "Making a note sing",
                "Vibrato is a small bend, repeated: up a little and back, again and again, while the note rings. It's what makes a " +
                "held note sound alive, and every player's is their own.\n\n" +
                "Two things to control: the width (how far up each swing goes) and the speed (how many a second). Both should " +
                "stay even. Start slow and narrow from the wrist, as in a bend."),
            b.Listen("hear", "Even and not", "Even vibrato, then the usual problems.",
                [
                    ("even", "Even: 5 swings a second, a quarter step wide", Wobble(b, 5, 0.25)),
                    ("uneven", "Uneven: the swings differ", Wobble(b, 5, 0.25, jitter: 1.2)),
                    ("narrow", "Too narrow: hardly there", Wobble(b, 5, 0.06)),
                    ("fast", "Too fast and wide: nervous", Wobble(b, 9, 0.5)),
                ]),
            b.Try("try", "Your turn", "Hold fret 7 with vibrato for three beats each time. After the try: how fast, how wide, how even.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> PreBend(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5);
        for (var k = 0; k < 4; k++) chart.Note(k * 4, s, 7, 3, 3, Stroke.Down).Bend((0, 2), (1, 2), (1.8, 0));
        var p = b.Guitar.Phrase(80);
        p.Note(0, s, 7, 3, 3, Stroke.Down).Bend((0, 2), (1, 2), (1.8, 0));
        var scoop = b.Guitar.Phrase(80);
        scoop.Note(0, s, 7, 3, 3, Stroke.Down).Bend((0, 0), (0.2, 2), (1, 2), (1.8, 0));
        return
        [
            b.Read("what", "Bending before picking",
                "A pre-bend is bent silently first, then picked: the note starts high and comes down when you release it. It " +
                "sounds like a note falling from nowhere.\n\n" +
                "The hard part is bending in tune without hearing it: practise the bend normally first and remember how far " +
                "the string goes."),
            b.Listen("hear", "Pre-bent and scooped", "Picked after the bend, then picked too early.",
                [("right", "Right: already bent when picked", b.Sound(p)), ("scoop", "Picked too early: a scoop up first", b.Sound(scoop))]),
            b.Try("try", "Pre-bend and release", "Bend fret 7 a whole step silently, pick, release slowly.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Unison(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        var up = Math.Min(s + 1, c.Highest);
        var target = c.Pitch(s, 7) + 2;
        var fret = Math.Max(0, target - c.Tuning[up]);
        Song Pair(double semitones)
        {
            var p = b.Guitar.Phrase(80);
            for (var k = 0; k < 2; k++)
            {
                p.Note(k * 3, up, fret, 2.5, 1, Stroke.Down);
                p.Note(k * 3, s, 7, 2.5, 3, Stroke.Down).Bend((0, 0), (0.6, semitones), (2.3, semitones));
            }
            return b.Sound(p);
        }
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, Math.Max(1, fret));
        for (var k = 0; k < 4; k++)
        {
            chart.Note(k * 4, up, fret, 3, 1, Stroke.Down);
            chart.Note(k * 4, s, 7, 3, 3, Stroke.Down).Bend((0, 0), (0.6, 2), (2.8, 2));
        }
        return
        [
            b.Read("what", "Bending to a fretted note",
                "Fret a note on the higher string and, one string lower, a note two frets below its pitch. Pick both and bend " +
                "the lower one up: when it reaches the fretted note, the two sound as one, strong and wide. Out of tune, they " +
                "beat against each other, a wobble you can hear.\n\n" +
                "Double-stop bends do the same with two notes bent together, the higher string pushed along by the same fingers.",
                new NeckFigure(12, [new FigureDot(up, fret, "1"), new FigureDot(s, 7, "3")], Lit: [s, up])),
            b.Listen("hear", "In tune and beating", "The two notes meeting, then a bend that stops short.",
                [("right", "Right: one note", Pair(2)), ("short", "Short: the two beat against each other", Pair(1.8))]),
            b.Try("try", "Unison bends", "First finger on the {upper} string, bend the {lower} string up to it.", b.Exercise(chart, View),
                LessonBuilder.Arg("upper", c.StringName(up)), LessonBuilder.Arg("lower", c.StringName(s))),
        ];
    }

    public static IReadOnlyList<Step> BentVibrato(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = BendString(c);
        // Up a whole step, then the vibrato hangs from the bent pitch: down a little and back.
        Song Held(double width, double jitter)
        {
            var p = b.Guitar.Phrase(60);
            var points = new List<(double, double)> { (0, 0), (0.4, 2), (0.6, 2) };
            var random = new Random(5);
            var beat = 0.6;
            while (beat < 3)
            {
                var half = 0.1 * (1 + jitter * (random.NextDouble() - 0.5));
                beat += half;
                points.Add((beat, 2 - width * (1 + jitter * (random.NextDouble() - 0.5))));
                beat += half;
                points.Add((beat, 2));
            }
            p.Note(0, s, 7, 3.5, 3, Stroke.Down).Bend([.. points]);
            return b.Sound(p);
        }
        var chart = b.Guitar.Chart(60);
        chart.Hand(0, 5);
        for (var k = 0; k < 4; k++) chart.Note(k * 4, s, 7, 3.5, 3, Stroke.Down, Technique.Vibrato).Bend((0, 0), (0.5, 2), (3.3, 2));
        return
        [
            b.Read("what", "Holding a bend and shaking it",
                "Bend up, and at the top let the string down a little and push it back, over and over: vibrato on a bent note. The " +
                "top of each swing should be the bend's target, so the note stays in tune.\n\n" +
                "It's the singing end of countless solos, and the hardest of the bends: the hand both holds and moves."),
            b.Listen("hear", "Held and wavering", "In tune at the top, then uneven.",
                [("right", "Right: even swings under the target", Held(0.3, 0)), ("uneven", "Uneven: wavering", Held(0.3, 1.4))]),
            b.Try("try", "Your turn", "Bend fret 7 a whole step, hold it and add vibrato.", b.Exercise(chart, View)),
        ];
    }
}
