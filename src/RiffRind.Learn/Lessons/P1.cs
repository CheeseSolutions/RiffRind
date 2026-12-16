using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Learn.Lessons;

/// <summary>Technique unit 1: first steps (docs/learn.md §4, P1).</summary>
internal static class P1
{
    private static readonly LessonView Hands = new() { Theory = false, GhostHands = true, FretNumbers = true };
    /// <summary>When the hands figures of the first lesson are taken, in seconds after the first note (at 70 bpm: on its
    /// third note; with the fourth finger down).</summary>
    private const double PickAt = 2 * 60.0 / 70, NeckAt = 3.4 * 60.0 / 70;

    public static IReadOnlyList<Step> Holding(LessonBuilder b)
    {
        var chart = b.Guitar.Chart(70);
        for (var beat = 0; beat < 8; beat++) chart.Note(beat, 0, 0, 1, stroke: Stroke.Down);
        var exercise = b.Exercise(chart, Hands);
        // What the words describe, as the ghost hands show it: the pick in the hand as it strikes, and a hand on the
        // neck with a finger to a fret.
        var grip = b.Guitar.Chart(70);
        for (var k = 0; k < 4; k++) grip.Note(k, 2, 5 + k, 1, finger: k + 1);
        var onNeck = b.Exercise(grip, Hands);
        return
        [
            b.Read("sit", "Sitting with the {instrument}",
                "Sit up, with the {instrument}'s body resting on your leg and the neck pointing a little upward. Keep your shoulders " +
                "loose and your wrists as straight as they comfortably go.\n\n" +
                "Nothing should hurt. If something does, stop, shake it out and start again more gently."),
            b.Guitar.IsBass
                ? b.Read("pick.bass", "Picking or plucking",
                    "On a bass you can play with a pick or pluck with two fingers, the index and middle finger taking turns. Either works " +
                    "in these lessons.\n\n" +
                    "With a pick: hold it between the side of your bent index finger and your thumb, only its tip showing.",
                    LessonBuilder.HandsAt(exercise, PickAt))
                : b.Read("pick", "Holding the pick",
                    "Hold the pick between the side of your bent index finger and the pad of your thumb, with only its tip showing.\n\n" +
                    "Grip it just firmly enough that it doesn't turn when it strikes a string. A tight grip tires the hand and makes the " +
                    "sound hard.", LessonBuilder.HandsAt(exercise, PickAt)),
            b.Read("neck", "The fretting hand",
                "Your other hand's thumb rests behind the neck, about behind your middle finger. That lets the fingers arch over the " +
                "strings and press with their tips.\n\n" +
                "Don't squeeze the neck between thumb and fingers: the fingers do the pressing, the thumb only steadies.",
                LessonBuilder.HandsAt(onNeck, NeckAt)),
            b.Watch("watch", "Watch the hands",
                "The ghost hands show the movement: the picking hand strikes the open {low} string on every beat, with a small move " +
                "from the wrist, not the whole arm.", exercise),
            b.Try("try", "Your turn",
                "Pick the open {low} string on every beat, eight times, with a down stroke each time. Small, relaxed moves.", exercise),
        ];
    }

    public static IReadOnlyList<Step> Tuning(LessonBuilder b)
    {
        var c = b.Guitar;
        var opens = Enumerable.Range(0, c.Strings).Select(s => (s, 0)).ToArray();
        return
        [
            b.Read("why", "Why tune",
                "Strings slip out of tune with warmth, cold and playing. An out-of-tune {instrument} makes right notes sound wrong, " +
                "and RiffRind hears them as wrong too.\n\n" +
                "Tune every time you pick it up. It takes a minute.",
                new NeckFigure(5, [], Lit: [.. Enumerable.Range(0, c.Strings)], Sound: b.Sound(opens, 70, 2))),
            b.Read("how", "How it's done",
                "Pick one open string and let it ring. The tuner shows which note it hears and how far off it is.\n\n" +
                "Turn that string's peg until the needle sits in the middle. When the note is too low (flat), tighten. When it is too " +
                "high (sharp), loosen past the note and come up to it again: strings hold their tuning better tuned upward.\n\n" +
                "Your strings, from low to high: {names}."),
            b.Tool("tuner", "Tune up",
                "Open the tuner and tune every string. Come back here when the needles sit in the middle.", LessonTool.Tuner),
        ];
    }

