using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Technique unit 3: chords (docs/learn.md §4, P3). Shapes are worked out for the gear's tuning; on a bass the chord
/// lessons say so and play roots. Chord quizzes are answered by strumming (the tuner's chord listener judges).
/// </summary>
internal static class P3
{
    /// <summary>Each chord strummed for <paramref name="bars"/> bars (down on every beat), one after the other.</summary>
    private static Exercise Each(LessonBuilder b, double bpm, int bars, params string[] names)
    {
        var chart = b.Guitar.Chart(bpm);
        var bar = 0;
        foreach (var name in names)
        {
            Common.Strum(chart, bar, bars, Chord(name), [0, 1, 2, 3]);
            bar += bars;
        }
        return b.Exercise(chart, Chords);
    }

    /// <summary>One chord, rung out for two beats, then each string picked alone from the lowest it plays, then rung again.</summary>
    private static Exercise Check(LessonBuilder b, string name)
    {
        var c = b.Guitar;
        var chart = b.Guitar.Chart(60);
        var chord = Chord(name);
        chart.Chord(0, chord, 2);
        if (Shape(c, chord) is { } shape)
        {
            var beat = 2.0;
            for (var s = 0; s < c.Strings; s++)
            {
                if (shape.Frets[s] < 0) continue;
                chart.Note(beat, s, shape.Frets[s], 1, shape.Fingers[s], Stroke.Down);
                beat += 1;
            }
            chart.Chord(Math.Ceiling(beat / 4) * 4, chord, 4);
        }
        else
        {
            Common.Strum(chart, 1, 1, chord, [0, 1, 2, 3]); // a bass: the root, on every beat
        }

        return b.Exercise(chart, Chords);
    }

    private static QuizStep StrumQuiz(LessonBuilder b, string name, params string[] chords)
    {
        var c = b.Guitar;
        var order = chords;
        return b.Quiz(name, "Play it from memory", "A chord is named: strum it. The box shows up if it isn't heard right.", chords.Length * 2, (random, i) =>
        {
            if (i == 0) order = [.. chords.Concat(chords).Shuffled(random)];
            var chord = Chord(order[i % order.Length]);
            return new Question(b.Shared("q.strum", "Strum {chord}.", Arg("chord", chord.Name())), new PlayChord(chord, Shape(c, chord)));
        });
    }

    private static ReadStep BassNote(LessonBuilder b) =>
        b.Read("bass", "On a bass",
            "Chords are a guitar thing: a bass plays their roots. The lesson's exercises play each chord's root on your bass, so " +
            "you can still learn the changes; the shapes are drawn for a guitar.");

    private static Step[] Intro(LessonBuilder b) => b.Guitar.IsBass ? [BassNote(b)] : [];

    public static IReadOnlyList<Step> EmAm(LessonBuilder b) =>
    [
        .. Intro(b),
        b.Read("em", "Em",
            "Em uses two fingers. Press with the fingertips, right behind the frets, the fingers arched so they don't touch the " +
            "strings next to them. Strum all the strings the box plays.\n\n" +
            "Then check it: pick the strings one by one. Every one should ring; if one buzzes or is dead, adjust that finger.",
            Boxes(b, "Em")),
        b.Watch("wem", "Check Em", "Strummed, then string by string, then strummed again.", Check(b, "Em")),
        b.Try("tem", "Your turn: Em", "Strum, then pick each string: all ringing?", Check(b, "Em")),
        b.Read("am", "Am",
            "Am takes three fingers. The low string isn't played: start the strum on the next one.",
            Boxes(b, "Am")),
        b.Try("tam", "Your turn: Am", "Strum, then pick each string.", Check(b, "Am")),
        b.Try("both", "Em and Am", "Two bars of each, a strum on every beat.", Each(b, 70, 2, "Em", "Am", "Em", "Am")),
        StrumQuiz(b, "quiz", "Em", "Am"),
    ];

    public static IReadOnlyList<Step> EAD(LessonBuilder b) =>
    [
        .. Intro(b),
        b.Read("e", "E", "E is Em with one finger more: the first finger adds the note that makes it major.", Boxes(b, "E")),
        b.Read("a", "A", "A packs three fingers into one fret. If they don't fit, angle them, or use one finger across.", Boxes(b, "A")),
        b.Read("d", "D", "D plays only the higher strings; start the strum where the box starts.", Boxes(b, "D")),
        b.Watch("watch", "E, A, D", "Two bars of each.", Each(b, 70, 2, "E", "A", "D", "A")),
        b.Try("try", "Your turn", "E, A, D, A. Wait mode lets you take your time over each change.", Each(b, 70, 2, "E", "A", "D", "A")),
        StrumQuiz(b, "quiz", "E", "A", "D"),
    ];

