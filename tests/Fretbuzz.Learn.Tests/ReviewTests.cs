using Fretbuzz.Learn.Guitar;
using Fretbuzz.Learn;

namespace Fretbuzz.Learn.Tests;

public class ReviewTests
{
    [Fact]
    public void Every_theory_unit_has_a_review_with_questions()
    {
        var theory = Curriculum.Courses.First(c => c.Id == "theory");
        foreach (var unit in theory.Units)
        {
            var review = unit.Lessons[^1];
            Assert.Equal(unit.Id + ".R", review.Id);
            Assert.True(unit.Lessons.Any(l => l.Ready && l != review) == false || review.Build(GuitarContext.Standard).Steps.OfType<QuizStep>().Any(), unit.Id);
            if (!unit.Lessons.Any(l => l.Ready && l != review)) continue;
            var quiz = Assert.Single(review.Build(GuitarContext.Standard).Steps.OfType<QuizStep>(), _ => true);
            var random = new Random(1);
            for (var i = 0; i < quiz.Quiz.Count; i++) Assert.NotNull(quiz.Quiz.Ask(random, i).Kind);
        }
    }

    [Fact]
    public void A_review_asks_more_of_what_was_missed()
    {
        var unit = Curriculum.Courses.First(c => c.Id == "theory").Units.First(u => u.Id == "T6");
        var plain = Kinds(unit, GuitarContext.Standard);
        var weak = plain.GroupBy(k => k).OrderBy(g => g.Count()).First().Key;
        var missed = Kinds(unit, GuitarContext.Standard with { Misses = new Dictionary<string, double> { [weak] = 1 } });
        Assert.True(missed.Count(k => k == weak) > 2 * plain.Count(k => k == weak) + 5,
            $"{weak}: {plain.Count(k => k == weak)} asked before, {missed.Count(k => k == weak)} after missing it");
    }

    private static List<string> Kinds(Unit unit, GuitarContext context)
    {
        var quiz = unit.Lessons[^1].Build(context).Steps.OfType<QuizStep>().Single();
        var kinds = new List<string>();
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            for (var i = 0; i < quiz.Quiz.Count; i++) kinds.Add(quiz.Quiz.Ask(random, i).Kind!);
        }
        return kinds;
    }
}