    public static IReadOnlyList<Step> OpenStrings(LessonBuilder b)
    {
        var c = b.Guitar;
        var up = Enumerable.Range(0, c.Strings).Select(s => (s, 0)).ToArray();
        var chart = b.Guitar.Chart(80);
        var at = chart.Run(0, 2, up);
        chart.Run(at, 2, up[..^1].Reverse().ToArray());
        var exercise = b.Exercise(chart, Hands);
        return
        [
            b.Read("one", "One string at a time",
                "Strike a single string with a small move of the pick: through the string, and stop just past it so the next string " +
                "isn't hit.\n\n" +
                "Aim for an even, full sound. A pick held too flat drags; tilting its edge slightly lets it glide."),
            b.Read("quiet", "Keeping the others quiet",
                "While one string rings, the others should stay quiet. Resting the side of your picking hand lightly on the strings " +
                "near the bridge stops them from ringing along. Lift it a little for the string you play.",
                new NeckFigure(5, [], Lit: [.. Enumerable.Range(0, c.Strings)], Sound: b.Sound(up, 90))),
            b.Watch("watch", "Watch and listen",
                "Every open string from the low {low} to the high {high} and back, two beats each.", exercise),
            b.Try("try", "Your turn",
                "Play the open strings low to high and back: {names}, then down again. Look at the colour to find the string.", exercise),
        ];
    }