    public static IReadOnlyList<Step> GC(LessonBuilder b) =>
    [
        .. Intro(b),
        b.Read("g", "G", "G spans all the strings and the widest stretch so far: the fingers reach from the lowest string to the highest.", Boxes(b, "G")),
        b.Read("c", "C", "C is a diagonal of three fingers. Arch them well: the open strings between must ring.", Boxes(b, "C")),
        b.Read("gcd", "G, C and D",
            "These three are the chords of countless songs: they are the I, IV and V of G major (T6). Play them in a row and " +
            "you can strum along with a lot of music already.",
            Boxes(b, "G", "C", "D")),
        b.Watch("watch", "G, C, D", "A bar each, twice.", Each(b, 70, 1, "G", "C", "D", "G", "G", "C", "D", "G")),
        b.Try("try", "Your turn", "G, C, D, G.", Each(b, 70, 1, "G", "C", "D", "G", "G", "C", "D", "G")),
        StrumQuiz(b, "quiz", "G", "C", "D"),
    ];

    public static IReadOnlyList<Step> Changing(LessonBuilder b)
    {
        // The change on every second bar, then every bar, then every two beats.
        var chart = b.Guitar.Chart(70);
        string[] pair = ["G", "C"];
        var bar = 0;
        for (var k = 0; k < 4; k++) Common.Strum(chart, bar++, 1, Chord(pair[k / 2 % 2]), [0, 1, 2, 3]);
        for (var k = 0; k < 4; k++) Common.Strum(chart, bar++, 1, Chord(pair[k % 2]), [0, 1, 2, 3]);
        for (var k = 0; k < 4; k++)
        {
            chart.Chord(bar * 4, Chord(pair[0]), 2);
            chart.Chord(bar * 4 + 2, Chord(pair[1]), 2);
            bar++;
        }
        return
        [
            .. Intro(b),
            b.Read("pivot", "Pivot fingers",
                "Changing quickly comes from moving as little as possible. A finger on the same fret and string in both chords stays " +
                "down (a pivot); a finger on the same string slides along it (a guide). Look for them before you practise a change.\n\n" +
                "Move all the fingers together, as one shape, rather than one by one.",
                Boxes(b, "G", "C")),
            b.Read("minute", "One-minute changes",
                "Pick two chords and change between them for a minute, counting how many clean changes you make. Do it every day; the " +
                "number goes up quickly. RiffRind's version: changes that come faster and faster."),
            b.Watch("watch", "G to C", "Every second bar, then every bar, then every two beats.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Change on time even if the chord isn't perfect yet: the hand learns the move, then the shape.", b.Exercise(chart, Chords)),
        ];
    }

    public static IReadOnlyList<Step> Strumming(LessonBuilder b)
    {
        double[] pattern = [0, 1, 1.5, 2.5, 3, 3.5];
        var chart = b.Guitar.Chart(75);
        var bar = 0;
        foreach (var name in new[] { "G", "D", "Em", "C", "G", "D", "C", "C" })
            Common.Strum(chart, bar++, 1, Chord(name), pattern);
        return
        [
            .. Intro(b),
            b.Read("pattern", "A pattern on a progression",
                "Now T2.3's campfire pattern (down, down-up, up-down-up) on a progression: G, D, Em, C. Change chords on the " +
                "beat after the last up stroke; the hand keeps swinging through the change.",
                Common.Rhythm(pattern, strokes: true, sound: StrumSound(b, pattern, 75, "G", "D", "Em", "C"))),
            b.Watch("watch", "Listen", "G, D, Em, C, G, D, C.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Strum the progression with the pattern. If a change is late, simplify: downs only for that bar.", b.Exercise(chart, Chords)),
        ];
    }

    public static IReadOnlyList<Step> Power(LessonBuilder b)
    {
        var c = b.Guitar;
        var five = c.Tuning[0] + 7 - c.Tuning[1];
        var chart = b.Guitar.Chart(90);
        int[] roots = [0, 0, 3, 5, 0, 0, 5, 3];
        for (var bar = 0; bar < 2; bar++)
        {
            for (var i = 0; i < roots.Length; i++)
            {
                var f = roots[i];
                var up = f + five;
                var top = c.OctaveUp(0, f) is { } o ? o.Fret : -1;
                int[] shape = top >= 0 ? [f, up, top] : [f, up];
                int[] fingers = f == 0 ? [-1, up == 0 ? -1 : 1, top == 0 ? -1 : 2] : [1, five == 0 ? 1 : 3, five == 0 ? 1 : 4];
                chart.Chord(bar * 4 + i * 0.5, $"{c.NoteName(0, f)}5", shape, fingers, 0.5, Stroke.Down, Technique.PalmMute);
            }
        }

        return
        [
            b.Read("shapes", "Two and three fingers",
                "The power chord from T4.4: root and fifth, first and third finger. Add the octave with the fourth finger for a fuller " +
                "sound. The strings above aren't played: the fingers' undersides touch them lightly so they stay silent.",
                new NeckFigure(6, [new FigureDot(0, 3, "1", DotKind.Root), new FigureDot(1, 3 + five, five == 0 ? "1" : "3"), .. c.OctaveUp(0, 3) is { } oc ? [new FigureDot(oc.String, oc.Fret, five == 0 ? "1" : "4")] : Array.Empty<FigureDot>()], Lit: [0, 1, 2])),
            b.Watch("watch", "A power-chord riff", "Palm-muted eighths, the shape moving between three roots.", b.Exercise(chart, Hands with { FingerNumbers = true })),
            b.Try("try", "Your turn", "Keep the shape locked; the arm moves it.", b.Exercise(chart, Hands with { FingerNumbers = true })),
        ];
    }

