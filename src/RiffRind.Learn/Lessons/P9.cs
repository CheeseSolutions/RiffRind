using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>Technique unit 9: speed and feel (docs/learn.md §4, P9). Tremolo picking is measured for evenness after a try.</summary>
internal static class P9
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    public static IReadOnlyList<Step> Tremolo(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(2, c.Highest);
        var one = b.Guitar.Chart(70);
        one.Hand(0, 5);
        for (var k = 0; k < 4; k++) one.Note(k * 4, s, 7, 3.5, 3, Stroke.Down, Technique.Tremolo);
        var melody = b.Guitar.Chart(70);
        melody.Hand(0, 5);
        var frets = new[] { 5, 7, 8, 7, 5, 7, 5, 3 };
        for (var k = 0; k < frets.Length; k++) melody.Note(k * 2, s, frets[k], 2, frets[k] - 4, Stroke.Down, Technique.Tremolo);
        var even = b.Guitar.Phrase(70).Note(0, s, 7, 3.5, 3, Stroke.Down, Technique.Tremolo);
        var uneven = b.Guitar.Phrase(70);
        var random = new Random(6);
        for (var k = 0; k < 16; k++) uneven.Note(k * 0.2 + (random.NextDouble() - 0.5) * 0.1, s, 7, 0.2, 3, Stroke.Down);
        return
        [
            b.Read("what", "As fast as it goes, evenly",
                "Tremolo picking is one note picked down-up as fast as you can, steadily, so it sounds like one long, shimmering " +
                "note. Surf, metal and film music love it.\n\n" +
                "Pick from the wrist (or the thumb and fingers), not the arm, with the pick barely moving. Evenness first, " +
                "speed later: an even tremolo at moderate speed sounds better than a ragged fast one."),
            b.Listen("hear", "Even and ragged", "A steady tremolo, then an uneven one.",
                [("even", "Even", b.Sound(even)), ("uneven", "Uneven: the picks bunch up", b.Sound(uneven))]),
            b.Try("one", "One note", "Tremolo-pick fret 7 for each long note. After the try: picks a second and how even.", b.Exercise(one, View)),
            b.Try("melody", "A melody", "Tremolo on every note, changing frets without a gap.", b.Exercise(melody, View)),
        ];
    }

    public static IReadOnlyList<Step> Gallops(LessonBuilder b)
    {
        var c = b.Guitar;
        double[] forward = [0, 0.5, 0.75], back = [0, 0.25, 0.5];
        GuitarChartBuilder Riff(double[] pattern)
        {
            var chart = b.Guitar.Chart(90);
            for (var beat = 0; beat < 16; beat++)
                foreach (var p in pattern) chart.Note(beat + p, 0, 0, p == pattern[^1] ? 1 - p : pattern[Array.IndexOf(pattern, p) + 1] - p, -1, Stroke.Down, Technique.PalmMute);
            return chart;
        }
        return
        [
            b.Read("forward", "Da, da-da",
                "The gallop is an eighth and two sixteenths on every beat (1, & a, 2, & a): hooves. Played palm-muted on the low " +
                "string, all down strokes or down, down-up. It's T2.4's rhythm, now at speed.",
                Rhythm(forward, 4, 1, 4, sound: PulseSound(b, [], [.. Enumerable.Range(0, 4).SelectMany(k => forward.Select(p => k + p))], bars: 1, bpm: 90))),
            b.Try("tf", "The gallop", "Palm-muted on the open {low} string.", b.Exercise(Riff(forward), View)),
            b.Read("back", "Da-da, da",
                "Turned around, two sixteenths and an eighth (1 e &, 2 e &): the reverse gallop. Same hand, different push.",
                Rhythm(back, 4, 1, 4, sound: PulseSound(b, [], [.. Enumerable.Range(0, 4).SelectMany(k => back.Select(p => k + p))], bars: 1, bpm: 90))),
            b.Try("tb", "The reverse gallop", "Two quick ones, then the long one.", b.Exercise(Riff(back), View)),
        ];
    }

    public static IReadOnlyList<Step> Dynamics(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(2, c.Highest);
        int[] frets = [5, 7, 5, 7, 8, 7, 5, 7];
        Song Riff(Func<int, Technique> how, double length = 0.5)
        {
            var p = b.Guitar.Phrase(90);
            for (var k = 0; k < frets.Length; k++) p.Note(k * 0.5, s, frets[k], length, -1, Stroke.Down, how(k));
            return b.Sound(p);
        }
        var ring = b.Guitar.Phrase(70);
        var chord = c.IsBass ? Chord("E5") : Chord("Em");
        foreach (var (str, beat) in Enumerable.Range(0, Math.Min(4, c.Strings)).Select(k => (k, k * 0.5)))
            ring.Note(beat, str, Shape(c.Sounds, chord)?.Frets[str] is int f and >= 0 ? f : 0, 3 - beat, -1, Stroke.Down, Technique.LetRing);
        var chart = b.Guitar.Chart(90);
        chart.Hand(0, 5);
        for (var bar = 0; bar < 4; bar++)
        {
            for (var k = 0; k < frets.Length; k++)
            {
                chart.Note(bar * 4 + k * 0.5, s, frets[k], 0.5, frets[k] - 4, Stroke.Down,
                    k % 4 == 0 ? Technique.Accent : k == 7 ? Technique.Staccato : Technique.None);
            }
        }

        return
        [
            b.Read("what", "Loud, short, long",
                "Three things besides the notes: an accent (>) is played harder than the rest; staccato (a dot) is cut short, the " +
                "fretting hand letting off right after the pick; let ring keeps every note sounding into the next ones, the fingers " +
                "staying down.\n\n" +
                "They turn a line of notes into a phrase."),
            b.Listen("hear", "The same riff four ways", "Plain, accented, staccato, and a chord let ring.",
                [
                    ("plain", "Plain", Riff(_ => Technique.None)),
                    ("accents", "Accents on the beat", Riff(k => k % 2 == 0 ? Technique.Accent : Technique.None)),
                    ("staccato", "Staccato: every note short", Riff(_ => Technique.Staccato)),
                    ("ring", "Let ring: an arpeggio sounding on", b.Sound(ring)),
                ]),
            b.Try("try", "Your turn", "Accent the first of every four, cut the last note of the bar short.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Speed(LessonBuilder b)
    {
        var c = b.Guitar;
        var top = Math.Min(3, c.Highest);
        GuitarChartBuilder Run(double bpm)
        {
            var chart = b.Guitar.Chart(bpm);
            chart.Hand(0, 5);
            var beat = 0.0;
            for (var round = 0; round < 2; round++)
            {
                for (var s = 0; s <= top; s++)
                {
                    var (lo, hi) = P4.Box(c, s);
                    chart.Note(beat, s, lo, 0.5, 1, Stroke.Down).Note(beat + 0.5, s, hi, 0.5, hi - lo + 1, Stroke.Up);
                    beat += 1;
                }
                for (var s = top; s >= 0; s--)
                {
                    var (lo, hi) = P4.Box(c, s);
                    chart.Note(beat, s, hi, 0.5, hi - lo + 1, Stroke.Down).Note(beat + 0.5, s, lo, 0.5, 1, Stroke.Up);
                    beat += 1;
                }
            }
            return chart;
        }
        return
        [
            b.Read("how", "Speed comes from slow",
                "Speed is built, not forced. Play a passage slowly enough to be perfect, then a little faster, and back down when it " +
                "gets messy. Short bursts (four notes fast, a stop, four again) teach the hand the motion without tiring it.\n\n" +
                "Stay loose: tension is what stops you getting faster. If your forearm burns, slow down and shake it out.\n\n" +
                "Practice mode does this with any song: \"Faster after a good round\" raises the speed each time you play a " +
                "section well."),
            b.Try("slow", "At 60 %", "The pentatonic run, alternate picking, at 60 bpm.", b.Exercise(Run(60), View)),
            b.Try("mid", "At 80 %", "The same at 80.", b.Exercise(Run(80), View)),
            b.Try("full", "At full speed", "And at 100. If it falls apart, go back one step.", b.Exercise(Run(100), View)),
        ];
    }
}
