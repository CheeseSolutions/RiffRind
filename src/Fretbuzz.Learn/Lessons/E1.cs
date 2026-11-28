using Fretbuzz.Songs;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Ear course, units 1 and 2.1 (docs/learn.md §4): sounds from the synthesized guitar through the seat's tone, played
/// by themselves when a question comes; answers chosen, or played back on the instrument.
/// </summary>
internal static class E1
{
    /// <summary>Two notes one after the other.</summary>
    private static Song Two(LessonBuilder b, int low, int high, bool together = false)
    {
        var c = SoundContext(b.Context);
        var chart = new ChartBuilder(c, 70, countInBars: 0);
        var first = Where(c, low) ?? (0, 0);
        var second = Where(c, high, together ? first.String + 1 : 0) ?? Where(c, high) ?? (0, 0);
        chart.Note(0, first.String, first.Fret, together ? 3 : 1.5);
        chart.Note(together ? 0 : 1.5, second.String, second.Fret, together ? 3 : 2);
        return chart.Build(b.LessonId, "");
    }

    /// <summary>A pitch in the instrument's comfortable range, from a few frets up its second string.</summary>
    private static int Pitch(LessonBuilder b, Random random) => SoundContext(b.Context).Tuning[Math.Min(1, b.Context.Highest)] + random.Next(10);

    public static IReadOnlyList<Step> HigherLower(LessonBuilder b) =>
    [
        b.Read("listen", "Higher or lower",
            "Ear training starts with the simplest question: is the second note higher or lower than the first, or the same? Early " +
            "on the notes are far apart; then they come closer.\n\n" +
            "Listen to the whole sound, then sing or hum both notes if you're unsure: your voice knows which way it moved."),
        b.Quiz("quiz", "Higher, lower or the same?", "Two notes are played. Choose how the second one moved. Hear them again as often as you like.", 10, (random, i) =>
        {
            var first = Pitch(b, random);
            var gap = Math.Max(1, 7 - i / 2) * (random.Next(2) == 0 ? 1 : -1);
            var same = random.Next(6) == 0;
            var second = same ? first : first + gap;
            Text[] options = [b.Shared("higher", "Higher"), b.Shared("lower", "Lower"), b.Shared("same", "The same")];
            return new Question(b.Ask("which", "How did the second note move?"), new Choose(options, same ? 2 : gap > 0 ? 0 : 1), Two(b, first, second), Ear: true);
        }),
    ];

    public static IReadOnlyList<Step> PlayBack(LessonBuilder b) =>
    [
        b.Read("find", "Finding a note",
            "A note is played; find it on your {instrument}. Play any note, listen whether it's higher or lower than the one you " +
            "heard, and move toward it, fret by fret. With practice you'll land closer at the first try.\n\n" +
            "At first any octave counts; later it must be the same note in the same octave."),
        b.Quiz("quiz", "Play it back", "Listen, then find the note on your {instrument}. Hear it again as often as you need.", 8, (random, i) =>
        {
            var c = b.Context;
            var s = random.Next(Math.Min(3, c.Strings));
            var f = random.Next(8);
            var pitch = c.Pitch(s, f);
            var anyOctave = i < 4;
            var chart = new ChartBuilder(c, 70, countInBars: 0).Note(0, s, f, 3);
            return new Question(b.Ask(anyOctave ? "any" : "exact", anyOctave ? "Play this note (any octave)." : "Play this note, in the same octave."),
                new PlayNote(pitch, anyOctave, (s, f)), chart.Build(b.LessonId, ""), Ear: true);
        }),
    ];

    private static QuizStep Intervals(LessonBuilder b, string name, string title, int[] kinds, int count)
    {
        return b.Quiz(name, title, "An interval is played, low note first. Which is it?", count, (random, i) =>
        {
            var low = Pitch(b, random);
            var semis = kinds[random.Next(kinds.Length)];
            var options = kinds.Select(k => Interval(b, k)).ToArray();
            return new Question(b.Ask("name", "Which interval is this?"), new Choose(options, Array.IndexOf(kinds, semis)), Two(b, low, low + semis), Ear: true);
        });
    }

    private static QuizStep PlayIntervals(LessonBuilder b, string name, int[] kinds, int count)
    {
        var c = b.Context;
        return b.Quiz(name, "Play it back from the root", "The root is shown and an interval above it is played. Play the upper note.", count, (random, i) =>
        {
            var (s, f) = LowNote(c, random);
            var semis = kinds[random.Next(kinds.Length)];
            var root = c.Pitch(s, f);
            var chart = new ChartBuilder(c, 70, countInBars: 0).Note(0, s, f, 1.5);
            var up = Where(c, root + semis, s) ?? (s, f + semis);
            chart.Note(1.5, up.String, up.Fret, 2);
            return new Question(b.Ask("back", "Play the upper note of the interval above this {note}.", Arg("note", c.NoteName(s, f))),
                new PlayNote(root + semis, false, up), chart.Build(b.LessonId, ""), Dot(c, s, f, 9), Ear: true);
        });
    }

    /// <summary>Songs people know that start with each interval: a way into hearing them.</summary>
    private const string Songs =
        "Many people remember intervals by songs that start with them. Find your own: a song you know well whose first two " +
        "notes make the interval. Well-known ones: a perfect fourth starts \"Here Comes the Bride\", a perfect fifth \"Twinkle, " +
        "Twinkle\" (on the second \"twinkle\"), an octave \"Somewhere over the Rainbow\", a major third \"Oh When the Saints\".";

    public static IReadOnlyList<Step> Common4(LessonBuilder b)
    {
        int[] kinds = [3, 4, 5, 7, 12];
        return
        [
            b.Read("character", "Each one's character",
                "Thirds are sweet: the minor third darker, the major brighter. The fourth sounds like a call, open and expecting. The " +
                "fifth is strong and empty, the power chord. The octave is the same note again.\n\n" + Songs,
                new NeckFigure(12, [.. kinds.Select(k => new FigureDot(0, 3 + k, IntervalShort(k))), new FigureDot(0, 3, "1", DotKind.Root)], Lit: [0])),
            Intervals(b, "name", "Name the interval", kinds, 10),
            PlayIntervals(b, "play", kinds, 6),
        ];
    }

    public static IReadOnlyList<Step> All(LessonBuilder b)
    {
        int[] kinds = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        return
        [
            b.Read("rest", "The rest of them",
                "The minor second grinds, the major second steps. Sixths are wide and warm. The minor seventh is bluesy and open, the " +
                "major seventh almost an octave and very tense. The tritone sounds like it's on the edge.\n\n" +
                "Twelve options make this hard: hear each one again until it has a face for you."),
            Intervals(b, "name", "Name the interval", kinds, 12),
            PlayIntervals(b, "play", kinds, 8),
        ];
    }

    public static IReadOnlyList<Step> MajorMinor(LessonBuilder b) =>
    [
        b.Read("colours", "Two colours",
            "Major chords sound bright, open, settled; minor chords dark, sad or serious. It's one note, the third, a half step " +
            "apart (T4.2).\n\n" +
            "Listen to the pair: the same root, major then minor.",
            null),
        b.Read("pair", "Hear the difference", "E, then Em. Then A and Am.", Boxes(b, "E", "Em", "A", "Am")),
        b.Quiz("quiz", "Major or minor?", "A chord is played on a random root. Major or minor?", 12,
            (random, i) => T4.KindByEar(b, random, ["", "m"], ["Major", "Minor"])),
    ];
}
