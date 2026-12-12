using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>Technique unit 2: fretting hand and picking hand (docs/learn.md §4, P2). Drills on any string count.</summary>
internal static class P2
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    /// <summary>Notes with fingers and strokes, one after the other, each <paramref name="beats"/> long.</summary>
    private static GuitarChartBuilder Line(LessonBuilder b, double bpm, double beats, IEnumerable<(int S, int F, int Finger, Stroke Stroke)> notes, int position)
    {
        var chart = b.Guitar.Chart(bpm);
        chart.Hand(0, position);
        var beat = 0.0;
        foreach (var (s, f, finger, stroke) in notes)
        {
            chart.Note(beat, s, f, beats, finger, stroke);
            beat += beats;
        }
        return chart;
    }

    public static IReadOnlyList<Step> OneFinger(LessonBuilder b)
    {
        var c = b.Guitar;
        const int at = 5;
        IEnumerable<(int, int, int, Stroke)> Chromatic()
        {
            var i = 0;
            for (var s = 0; s < c.Strings; s++)
                for (var k = 0; k < 4; k++, i++) yield return (s, at + k, k + 1, i % 2 == 0 ? Stroke.Down : Stroke.Up);
            for (var s = c.Highest; s >= 0; s--)
                for (var k = 3; k >= 0; k--, i++) yield return (s, at + k, k + 1, i % 2 == 0 ? Stroke.Down : Stroke.Up);
        }
        var slow = b.Exercise(Line(b, 60, 1, Chromatic(), at), View);
        var faster = b.Exercise(Line(b, 80, 0.5, Chromatic(), at), View);
        return
        [
            b.Read("position", "A finger for every fret",
                "Put your hand at the 5th fret: the first finger plays fret 5, the second 6, the third 7, the fourth 8. That's a " +
                "position, and with one finger per fret the hand doesn't need to move to reach four frets.\n\n" +
                "Keep the fingers hovering just over their frets, even when they aren't playing.",
                new NeckFigure(9, [.. Enumerable.Range(0, 4).Select(k => new FigureDot(0, at + k, (k + 1).ToString()))], Lit: [0])),
            b.Read("chromatic", "The 1-2-3-4",
                "Play frets 5, 6, 7, 8 with fingers 1, 2, 3, 4 on every string, up and back down: the chromatic exercise. Alternate " +
                "the pick, down-up. Leave each finger down until the next one has played."),
            b.Watch("watch", "Watch the fingers", "The 1-2-3-4 across all strings and back, in quarters.", slow),
            b.Try("try", "Your turn", "Slowly, cleanly: every note ringing, no buzz.", slow),
            b.Try("faster", "In eighths", "The same in eighths at 80 bpm. Speed comes from staying relaxed.", faster),
        ];
    }

    public static IReadOnlyList<Step> Crossing(LessonBuilder b)
    {
        var s1 = Math.Min(1, b.Guitar.Highest);
        var s2 = Math.Min(2, b.Guitar.Highest);
        IEnumerable<(int, int, int, Stroke)> Pairs(bool outside)
        {
            for (var k = 0; k < 8; k++)
            {
                // Inside: the low string on the down stroke, the high one on the up (the pick between the strings); outside the other way round.
                var (first, second) = outside ? (s2, s1) : (s1, s2);
                yield return (first, 5, 1, Stroke.Down);
                yield return (second, 7, 3, Stroke.Up);
            }
        }
        return
        [
            b.Read("two", "Inside and outside",
                "When alternate picking moves between two strings, the pick either stays between them (inside picking: down on the " +
                "lower string, up on the higher one) or goes around them (outside: down on the higher, up on the lower).\n\n" +
                "Both are needed; most players find one easier. Practise the other."),
            b.Watch("watch", "Inside picking", "Down on the {s1} string, up on the {s2}, eighth notes.", b.Exercise(Line(b, 70, 0.5, Pairs(false), 5), View)),
            b.Try("inside", "Your turn: inside", "Inside picking between the two strings.", b.Exercise(Line(b, 70, 0.5, Pairs(false), 5), View)),
            b.Try("outside", "Outside", "Now down on the {s2} string, up on the {s1}.", b.Exercise(Line(b, 70, 0.5, Pairs(true), 5), View)),
        ];
    }

    public static IReadOnlyList<Step> DownPicking(LessonBuilder b)
    {
        var c = b.Guitar;
        IEnumerable<(int, int, int, Stroke)> Riff()
        {
            int[] frets = [0, 0, 0, 0, 0, 0, 3, 5, 0, 0, 0, 0, 0, 0, 5, 3];
            for (var k = 0; k < 2; k++)
                foreach (var f in frets) yield return (0, f, f == 0 ? -1 : f == 3 ? 1 : 3, Stroke.Down);
        }
        return
        [
            b.Read("drive", "All downs",
                "Picking every note down sounds heavier and more even than down-up: each note gets the same push. It's the sound of " +
                "punk and of many metal riffs.\n\n" +
                "The hand has to move twice as fast, so keep the stroke small: from the wrist, the pick just clearing the string."),
            b.Watch("watch", "A down-picked riff", "Eighths on the open {low} string, with two fretted notes at the end of each bar.", b.Exercise(Line(b, 80, 0.5, Riff(), 1), View)),
            b.Try("try", "Your turn at 80", "Every note down. Rest your palm lightly on the strings by the bridge for a tight sound.", b.Exercise(Line(b, 80, 0.5, Riff(), 1), View)),
            b.Try("faster", "At 110", "Faster. If your arm tightens, go back to 80 for a while.", b.Exercise(Line(b, 110, 0.5, Riff(), 1), View)),
        ];
    }

    public static IReadOnlyList<Step> Shifts(LessonBuilder b)
    {
        var s = Math.Min(2, b.Guitar.Highest);
        IEnumerable<(int, int, int, Stroke)> Run()
        {
            var i = 0;
            foreach (var at in new[] { 3, 5, 7, 9, 7, 5 })
                for (var k = 0; k < 3; k++, i++) yield return (s, at + k, k == 0 ? 1 : k == 1 ? 2 : 4, i % 2 == 0 ? Stroke.Down : Stroke.Up);
        }
        var chart = Line(b, 70, 0.5, Run(), 3);
        var beat = 0.0;
        foreach (var at in new[] { 3, 5, 7, 9, 7, 5 })
        {
            chart.Hand(beat, at);
            beat += 1.5;
        }
        return
        [
            b.Read("move", "Moving the hand",
                "To play higher, the whole hand moves along the neck: a shift. Lead with the first finger, keep the thumb moving with " +
                "the hand, and ease the pressure while moving so the fingers glide.\n\n" +
                "The shift should be on time: no gap before the note after it."),
            b.Watch("watch", "Shifting up and back", "Three notes per position, the position moving two frets each time.", b.Exercise(chart, View)),
            b.Try("try", "Your turn", "Shift on time. Wait mode first, then in time.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Economy(LessonBuilder b)
    {
        var c = b.Guitar;
        var top = Math.Min(3, c.Highest);
        IEnumerable<(int, int, int, Stroke)> Sweep()
        {
            for (var k = 0; k < 4; k++)
            {
                // Up the strings with downs, back with ups: one note per string, the pick falling through.
                for (var s = 0; s <= top; s++) yield return (s, 0, -1, Stroke.Down);
                for (var s = top - 1; s > 0; s--) yield return (s, 0, -1, Stroke.Up);
            }
        }
        return
        [
            b.Read("economy", "Economy picking",
                "When the next note is on the next string in the direction the pick is already going, keep going: down, down across " +
                "strings going up, up, up coming back. It saves a move and is smoother at speed.\n\n" +
                "Hybrid picking adds the fingers: pick the low string, pluck a higher one with the middle or ring finger. Try it in the " +
                "same exercise if you like."),
            b.Watch("watch", "Down through, up back", "The open strings, one note each, down across and up back.", b.Exercise(Line(b, 70, 0.5, Sweep(), 1), View)),
            b.Try("try", "Your turn", "Let the pick fall through the strings with one motion each way.", b.Exercise(Line(b, 70, 0.5, Sweep(), 1), View)),
        ];
    }

    public static IReadOnlyList<Step> Skipping(LessonBuilder b)
    {
        var c = b.Guitar;
        var hi = Math.Min(2, c.Highest);
        IEnumerable<(int, int, int, Stroke)> Skips()
        {
            var i = 0;
            for (var k = 0; k < 8; k++, i += 2)
            {
                yield return (0, 5, 1, Stroke.Down);
                yield return (hi, 7, 3, Stroke.Up);
            }
        }
        return
        [
            b.Read("skip", "Jumping a string",
                "Some lines jump over a string. The pick has to travel further without hitting the string between: aim, and keep the " +
                "move small. Mute the skipped string with the fretting hand's fingers resting on it."),
            b.Watch("watch", "Skipping", "The {s0} string, then the {s2} string, skipping the {s1}.", b.Exercise(Line(b, 70, 0.5, Skips(), 5), View)),
            b.Try("try", "Your turn", "Skip accurately; slow first.", b.Exercise(Line(b, 70, 0.5, Skips(), 5), View)),
        ];
    }
}
