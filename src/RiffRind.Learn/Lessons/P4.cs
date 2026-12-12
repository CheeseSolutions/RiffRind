using RiffRind.Learn.Guitar;
using RiffRind.Songs.Guitar;
using RiffRind.Songs;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>Technique unit 4: legato, hammer-ons and pull-offs (docs/learn.md §4, P4). On the D string (any instrument has one at index 2 or its highest).</summary>
internal static class P4
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    private static int S(LessonBuilder b) => Math.Min(2, b.Guitar.Highest);

    /// <summary>A pair: <paramref name="from"/> picked, <paramref name="to"/> sounded by <paramref name="how"/> (none: picked too).</summary>
    private static GuitarChartBuilder Pair(GuitarChartBuilder chart, double beat, int s, int from, int to, Technique how, double beats = 1)
    {
        chart.Note(beat, s, from, beats, from == 0 ? -1 : from <= to ? 1 : 3, Stroke.Down);
        chart.Note(beat + beats, s, to, beats, to == 0 ? -1 : to >= from ? 3 : 1, how == Technique.None ? Stroke.Up : Stroke.Unknown, how);
        return chart;
    }

    private static Song Pairs(LessonBuilder b, int from, int to, Technique how, int times = 2)
    {
        var chart = b.Guitar.Phrase(80);
        for (var k = 0; k < times; k++) Pair(chart, k * 2, S(b), from, to, how);
        return b.Sound(chart);
    }

    public static IReadOnlyList<Step> Hammer(LessonBuilder b)
    {
        var s = S(b);
        var pairs = b.Guitar.Chart(70);
        for (var k = 0; k < 8; k++) Pair(pairs, k * 2, s, 5, 7, Technique.HammerOn);
        pairs.Hand(0, 5);
        var runs = b.Guitar.Chart(70);
        runs.Hand(0, 5);
        for (var k = 0; k < 6; k++)
        {
            runs.Note(k * 2, s, 5, 0.5, 1, Stroke.Down);
            runs.Note(k * 2 + 0.5, s, 7, 0.5, 3, techniques: Technique.HammerOn);
            runs.Note(k * 2 + 1, s, 8, 1, 4, techniques: Technique.HammerOn);
        }
        return
        [
            b.Read("what", "A note without the pick",
                "Pick a note, then bring another finger down hard just behind a higher fret: the string keeps sounding, now at the " +
                "new pitch. That's a hammer-on, written h in tab (5h7). Only the first note is picked.\n\n" +
                "Hammer with the fingertip, from a little height, close to the fret wire. The force makes the note: too soft and it dies.",
                new NeckFigure(9, [new FigureDot(s, 5, "1"), new FigureDot(s, 7, "3")], Lit: [s])),
            b.Listen("hear", "Hear it right and wrong",
                "A good hammer-on is nearly as loud as the picked note. Compare it with the usual mistakes.",
                [
                    ("right", "Right: picked 5, hammered 7", Pairs(b, 5, 7, Technique.HammerOn)),
                    ("soft", "Too soft or far from the fret: it thuds", Pairs(b, 5, 7, Technique.HammerOn | Technique.Mute)),
                    ("picked", "Picked twice: not a hammer-on", Pairs(b, 5, 7, Technique.None)),
                ]),
            b.Watch("watch", "Pairs", "Pick fret 5 with the first finger, hammer fret 7 with the third.", b.Exercise(pairs, View)),
            b.Try("try", "Your turn", "Pick once, hammer once. Keep the first finger down while the third hammers.", b.Exercise(pairs, View)),
            b.Try("runs", "Three notes from one pick", "5, hammer 7, hammer 8: first, third, fourth finger.", b.Exercise(runs, View)),
        ];
    }

    public static IReadOnlyList<Step> Pull(LessonBuilder b)
    {
        var s = S(b);
        var pairs = b.Guitar.Chart(70);
        pairs.Hand(0, 5);
        for (var k = 0; k < 8; k++) Pair(pairs, k * 2, s, 7, 5, Technique.PullOff);
        var open = b.Guitar.Chart(70);
        open.Hand(0, 1);
        for (var k = 0; k < 8; k++) Pair(open, k * 2, s, 3, 0, Technique.PullOff);
        return
        [
            b.Read("what", "Flicking off",
                "A pull-off is the reverse: two fingers down (say frets 5 and 7), pick, then pull the higher finger off the string " +
                "sideways, toward the floor, so it plucks the string as it leaves. The lower note sounds without a new pick. Written p " +
                "(7p5).\n\n" +
                "Just lifting the finger isn't enough: it must catch the string a little. The lower finger has to be down already.",
                new NeckFigure(9, [new FigureDot(s, 5, "1"), new FigureDot(s, 7, "3")], Lit: [s])),
            b.Listen("hear", "Hear it right and wrong",
                "A pull-off sounds the lower note clearly; lifting the finger straight up hardly sounds it at all.",
                [
                    ("right", "Right: 7 picked, pulled off to 5", Pairs(b, 7, 5, Technique.PullOff)),
                    ("lifted", "Lifted straight up: the note dies", Pairs(b, 7, 5, Technique.PullOff | Technique.Mute)),
                    ("picked", "Picked twice: not a pull-off", Pairs(b, 7, 5, Technique.None)),
                ]),
            b.Watch("watch", "Pairs", "Both fingers down, pick, flick the third finger off.", b.Exercise(pairs, View)),
            b.Try("try", "Your turn", "7 picked, pull off to 5.", b.Exercise(pairs, View)),
            b.Try("open", "To the open string", "Fret 3, pull off to the open {s" + s + "} string: the flick alone sounds it.", b.Exercise(open, View)),
        ];
    }

    /// <summary>The A minor pentatonic's two notes on <paramref name="s"/> between frets 5 and 8 (the box every lead player knows).</summary>
    public static (int Low, int High) Box(GuitarContext c, int s)
    {
        int[] scale = [9, 0, 2, 4, 7];
        var frets = Enumerable.Range(5, 4).Where(f => scale.Contains(c.Pitch(s, f) % 12)).ToArray();
        return frets.Length >= 2 ? (frets[0], frets[^1]) : (5, 7);
    }

    public static IReadOnlyList<Step> Trills(LessonBuilder b)
    {
        var s = S(b);
        var trill = b.Guitar.Chart(70);
        trill.Hand(0, 5);
        trill.Note(0, s, 5, 0.25, 1, Stroke.Down);
        for (var k = 1; k < 32; k++) trill.Note(k * 0.25, s, k % 2 == 0 ? 5 : 7, 0.25, k % 2 == 0 ? 1 : 3, techniques: k % 2 == 0 ? Technique.PullOff : Technique.HammerOn);
        // A legato run in the minor pentatonic box: picked only on each string's first note.
        var run = b.Guitar.Chart(70);
        run.Hand(0, 5);
        var beat = 0.0;
        var top = Math.Min(3, b.Guitar.Highest);
        for (var str = 0; str <= top; str++)
        {
            var (lo, hi) = Box(b.Guitar, str);
            run.Note(beat, str, lo, 0.5, 1, Stroke.Down);
            run.Note(beat + 0.5, str, hi, 0.5, hi - lo + 1, techniques: Technique.HammerOn);
            beat += 1;
        }
        for (var str = top; str >= 0; str--)
        {
            var (lo, hi) = Box(b.Guitar, str);
            run.Note(beat, str, hi, 0.5, hi - lo + 1, Stroke.Down);
            run.Note(beat + 0.5, str, lo, 0.5, 1, techniques: Technique.PullOff);
            beat += 1;
        }
        var uneven = b.Guitar.Phrase(70);
        var random = new Random(2);
        uneven.Note(0, s, 5, 0.25, 1, Stroke.Down);
        for (var k = 1; k < 16; k++)
            uneven.Note(k * 0.25 + (random.NextDouble() - 0.5) * 0.12, s, k % 2 == 0 ? 5 : 7, 0.25, techniques: k % 2 == 0 ? Technique.PullOff : Technique.HammerOn);
        var even = b.Guitar.Phrase(70);
        even.Note(0, s, 5, 0.25, 1, Stroke.Down);
        for (var k = 1; k < 16; k++) even.Note(k * 0.25, s, k % 2 == 0 ? 5 : 7, 0.25, techniques: k % 2 == 0 ? Technique.PullOff : Technique.HammerOn);
        return
        [
            b.Read("trill", "Hammer, pull, hammer, pull",
                "A trill is a hammer-on and a pull-off over and over between two notes, from a single pick. Legato playing strings " +
                "them into runs: only the first note on each string is picked, the rest are hammered or pulled.\n\n" +
                "The point is evenness: every note the same length and nearly the same volume."),
            b.Listen("hear", "Even and uneven", "The same trill, even and then rushed and dragged.",
                [("even", "Even", b.Sound(even)), ("uneven", "Uneven: some notes rushed, some late", b.Sound(uneven))]),
            b.Try("trilltry", "A trill", "Sixteenths between frets 5 and 7, one pick at the start.", b.Exercise(trill, View)),
            b.Watch("watch", "A legato run", "Up the strings with hammer-ons, back down with pull-offs; one pick per string.", b.Exercise(run, View)),
            b.Try("try", "Your turn", "Pick only the first note on each string.", b.Exercise(run, View)),
        ];
    }
}
