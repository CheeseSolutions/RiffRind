using RiffRind.Learn.Guitar;
using RiffRind.Songs.Guitar;
using RiffRind.Songs;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Technique unit 11: fingerstyle (docs/learn.md §4, P11). The charts say which finger plucks each note, so the
/// ghost hand plays with its fingers; nothing checks the player's fingers, only the notes.
/// </summary>
internal static class P11
{
    /// <summary>The ghost hands (the picking hand shows the fingers, each with its letter), fret numbers and the fretting fingers.</summary>
    private static readonly LessonView Finger = new() { Theory = false, FretNumbers = true, GhostHands = true, FingerNumbers = true, PluckMarks = true };

    /// <summary>
    /// A chord laid out for the picking hand: the thumb's bass note and the note it alternates with, and the notes the
    /// fingers take, low to high (i, m, a on a guitar's three highest strings). On a bass: root, fifth and octave.
    /// </summary>
    private sealed record Voices((int String, int Fret, int Finger) Bass, (int String, int Fret, int Finger) Alt, (int String, int Fret, int Finger)[] High);

    private static Voices Lay(GuitarContext c, string name)
    {
        var chord = Chord(name);
        if (Shape(c, chord) is not { } shape)
        {
            // A bass: the root low, the fifth and the octave above it.
            var (rs, rf) = c.Lowest(chord.Root, 7);
            var fifth = rs + 1 < c.Strings ? (rs + 1, rf + 2, -1) : (rs, rf, -1);
            var octave = rs + 2 < c.Strings ? (rs + 2, rf + 2, -1) : fifth;
            return new Voices((rs, rf, -1), fifth, [fifth, octave]);
        }
        var sounding = Enumerable.Range(0, shape.Frets.Length).Where(s => shape.Frets[s] >= 0).ToArray();
        var root = sounding.FirstOrDefault(s => c.Pitch(s, shape.Frets[s]) % 12 == chord.Root, sounding[0]);
        // The fingers take the three highest strings; the thumb alternates with a string between them and the root.
        var high = sounding.Where(s => s > root).TakeLast(3).ToArray();
        if (high.Length == 0) high = [sounding[^1]];
        var alt = root + 2 < high[0] && sounding.Contains(root + 2) ? root + 2 : root + 1 < high[0] && sounding.Contains(root + 1) ? root + 1 : root;
        (int, int, int) At(int s) => (s, shape.Frets[s], shape.Fingers[s]);
        return new Voices(At(root), At(alt), [.. high.Select(At)]);
    }

    /// <summary>A note of <paramref name="of"/>, plucked by the finger that has it: the thumb the bass and its
    /// alternate, the fingers the high notes (the highest three a, m, i from the top). A bass's part: the thumb the
    /// root, index and middle the two notes above it, as its lessons say. (The marks are what makes the ghost hand
    /// put its pick away: nothing else says a lesson is played with the fingers.)</summary>
    private static void Pluck(GuitarChartBuilder chart, double beat, Voices of, (int String, int Fret, int Finger) v, double beats)
    {
        chart.Note(beat, v.String, v.Fret, beats, v.Finger, Stroke.Unknown, Technique.LetRing);
        var high = Array.IndexOf(of.High, v);
        if (of.High.Length < 3 && v.Finger < 0)
        {
            chart.Plucked(v == of.Bass || high < 0 ? Songs.Guitar.Pluck.Thumb : (Songs.Guitar.Pluck)((int)Songs.Guitar.Pluck.Index + high));
            return;
        }
        chart.Plucked(v == of.Bass || v == of.Alt || high < 0 ? Songs.Guitar.Pluck.Thumb : (Songs.Guitar.Pluck)((int)Songs.Guitar.Pluck.Ring - (of.High.Length - 1 - high)));
    }

    /// <summary>p-i-m-a-m-i in 3/4, a bar per chord, every note ringing to the end of the bar.</summary>
    private static GuitarChartBuilder Pima(GuitarChartBuilder chart, GuitarContext c, string[] chords, double gap = 0)
    {
        for (var bar = 0; bar < chords.Length; bar++)
        {
            var v = Lay(c, chords[bar]);
            int[] order = [0, 1, 2, 1, 0];
            var at = bar * 3.0;
            Pluck(chart, at, v, v.Bass, 3);
            for (var k = 0; k < order.Length; k++)
            {
                var high = v.High[Math.Min(order[k], v.High.Length - 1)];
                Pluck(chart, at + 0.5 * (k + 1) + (k % 2 == 1 ? gap : 0), v, high, 3 - 0.5 * (k + 1));
            }
        }
        return chart;
    }

