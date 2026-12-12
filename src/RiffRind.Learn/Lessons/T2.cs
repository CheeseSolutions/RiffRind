using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Theory unit 2: rhythm and time (docs/learn.md §4, T2). The tries are judged in time (wait mode off is the point:
/// the result says how early or late the notes came). Rhythms are played on an open string or an easy chord, so the
/// counting is all there is to think about.
/// </summary>
internal static class T2
{
    private static readonly LessonView Rhythm = new() { Theory = false, FretNumbers = true, Tab = true };

    /// <summary>A pattern repeated on the open low string for <paramref name="bars"/> bars.</summary>
    private static GuitarChartBuilder OnString(LessonBuilder b, double bpm, ReadOnlySpan<double> pattern, int bars, int beatsPerBar = 4, int s = 0, bool alternate = false)
    {
        var chart = b.Guitar.Chart(bpm, beatsPerBar);
        for (var k = 0; k < bars; k++)
        {
            for (var i = 0; i < pattern.Length; i++)
            {
                var next = i + 1 < pattern.Length ? pattern[i + 1] : beatsPerBar;
                var whole = Math.Abs(pattern[i] - Math.Round(pattern[i])) < 1e-6;
                chart.Note(k * beatsPerBar + pattern[i], s, 0, Math.Min(1.5, next - pattern[i]), stroke: alternate && !whole ? Stroke.Up : Stroke.Down);
            }
        }

        return chart;
    }

    private const string InTime =
        "Wait mode is fine for a first look, but rhythm is about time: switch it off and play along with the click. Afterwards " +
        "RiffRind says how early or late your notes were on average, and how much they spread.";

    public static IReadOnlyList<Step> Beat(LessonBuilder b)
    {
        double[] quarters = [0, 1, 2, 3];
        var slow = b.Exercise(OnString(b, 70, quarters, 4), Rhythm);
        var fast = b.Exercise(OnString(b, 100, quarters, 4), Rhythm);
        return
        [
            b.Read("pulse", "The beat",
                "Music has a pulse you can tap your foot to: the beat. How fast it goes is the tempo, counted in beats per minute " +
                "(bpm). 60 bpm is one beat a second; 120 is two.\n\n" +
                "The click in the lessons is the beat. Tap your foot with it.",
                RhythmFigure(quarters, 1, RhythmSound(b, quarters, bpm: 70))),
            b.Read("bars", "Bars",
                "Beats come in groups, usually of four, called bars (or measures). We count them: 1 2 3 4, 1 2 3 4. The first " +
                "beat of a bar feels the strongest.\n\n" +
                "On the highway a bar line crosses the neck at every bar's first beat, and the count-in before an exercise is one bar.",
                Common.Rhythm(quarters, 4, 2, 1, sound: RhythmSound(b, quarters, 4, 2, 70))),
            b.Watch("watch", "One note per beat", "The open {low} string on every beat, at 70 bpm. Count along out loud: 1 2 3 4.", slow),
            b.Try("try", "Your turn, at 70", "Play the open {low} string on every beat, counting. " + InTime, slow),
            b.Try("faster", "Now at 100", "The same, faster. Keep the strokes small, so they don't rush.", fast),
        ];
    }

    private static RhythmFigure RhythmFigure(ReadOnlySpan<double> pattern, int bars, Song? sound) => Common.Rhythm(pattern, 4, bars, 1, sound: sound);

    public static IReadOnlyList<Step> Values(LessonBuilder b)
    {
        double[] whole = [0], halves = [0, 2], quarters = [0, 1, 2, 3], eighths = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5];
        double[] mixed = [0, 1, 1.5, 2, 3];
        var chart = b.Guitar.Chart(70);
        var at = 0;
        foreach (var pattern in new[] { quarters, mixed, quarters, eighths })
        {
            for (var i = 0; i < pattern.Length; i++)
            {
                var next = i + 1 < pattern.Length ? pattern[i + 1] : 4;
                chart.Note(at + pattern[i], 0, 0, Math.Min(1.5, next - pattern[i]), stroke: Math.Abs(pattern[i] % 1) > 0.1 ? Stroke.Up : Stroke.Down);
            }
            at += 4;
        }
        var exercise = b.Exercise(chart, Rhythm);
        var rest = new RhythmFigure(4, 1, [new RhythmNote(0, 1), new RhythmNote(1, 1, Rest: true), new RhythmNote(2, 1), new RhythmNote(3, 1, Rest: true)], 2, RhythmSound(b, [0, 2], bpm: 70));
        return
        [
            b.Read("long", "Long notes",
                "Notes last different lengths, counted in beats. A whole note lasts the whole bar (4 beats), a half note 2 beats, a " +
                "quarter note 1 beat.\n\n" +
                "On the highway a long note has a tail: hold it until the tail ends. Here: one whole note, then two halves.",
                new RhythmFigure(4, 2, [new RhythmNote(0, 4), new RhythmNote(4, 2), new RhythmNote(6, 2)], 2, Song(b, [(0, 4), (4, 2), (6, 2)]))),
            b.Read("eighths", "Eighth notes",
                "Split a beat in two and you get eighth notes, two per beat. Count them \"1 & 2 & 3 & 4 &\": the numbers on the " +
                "beat, \"&\" (and) halfway between.",
                Common.Rhythm(eighths, sound: RhythmSound(b, eighths, bpm: 70))),
            b.Read("rests", "Rests",
                "A rest is a beat (or part of one) of silence. It's counted like a note, just not played: stop the string by " +
                "touching it with your fretting hand or the side of your picking hand.\n\n" +
                "Here: play, rest, play, rest.", rest),
            b.Read("together", "Putting them together",
                "The exercise has a bar of quarters, a bar with two eighths in it (1, 2 &, 3, 4), quarters again and a bar of eighths.\n\n" +
                "Play the eighths down-up: down on the numbers, up on the \"&\".",
                Common.Rhythm(mixed, strokes: true, sound: RhythmSound(b, mixed, bpm: 70))),
            b.Watch("watch", "Watch and count", "Count the numbers and the \"&\"s out loud while it plays.", exercise),
            b.Try("try", "Your turn", "Play the four bars. " + InTime, exercise),
        ];
    }

    private static Song Song(LessonBuilder b, ReadOnlySpan<(double Beat, double Length)> notes)
    {
        var chart = b.Guitar.Phrase(70);
        foreach (var (beat, length) in notes) chart.Note(beat, 0, 0, length);
        return chart.Build(b.LessonId, "");
    }

    /// <summary>A bar of one pattern, then a bar of the other, strummed on Em.</summary>
    private static Song TwoPatterns(LessonBuilder b, double[] first, double[] second)
    {
        var chart = b.Guitar.Sounds.Phrase(70);
        Strum(chart, 0, 2, Chord("Em"), first);
        Strum(chart, 2, 2, Chord("Em"), second);
        return chart.Build(b.LessonId, "");
    }

    private static readonly double[][] Patterns =
    [
        [0, 1, 2, 3],                       // downs on the beat
        [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5],   // down-up eighths
        [0, 1, 1.5, 2, 3],                  // D D U D D
        [0, 1, 1.5, 2.5, 3, 3.5],           // D D U _ U D U: the "campfire" strum
    ];

    public static IReadOnlyList<Step> Strumming(LessonBuilder b)
    {
        var c = b.Guitar;
        var em = Chord("Em");
        GuitarChartBuilder Pattern(int p, double bpm)
        {
            var chart = b.Guitar.Chart(bpm);
            Strum(chart, 0, 4, em, Patterns[p]);
            return chart;
        }
        var view = Chords with { Tab = false };
        return
        [
            b.Read("pendulum", "The pendulum",
                "Strumming is a pendulum: the picking hand swings down on every beat and up on every \"&\", all the time, " +
                "steadily. A pattern decides only which swings touch the strings.\n\n" +
                "Missing on purpose keeps the time: the hand still swings, just past the strings.",
                Common.Rhythm(Patterns[1], strokes: true)),
            c.IsBass
                ? b.Read("em.bass", "On one string", "On a bass the patterns are played on the open {low} string: the rhythm is the same.")
                : b.Read("em", "Em, the easiest chord",
                    "All the patterns use Em, one of the easiest chords: fret it as the box shows (the numbers are your fingers, a ring " +
                    "is an open string, × a string left out). Strum only the strings it plays.", Boxes(b, "Em")),
            b.Read("p1", "Pattern 1 and 2", "First only downs, on the beats. Then down-up eighths: every swing strikes.",
                Common.Rhythm(Patterns[1], strokes: true, sound: TwoPatterns(b, Patterns[0], Patterns[1])) with { MarkTimes = At(70, Patterns[1].Select(p => 8 + p)) }),
            b.Watch("w1", "Downs and eighths", "Pattern 2: down-up eighths on Em.", b.Exercise(Pattern(1, 70), view)),
            b.Try("t1", "Your turn", "Strum eighths, down-up, on Em. " + InTime, b.Exercise(Pattern(1, 70), view)),
            b.Read("p3", "Pattern 3: missing on purpose",
                "Down, down-up, down, down: 1, 2 &, 3, 4. The hand swings up after 1 and after 3 too, but misses the strings.",
                Common.Rhythm(Patterns[2], strokes: true, sound: StrumSound(b, Patterns[2], 70, "Em", "Em"))),
            b.Try("t3", "Pattern 3", "Down, down-up, down, down. Keep swinging through the misses.", b.Exercise(Pattern(2, 70), view)),
            b.Read("p4", "Pattern 4",
                "The one you hear around every campfire: down, down-up, up-down-up (1, 2 &, & 4 &). The miss is on beat 3: the " +
                "hand goes down past the strings and the next stroke is up.",
                Common.Rhythm(Patterns[3], strokes: true, sound: StrumSound(b, Patterns[3], 70, "Em", "Em"))),
            b.Watch("w4", "Pattern 4", "Down, down-up, (miss), up, down-up.", b.Exercise(Pattern(3, 70), view)),
            b.Try("t4", "Your turn", "Pattern 4 on Em. Slow is fine; keep the hand swinging.", b.Exercise(Pattern(3, 70), view)),
        ];
    }

    public static IReadOnlyList<Step> Sixteenths(LessonBuilder b)
    {
        double[] sixteenths = [0, 0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.25, 2.5, 2.75, 3, 3.25, 3.5, 3.75];
        double[] dotted = [0, 1.5, 2, 3.5];
        double[] gallop = [0, 0.5, 0.75, 1, 1.5, 1.75, 2, 2.5, 2.75, 3, 3.5, 3.75];
        var c16 = b.Guitar.Chart(60);
        for (var k = 0; k < 2; k++)
            for (var i = 0; i < 16; i++) c16.Note(k * 4 + i * 0.25, 0, 0, 0.25, stroke: i % 2 == 0 ? Stroke.Down : Stroke.Up);
        return
        [
            b.Read("sixteenths", "Sixteenth notes",
                "Split each beat in four and you have sixteenth notes. Count \"1 e & a 2 e & a\": the numbers on the beat, " +
                "\"&\" halfway, \"e\" and \"a\" in between.\n\n" +
                "Alternate the pick: down on 1 and &, up on e and a.",
                Common.Rhythm(sixteenths, subdivision: 4, strokes: false, sound: RhythmSound(b, sixteenths, bpm: 60))),
            b.Try("t16", "Sixteenths", "Two bars of sixteenths on the open {low} string at 60 bpm, down-up. " + InTime, b.Exercise(c16, Rhythm)),
            b.Read("dots", "Dots and ties",
                "A dot after a note adds half its length: a dotted quarter lasts one and a half beats. A tie joins two notes into " +
                "one long one, played once.\n\n" +
                "Here: dotted quarter, eighth, dotted quarter, eighth (1, &-of-2, 3, &-of-4).",
                Common.Rhythm(dotted, sound: RhythmSound(b, dotted, bpm: 70))),
            b.Try("tdots", "A dotted rhythm", "Play the dotted rhythm for four bars. Count all the eighths in your head.", b.Exercise(OnString(b, 70, dotted, 4), Rhythm)),
            b.Read("gallop", "The gallop",
                "An eighth and two sixteenths, over and over: \"1, & a, 2, & a\". It sounds like hooves, and it's all over metal.",
                Common.Rhythm(gallop, subdivision: 4, sound: RhythmSound(b, gallop, bpm: 70))),
            b.Try("tgallop", "The gallop", "Gallop on the open {low} string at 70 bpm: down, down-up.", b.Exercise(OnString(b, 70, gallop, 4), Rhythm)),
        ];
    }

    public static IReadOnlyList<Step> Syncopation(LessonBuilder b)
    {
        double[] straight = [0, 1, 2, 3];
        double[] offbeats = [0.5, 1.5, 2.5, 3.5];
        double[] pushed = [0, 1, 1.5, 2.5, 3.5];
        var chart = b.Guitar.Chart(70);
        for (var bar = 0; bar < 4; bar++)
        {
            foreach (var p in pushed)
                chart.Note(bar * 4 + p, 0, 0, 0.5, stroke: Math.Abs(p % 1) > 0.1 ? Stroke.Up : Stroke.Down);
        }

        return
        [
            b.Read("off", "Off the beat",
                "Most notes land on the beat. Syncopation puts them on the \"&\" instead, and leaves the beat empty: the music " +
                "pulls against the pulse, which makes it groove.",
                Common.Rhythm(offbeats, sound: PulseSound(b, straight, offbeats, bpm: 70)) with { MarkTimes = At(70, offbeats) }),
            b.Read("push", "A push",
                "Here the notes on 2 & and 3 & come a half beat early and the beats 3 and 4 are left out: 1, 2, &, &, &. Keep the " +
                "pendulum swinging; the up strokes play the pushed notes.",
                Common.Rhythm(pushed, strokes: true, sound: PulseSound(b, straight, pushed, bpm: 70)) with { MarkTimes = At(70, pushed) }),
            b.Watch("watch", "Listen to the push", "Count 1 & 2 & 3 & 4 & out loud and hear which ones are played.", b.Exercise(chart, Rhythm)),
            b.Try("try", "Your turn", "Play the pushed rhythm. " + InTime, b.Exercise(chart, Rhythm)),
        ];
    }

    public static IReadOnlyList<Step> Triplets(LessonBuilder b)
    {
        var c = b.Guitar;
        double[] triplets = [0, 1 / 3.0, 2 / 3.0, 1, 4 / 3.0, 5 / 3.0, 2, 7 / 3.0, 8 / 3.0, 3, 10 / 3.0, 11 / 3.0];
        double[] swing = [0, 2 / 3.0, 1, 5 / 3.0, 2, 8 / 3.0, 3, 11 / 3.0];
        // The shuffle: root and fifth, then root and sixth, swung (E5–E6 in standard).
        var shuffle = b.Guitar.Chart(80);
        var s1 = Math.Min(1, c.Highest);
        var five = c.Tuning[0] + 7 - c.Tuning[s1];
        for (var bar = 0; bar < 4; bar++)
        {
            for (var i = 0; i < swing.Length; i++)
            {
                var beat = bar * 4 + swing[i];
                var fret = (i / 2) % 2 == 0 ? five : five + 2;
                shuffle.Note(beat, 0, 0, 0.5, stroke: Stroke.Down);
                shuffle.Note(beat, s1, fret, 0.5, stroke: Stroke.Down);
            }
        }

        return
        [
            b.Read("three", "Three in a beat",
                "A beat can be split in three as well as in two: triplets. Count \"1 trip let 2 trip let\".",
                Common.Rhythm(triplets, subdivision: 3, sound: RhythmSound(b, triplets, bpm: 70))),
            b.Read("swing", "Swing",
                "Swing plays eighths unevenly: the first of each pair is long, the second short, like the first and last note of a " +
                "triplet (\"1 – let 2 – let\"). Blues and rock'n'roll shuffles live on it.",
                Common.Rhythm(swing, subdivision: 3, sound: RhythmSound(b, swing, bpm: 80))),
            b.Read("shuffle", "The shuffle",
                "The classic rock'n'roll rhythm: the open {low} string with the {s1} string, two frets apart, swung. All down strokes.",
                new TabFigure([(0, 0), (s1, five), (0, 0), (s1, five + 2)])),
            b.Watch("watch", "Listen to the shuffle", "Feel the long-short of every pair.", b.Exercise(shuffle, Hands)),
            b.Try("try", "Your turn",
                "Play the shuffle. Two strings at once are hard to judge, so start with wait mode, then play it in time.", b.Exercise(shuffle, Hands)),
        ];
    }

    public static IReadOnlyList<Step> Signatures(LessonBuilder b)
    {
        var c = b.Guitar;
        double[] waltz = [0, 1, 2];
        var chart3 = b.Guitar.Chart(90, 3);
        for (var bar = 0; bar < 8; bar++)
        {
            chart3.Note(bar * 3, 0, 0, 1, stroke: Stroke.Down);
            for (var k = 1; k < 3; k++) chart3.Note(bar * 3 + k, Math.Min(2, c.Highest), 0, 1, stroke: Stroke.Down);
        }
        var chart6 = b.Guitar.Chart(150, 6);
        for (var bar = 0; bar < 6; bar++)
        {
            for (var k = 0; k < 6; k++)
                chart6.Note(bar * 6 + k, k % 3 == 0 ? 0 : Math.Min(2, c.Highest), 0, 1, stroke: Stroke.Down);
        }

        return
        [
            b.Read("sig", "How many beats",
                "The time signature says how a bar is counted. 4/4: four quarter-note beats, the most common by far. 3/4: three " +
                "beats, the waltz (ONE two three). The top number is how many, the bottom the note value that gets the count.",
                Common.Rhythm(waltz, 3, 2, 1, sound: RhythmSound(b, waltz, 3, 2, 90))),
            b.Try("waltz", "A waltz", "Low string on 1, a higher open string on 2 and 3: ONE two three. In time.", b.Exercise(chart3, Rhythm)),
            b.Read("68", "6/8 and 12/8",
                "6/8 has six eighth notes in a bar, felt as two groups of three: ONE two three FOUR five six. 12/8 is four such " +
                "groups: a slow blues often feels like that.\n\n" +
                "Odd meters exist too: 5/4 is counted 1 2 3 1 2, 7/8 is 1 2 1 2 1 2 3. They come up in prog and metal.",
                Common.Rhythm([0, 1, 2, 3, 4, 5], 6, 1, 1, sound: PulseSound(b, [0, 3], [1, 2, 4, 5], 6, 2, 150))),
            b.Try("t68", "6/8", "The low string on ONE and FOUR, a higher open string between. Feel two big beats per bar.", b.Exercise(chart6, Rhythm)),
        ];
    }
}