    public static IReadOnlyList<Step> Fretting(LessonBuilder b)
    {
        var c = b.Guitar;
        var s1 = Math.Min(1, c.Highest);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 1);
        var at = chart.Run(0, 2, [(0, 1, 1), (0, 2, 2), (0, 3, 3), (0, 4, 4)]);
        at = chart.Run(at, 2, [(s1, 1, 1), (s1, 2, 2), (s1, 3, 3), (s1, 4, 4)]);
        chart.Run(at, 2, [(s1, 4, 4), (s1, 3, 3), (s1, 2, 2), (s1, 1, 1)]);
        var exercise = b.Exercise(chart, new LessonView { Theory = false, GhostHands = true, FingerNumbers = true, FretNumbers = true });
        (int, int)[] four = [(0, 1), (0, 2), (0, 3), (0, 4)];
        return
        [
            b.Read("where", "Where to press",
                "Press with the very tip of the finger, just behind the fret wire: on the nut's side of it, close to the wire but " +
                "not on top of it.\n\n" +
                "Close to the wire a light press is enough and the note rings clearly. Further back it buzzes; on top of the wire it " +
                "sounds dead.",
                new NeckFigure(5, [new FigureDot(0, 3, "3")], Lit: [0], Sound: b.Sound([(0, 3)], 60, 2))),
            b.Read("fingers", "Finger numbers",
                "The fretting fingers are numbered: 1 is the index, 2 the middle, 3 the ring finger and 4 the little finger. The " +
                "thumb stays behind the neck.\n\n" +
                "In the first position each finger takes its own fret: finger 1 on fret 1 up to finger 4 on fret 4. Leave a finger " +
                "down when the next one presses.",
                new NeckFigure(5, [.. four.Select(n => new FigureDot(n.Item1, n.Item2, n.Item2.ToString()))], Lit: [0], Sound: b.Sound(four, 80))),
            b.Watch("watch", "Watch the fingers",
                "Frets 1, 2, 3, 4 on the {low} string, then on the {s1} string, and back down. The number on each note's disc is the " +
                "finger.", exercise, LessonBuilder.Arg("s1", c.StringName(s1))),
            b.Try("try", "Your turn",
                "One finger per fret: 1, 2, 3, 4 on the {low} string, then the {s1} string, and back. Press just behind the wire.",
                exercise, LessonBuilder.Arg("s1", c.StringName(s1))),
        ];
    }

    public static IReadOnlyList<Step> Alternate(LessonBuilder b)
    {
        var c = b.Guitar;
        var s1 = Math.Min(1, c.Highest);
        var chart = b.Guitar.Chart(70);
        var notes = new List<(int, int)>();
        for (var k = 0; k < 8; k++) notes.Add((0, 0));
        for (var k = 0; k < 8; k++) notes.Add((s1, 0));
        for (var k = 0; k < 8; k++) notes.Add((k % 2 == 0 ? 0 : s1, 0));
        chart.Run(0, 0.5, [.. notes], alternate: true);
        var exercise = b.Exercise(chart, Hands);
        return
        [
            b.Read("downup", "Down and up",
                "Alternate picking strikes the string on the way down and again on the way back up: down, up, down, up. The same " +
                "movement plays twice as many notes, and the hand keeps an even swing.\n\n" +
                "Keep the move small and from the wrist. The pick should pass just through the string each way."),
            b.Read("count", "Counting eighths",
                "Count \"1 and 2 and 3 and 4 and\". The down strokes fall on the numbers, the up strokes on the \"and\"s.\n\n" +
                "Even when a note is left out, the hand keeps swinging, so the next note still comes on the right stroke.",
                new NeckFigure(3, [new FigureDot(0, 0, "")], Lit: [0], Sound: b.Sound([(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)], 140, 1))),
            b.Watch("watch", "Watch the strokes",
                "Eighth notes on the open {low} string, then on the {s1} string, then switching between them every note. The " +
                "picking hand goes down on the beat and up between.", exercise, LessonBuilder.Arg("s1", c.StringName(s1))),
            b.Try("try", "Your turn",
                "Down, up, down, up: eight on the {low} string, eight on the {s1} string, then switching each note.", exercise,
                LessonBuilder.Arg("s1", c.StringName(s1))),
        ];
    }

    public static IReadOnlyList<Step> FirstRiff(LessonBuilder b)
    {
        var c = b.Guitar;
        var s1 = Math.Min(1, c.Highest);
        var chart = b.Guitar.Chart(76);
        chart.Hand(0, 1, 5);
        for (var round = 0; round < 2; round++)
        {
            var at = round * 8.0;
            at = chart.Run(at, 0.5, [(0, 0), (0, 0)], alternate: true);
            at = chart.Run(at, 1, [(0, 3), (0, 5)]);
            at = chart.Run(at, 0.5, [(0, 3), (0, 0)], alternate: true);
            at = chart.Run(at, 1, [(s1, 0), (s1, 2), (s1, 3)]);
            chart.Note(at, 0, 0, 2);
        }
        var exercise = b.Exercise(chart, new LessonView { Theory = false, GhostHands = true, FretNumbers = true, Tab = true });
        return
        [
            b.Read("riff", "A riff",
                "A riff is a short phrase that repeats: the backbone of a lot of rock. This one stays low: the open {low} string, " +
                "frets 3 and 5 on it, then the open {s1} string and frets 2 and 3.\n\n" +
                "The quick notes are picked down-up, the others down.",
                new TabFigure([(0, 0), (0, 0), (0, 3), (0, 5), (0, 3), (0, 0), (s1, 0), (s1, 2), (s1, 3), (0, 0)],
                    b.Sound([(0, 0), (0, 0), (0, 3), (0, 5), (0, 3), (0, 0), (s1, 0), (s1, 2), (s1, 3), (0, 0)], 150)),
                LessonBuilder.Arg("s1", c.StringName(s1))),
            b.Read("fingers", "Which fingers",
                "Fret 3 with finger 3 and fret 5 with finger 4 (or 3, if the stretch is too far), fret 2 with finger 2. Keeping the " +
                "hand in one place means nothing has to jump.",
                new NeckFigure(6, [new FigureDot(0, 3, "3"), new FigureDot(0, 5, "4"), new FigureDot(s1, 2, "2"), new FigureDot(s1, 3, "3")], Lit: [0, s1])),
            b.Watch("watch", "Watch and listen", "The riff twice, as it should sound.", exercise),
            b.Try("try", "Your turn",
                "Play the riff. Start with RiffRind waiting for each note; when it flows, play it in time with the click.", exercise),
        ];
    }
}
