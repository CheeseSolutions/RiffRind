using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>Technique unit 5: slides (docs/learn.md §4, P5).</summary>
internal static class P5
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    private static int SlideString(GuitarContext c) => Math.Min(2, c.Highest);

    /// <summary>
    /// A slide from <paramref name="from"/> to <paramref name="to"/>, arriving after <paramref name="beats"/> and ringing a
    /// beat there (one picked note: the landing isn't picked again).
    /// </summary>
    private static GuitarChartBuilder Slide(GuitarChartBuilder chart, double beat, int s, int from, int to, double beats = 1, Technique extra = Technique.None) =>
        chart.Note(beat, s, from, beats + 1, 3, Stroke.Down, extra).Slide(to);

    public static IReadOnlyList<Step> Slides(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = SlideString(c);
        var two = b.Guitar.Chart(70);
        two.Hand(0, 5);
        for (var k = 0; k < 4; k++) { Slide(two, k * 4, s, 5, 7); Slide(two, k * 4 + 2, s, 7, 5); }
        var five = b.Guitar.Chart(70);
        five.Hand(0, 3);
        for (var k = 0; k < 4; k++) { Slide(five, k * 4, s, 3, 8); Slide(five, k * 4 + 2, s, 8, 3); }
        Song Sound(double beats, Technique extra) { var p = b.Guitar.Phrase(80); Slide(p, 0, s, 5, 7, beats, extra); Slide(p, beats + 1.5, s, 7, 5, beats, extra); return b.Sound(p); }
        return
        [
            b.Read("what", "Gliding between notes",
                "Pick a note, keep the finger pressing and move it along the string to the next fret you want: the pitch glides " +
                "there without a new pick. Written / up and \\ down (5/7).\n\n" +
                "Keep the pressure all the way (the string goes dead the moment you let up) and arrive on time: the second note " +
                "lands on its beat, so start moving a little before it.",
                new NeckFigure(10, [new FigureDot(s, 5, "3"), new FigureDot(s, 7, "3")], Lit: [s])),
            b.Listen("hear", "Hear it right and wrong", "A good slide keeps sounding and lands in time.",
                [
                    ("right", "Right: pressure kept, on time", Sound(1, Technique.None)),
                    ("dead", "Pressure lost: the note dies on the way", Sound(1, Technique.Staccato)),
                    ("late", "Too slow: it lands late", Sound(2, Technique.None)),
                ]),
            b.Watch("watch", "Two frets", "Up from 5 to 7, back down to 5, with the third finger.", b.Exercise(two, View)),
            b.Try("try", "Your turn", "Slide on the {s" + s + "} string, 5 to 7 and back.", b.Exercise(two, View)),
            b.Try("five", "Five frets", "3 to 8 and back: a longer trip, the same timing.", b.Exercise(five, View)),
        ];
    }

    public static IReadOnlyList<Step> InOut(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = SlideString(c);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5);
        for (var k = 0; k < 4; k++)
        {
            // In: from two frets below, quickly; out: down the neck to nowhere as the hand lets go.
            chart.Note(k * 4 - 0.25 + (k == 0 ? 0.25 : 0), s, 5, 0.25, 3, Stroke.Down).Slide(7, unpitched: true).With(Technique.LinkNext);
            chart.Note(k * 4 + (k == 0 ? 0.25 : 0), s, 7, 2, 3).Slide(2, unpitched: true);
        }
        var p = b.Guitar.Phrase(80);
        p.Note(0, s, 5, 0.25, 3, Stroke.Down).Slide(7, unpitched: true).With(Technique.LinkNext);
        p.Note(0.25, s, 7, 1.5, 3).Slide(2, unpitched: true);
        var plain = b.Guitar.Phrase(80).Note(0.25, s, 7, 1.5, 3);
        return
        [
            b.Read("what", "From and to nowhere",
                "A slide doesn't need a starting note. Slide in: start a few frets below (or above) the note, pick, and glide up " +
                "to it as it starts. Slide out: after the note, keep pressing a moment as the hand moves away down the neck, " +
                "letting go as it goes.\n\n" +
                "Neither end has a pitch of its own: it's the swoop that matters. Charts mark them as slides without a target."),
            b.Listen("hear", "With and without", "The same note with a slide in and out, then plain.",
                [("with", "Slid in and out", b.Sound(p)), ("plain", "Plain: no swoop", b.Sound(plain))]),
            b.Try("try", "Your turn", "Slide into fret 7 from below, hold it, slide out down the neck.", b.Exercise(chart, View)),
        ];
    }
}
