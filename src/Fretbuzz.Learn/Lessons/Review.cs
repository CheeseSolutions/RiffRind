using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// A unit's review (docs/learn.md §4, §8): questions from every quiz of the unit's lessons, built for the player's
/// instrument, more often the kinds they missed (<see cref="LessonContext.Misses"/>), never the same kind twice in a row
/// when there is another.
/// </summary>
internal static class Review
{
    public const int Questions = 12;

    /// <summary>
    /// What a unit's review asks besides its lessons' quizzes: rhythm (T2) is played, not quizzed, in its lessons, so its
    /// review asks about note values and bars.
    /// </summary>
    public static Func<LessonBuilder, IEnumerable<QuizStep>>? ExtraFor(string unit) => unit == "T2" ? Rhythm : null;

    public static IReadOnlyList<Step> Of(LessonBuilder b, IReadOnlyList<Lesson> lessons, Func<LessonBuilder, IEnumerable<QuizStep>>? extra = null)
    {
        var intro = b.Read("what", "Review",
            "Questions from every lesson of this unit, mixed. The kinds you missed before come more often; the rest keep you sharp.\n\n" +
            "Take it whenever you like: it changes every time.");
        // Each lesson's quiz steps, as the lesson builds them for this instrument (its chords fingered as it fingers
        // them; the review's texts are theirs). (The unit's lessons: its own review isn't among them.)
        var quizzes = lessons.Where(l => l.Ready)
            .SelectMany(l => l.Build(b.Context).Steps.OfType<QuizStep>())
            .Where(q => q.Quiz.Count > 0).ToList();
        if (extra is not null) quizzes.AddRange(extra(b));
        if (quizzes.Count == 0) return [intro];
        var weights = quizzes.Select(q => 1 + 3 * b.Context.Misses.GetValueOrDefault(q.Title.Key)).ToArray();
        var last = -1;
        return
        [
            intro,
            b.Quiz("quiz", "Mixed questions", "From the whole unit.", Questions, (random, i) =>
            {
                if (i == 0) last = -1;
                var pick = Pick(random, weights, last);
                last = pick;
                var step = quizzes[pick];
                return step.Quiz.Ask(random, random.Next(step.Quiz.Count)) with { Kind = step.Title.Key };
            }),
        ];
    }

    private static readonly (string Name, string Beats)[] Values =
    [
        ("a whole note", "4"), ("a half note", "2"), ("a quarter note", "1"), ("an eighth note", "½"), ("a sixteenth note", "¼"),
        ("a dotted half note", "3"), ("a dotted quarter note", "1½"), ("an eighth-note triplet", "⅓"),
    ];

    private static readonly (string Signature, string Eighths)[] Bars = [("4/4", "8"), ("3/4", "6"), ("2/4", "4"), ("6/8", "6"), ("12/8", "12"), ("5/4", "10")];

    private static IEnumerable<QuizStep> Rhythm(LessonBuilder b)
    {
        string[] beats = ["4", "3", "2", "1½", "1", "½", "⅓", "¼"];
        yield return b.Quiz("values", "Note values", "How long notes last, in beats of 4/4.", 8, (random, i) =>
        {
            var (name, right) = Values[random.Next(Values.Length)];
            var (options, correct) = Shuffle(random, Text.Of(right), beats.Where(x => x != right).OrderBy(_ => random.Next()).Take(3).Select(Text.Of));
            return new Question(b.Ask("value", "How many beats does {value} last in 4/4?", Arg("value", name)), new Choose(options, correct));
        });
        string[] counts = ["4", "6", "8", "10", "12", "16"];
        yield return b.Quiz("bars", "Bars", "How many eighth notes fill a bar.", 6, (random, i) =>
        {
            var (signature, right) = Bars[random.Next(Bars.Length)];
            var (options, correct) = Shuffle(random, Text.Of(right), counts.Where(x => x != right).OrderBy(_ => random.Next()).Take(3).Select(Text.Of));
            return new Question(b.Ask("bar", "How many eighth notes fill a bar of {signature}?", Arg("signature", signature)), new Choose(options, correct));
        });
    }

    private static int Pick(Random random, double[] weights, int not)
    {
        var total = 0.0;
        for (var k = 0; k < weights.Length; k++) if (k != not || weights.Length == 1) total += weights[k];
        var at = random.NextDouble() * total;
        for (var k = 0; k < weights.Length; k++)
        {
            if (k == not && weights.Length > 1) continue;
            at -= weights[k];
            if (at <= 0) return k;
        }
        return weights.Length > 1 && not == weights.Length - 1 ? weights.Length - 2 : weights.Length - 1;
    }
}