    private static readonly string[] PimaChords = ["Am", "C", "G", "Em"];

    /// <summary>A sound's chart on a guitar even on a bass (the lessons say so): the sound of the guitar pattern.</summary>
    private static GuitarChartBuilder GuitarPhrase(LessonBuilder b, double bpm, int beatsPerBar = 4) =>
        new(b.Guitar.Sounds, bpm, beatsPerBar, countInBars: 0);

    private static Step[] OnBass(LessonBuilder b, string name, string title, string body) =>
        b.Guitar.IsBass ? [b.Read(name, title, body)] : [];

    public static IReadOnlyList<Step> Fingers(LessonBuilder b)
    {
        var c = b.Guitar;
        var v = Lay(c, PimaChords[0]);
        string[] names = ["i", "m", "a"];
        var dots = new List<FigureDot> { new(v.Bass.String, v.Bass.Fret, "p", DotKind.Root) };
        for (var k = 0; k < v.High.Length; k++) dots.Add(new FigureDot(v.High[k].String, v.High[k].Fret, names[Math.Min(k, 2)]));
        var bar = Pima(c.Phrase(80, 3), c, [PimaChords[0]]);
        var sound = Pima(GuitarPhrase(b, 80, 3), c.Sounds, [PimaChords[0]]);
        var uneven = Pima(GuitarPhrase(b, 80, 3), c.Sounds, [PimaChords[0]], gap: 0.2);
        return
        [
            b.Read("what", "Thumb and fingers",
                "Fingerstyle drops the pick: the thumb and three fingers each take their own strings. The names come from classical " +
                "guitar: p (thumb), i (index), m (middle), a (ring). The thumb plays the bass strings, the fingers the three highest " +
                "strings, one each: i the lowest of them, a the highest.\n\n" +
                "Rest the fingers lightly on their strings, the thumb out in front of them, and pull each string toward the palm " +
                "with the fingertip (or nail). The ghost hand shows which finger takes which note.",
                new NeckFigure(5, dots, Lit: [.. dots.Select(d => d.String)], Sound: b.Sound(bar))),
            .. OnBass(b, "bass", "On a bass",
                "Bass players pluck with the fingers too, but differently: index and middle take turns on the same string. Here " +
                "the thumb takes the root and the fingers the fifth and the octave above it, as a finger-independence exercise. The " +
                "sounds are a guitar's."),
            b.Listen("hear", "Even and not", "p-i-m-a-m-i on {chord} at an even pace, then with every other note late.",
                [("even", "Even: one finger after the other", b.Sound(sound)), ("uneven", "Uneven: the fingers stumble", b.Sound(uneven))],
                null, Arg("chord", PimaChords[0])),
            b.Try("try", "p-i-m-a-m-i",
                "Thumb, then the fingers up and back down, one bar each on {a}, {b}, {c} and {d}. Let every note ring.",
                b.Exercise(Pima(b.Guitar.Chart(70, 3), c, PimaChords), Finger),
                Arg("a", PimaChords[0]), Arg("b", PimaChords[1]), Arg("c", PimaChords[2]), Arg("d", PimaChords[3])),
        ];
    }

    private static readonly string[] TravisChords = ["C", "C", "G", "G", "C", "C", "G", "G"];

    /// <summary>
    /// Travis picking, one bar per chord: the thumb on every beat (bass, alternate, bass, alternate), the fingers between
    /// (a then m). <paramref name="fingers"/> false: the thumb alone. <paramref name="late"/>: the thumb waits for the fingers.
    /// </summary>
    private static GuitarChartBuilder Travis(GuitarChartBuilder chart, GuitarContext c, string[] chords, bool fingers, double late = 0)
    {
        for (var bar = 0; bar < chords.Length; bar++)
        {
            var v = Lay(c, chords[bar]);
            var at = bar * 4.0;
            for (var k = 0; k < 4; k++)
            {
                Pluck(chart, at + k + (k % 2 == 1 ? late : 0), v, k % 2 == 0 ? v.Bass : v.Alt, 1);
                if (fingers && !c.IsBass) Pluck(chart, at + k + 0.5, v, k % 2 == 0 ? v.High[^1] : v.High[Math.Max(0, v.High.Length - 2)], 0.5);
            }
        }
        return chart;
    }