    public static IReadOnlyList<Step> Muting(LessonBuilder b)
    {
        var c = b.Guitar;
        var five = c.Tuning[0] + 7 - c.Tuning[1];
        var chart = b.Guitar.Chart(80);
        for (var k = 0; k < 16; k++)
        {
            var f = k < 8 ? 3 : 5;
            chart.Chord(k, $"{c.NoteName(0, f)}5", [f, f + five], [1, five == 0 ? 1 : 3], 1, Stroke.Down);
        }
        return
        [
            b.Read("why", "Silence the rest",
                "A loud, driven chord picks up every string the pick touches. Strings you don't play must be kept quiet, so you can " +
                "strum freely instead of aiming.\n\n" +
                "Above the chord: lay the fretting fingers lightly over the higher strings. Below: the tip of the first finger touches " +
                "the string under the root, or the thumb over the neck mutes the low string."),
            b.Watch("watch", "Strummed freely", "Power chords strummed across all strings: only two may sound.", b.Exercise(chart, Hands)),
            b.Try("try", "Your turn", "Strum through all the strings, loudly. Only the chord's notes should be heard.", b.Exercise(chart, Hands)),
        ];
    }

    public static IReadOnlyList<Step> Barre(LessonBuilder b) =>
    [
        .. Intro(b),
        b.Read("f", "F",
            "The first barre: the first finger across all strings at the 1st fret, an E shape above it. Press with the bony side of " +
            "the finger, close to the fret wire; pull back a little with the arm instead of squeezing with the thumb.\n\n" +
            "Build it up: first the barre alone, string by string, then add the other fingers.",
            Boxes(b, "F")),
        b.Read("bm", "Bm", "An Am shape with a barre at the 2nd fret. The low string isn't played.", Boxes(b, "Bm")),
        b.Try("tf", "Check F", "Strummed, then string by string.", Check(b, "F")),
        b.Try("changes", "Barres in changes", "C, F, G, Am: the barre goes on and off.", Each(b, 60, 2, "C", "F", "G", "Am")),
        StrumQuiz(b, "quiz", "F", "Bm"),
    ];

    public static IReadOnlyList<Step> Arpeggio(LessonBuilder b)
    {
        var c = b.Guitar;
        var chart = b.Guitar.Chart(70);
        var bar = 0;
        foreach (var name in new[] { "Am", "C", "G", "Em" })
        {
            var chord = Chord(name);
            if (Shape(c, chord) is not { } shape)
            {
                Common.Strum(chart, bar++, 1, chord, [0, 1, 2, 3]); // a bass: the root
                continue;
            }
            var strings = Enumerable.Range(0, c.Strings).Where(s => shape.Frets[s] >= 0).ToArray();
            for (var i = 0; i < 8; i++)
            {
                var s = strings[i < strings.Length ? i : strings.Length - 1 - (i - strings.Length + 1) % strings.Length];
                chart.Note(bar * 4 + i * 0.5, s, shape.Frets[s], 4 - i * 0.5, shape.Fingers[s], Stroke.Down);
            }
            bar++;
        }
        return
        [
            .. Intro(b),
            b.Read("pick", "String by string",
                "Instead of strumming, pick the chord's strings one after the other and let them ring together: an arpeggio. Hold " +
                "the whole chord down the entire time, even the strings not yet played.",
                Boxes(b, "Am", "C", "G", "Em") with { Sound = ArpeggioSound(b, 80, out var starts, "Am", "C", "G", "Em"), MarkTimes = starts }),
            b.Watch("watch", "Arpeggios", "Am, C, G, Em, each picked up the strings and back.", b.Exercise(chart, Chords)),
            b.Try("try", "Your turn", "Let everything ring. The fingers stay down until the next chord.", b.Exercise(chart, Chords)),
        ];
    }
}