    public static IReadOnlyList<Step> TravisPicking(LessonBuilder b)
    {
        var c = b.Guitar;
        var guitar = c.Sounds;
        string[] two = ["C", "G"];
        return
        [
            b.Read("what", "A steady thumb",
                "Travis picking (after Merle Travis) keeps the thumb going like a bass player: on every beat, alternating between " +
                "the chord's root and another bass string. Over it the fingers pick the melody or the chord's top notes between " +
                "the thumb's beats.\n\n" +
                "The thumb never waits for the fingers: get it running on its own first, until it is automatic, then add the " +
                "fingers one note at a time."),
            .. OnBass(b, "bass", "On a bass",
                "Travis picking is a guitar pattern. Its thumb part alone, root and alternate bass on every beat, is the classic " +
                "country bass line: the exercises here play that part on your bass. The sounds are a guitar's."),
            b.Listen("hear", "Steady and not", "The pattern on {a} and {b} with a steady thumb, then with the thumb waiting for the fingers.",
                [("steady", "Steady: the thumb on every beat", b.Sound(Travis(GuitarPhrase(b, 90), guitar, two, true))), ("late", "Waiting: every other bass note late", b.Sound(Travis(GuitarPhrase(b, 90), guitar, two, true, 0.2)))],
                null, Arg("a", two[0]), Arg("b", two[1])),
            b.Try("thumb", "The thumb alone", "Root, alternate, root, alternate: {a} for two bars, {b} for two, twice.", b.Exercise(Travis(b.Guitar.Chart(70), c, TravisChords, false), Finger),
                Arg("a", two[0]), Arg("b", two[1])),
            .. c.IsBass ? Array.Empty<Step>() : new Step[]
            {
                b.Try("full", "Add the fingers",
                    "Now the fingers between the beats: a on the highest string, m on the next. The thumb keeps going.",
                    b.Exercise(Travis(b.Guitar.Chart(70), c, TravisChords, true), Finger)),
            },
        ];
    }

    private static readonly string[] PinchChords = ["Am", "C", "G", "Am"];

    /// <summary>
    /// One bar per chord: a pinch on 1 (the bass and the highest note together), the alternate bass on 2, a pluck on 3
    /// (the bass and every finger together), the alternate on 4. <paramref name="flam"/>: the fingers come after the thumb.
    /// </summary>
    private static GuitarChartBuilder Pinches(GuitarChartBuilder chart, GuitarContext c, string[] chords, double flam = 0)
    {
        for (var bar = 0; bar < chords.Length; bar++)
        {
            var v = Lay(c, chords[bar]);
            var at = bar * 4.0;
            Pluck(chart, at, v, v.Bass, 1);
            Pluck(chart, at + flam, v, v.High[^1], 1);
            Pluck(chart, at + 1, v, v.Alt, 1);
            Pluck(chart, at + 2, v, v.Bass, 1);
            foreach (var h in v.High) Pluck(chart, at + 2 + flam, v, h, 1);
            Pluck(chart, at + 3, v, v.Alt, 1);
        }
        return chart;
    }

    public static IReadOnlyList<Step> Pinch(LessonBuilder b)
    {
        var c = b.Guitar;
        var guitar = c.Sounds;
        string[] one = [PinchChords[0]];
        return
        [
            b.Read("what", "Together",
                "A pinch is the thumb and a finger plucking at the same moment, closing like a pinch: a bass note and a melody note " +
                "as one. A pluck is the thumb with all three fingers at once: the whole chord, no strum, every note as loud.\n\n" +
                "Both come from the fingers closing toward the palm together. Listen for one attack, not two: a thumb just before " +
                "the fingers smears it (a flam)."),
            .. OnBass(b, "bass", "On a bass",
                "On a bass the pinch is the root with its octave, the pluck root, fifth and octave: double stops, plucked " +
                "together. The sounds are a guitar's."),
            b.Listen("hear", "One attack or two", "A bar of pinch, bass, pluck, bass on {chord}: together, then with the fingers late.",
                [("together", "Together: one attack", b.Sound(Pinches(GuitarPhrase(b, 80), guitar, one))), ("flam", "A flam: the fingers after the thumb", b.Sound(Pinches(GuitarPhrase(b, 80), guitar, one, 0.12)))],
                null, Arg("chord", one[0])),
            b.Try("try", "Pinch and pluck",
                "Pinch on 1, the thumb alone on 2, pluck on 3, thumb on 4: {a}, {b}, {c}, {d}.",
                b.Exercise(Pinches(b.Guitar.Chart(70), c, PinchChords), Finger),
                Arg("a", PinchChords[0]), Arg("b", PinchChords[1]), Arg("c", PinchChords[2]), Arg("d", PinchChords[3])),
        ];
    }
}
