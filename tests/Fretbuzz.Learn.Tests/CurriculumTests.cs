using Fretbuzz.Songs;

namespace Fretbuzz.Learn.Tests;

public sealed class CurriculumTests
{
    public static TheoryData<string> ReadyLessons()
    {
        var data = new TheoryData<string>();
        foreach (var lesson in Curriculum.All.Where(l => l.Ready)) data.Add(lesson.Id);
        return data;
    }

    [Fact]
    public void Ids_are_unique_and_the_path_names_only_known_lessons_once()
    {
        var ids = Curriculum.All.Select(l => l.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(Curriculum.Path.Count, Curriculum.Path.Distinct().Count());
        Assert.All(Curriculum.Path, id => Assert.Contains(id, ids));
        Assert.Equal(ids.Count, Curriculum.InPathOrder().Count());
    }

    [Fact]
    public void Continue_walks_the_path_over_what_is_done()
    {
        Assert.Equal("P1.1", Curriculum.Next(_ => false)?.Id);
        Assert.Equal("T1.1", Curriculum.Next(id => id is "P1.1" or "P1.2")?.Id);
        Assert.Null(Curriculum.Next(_ => true));
    }

    [Theory]
    [MemberData(nameof(ReadyLessons))]
    public void A_lesson_builds_for_every_instrument_with_playable_charts(string id)
    {
        var lesson = Curriculum.Find(id)!;
        foreach (var context in Curriculum.Contexts)
        {
            var plan = lesson.Build(context);
            Assert.NotEmpty(plan.Steps);
            foreach (var step in plan.Steps)
            {
                if (step is WatchStep or TryStep)
                {
                    var exercise = step is WatchStep w ? w.Exercise : ((TryStep)step).Exercise;
                    Playable(exercise.Song, context, minNotes: 4);
                    Assert.True(exercise.FirstNote >= 60 / exercise.Song.Tempos[0].Bpm * 4 - 1e-9, "a bar of count-in comes first");
                }
                if (step is ReadStep { Figure: { } figure })
                {
                    if (figure.Sound is { } sound) Playable(sound, context, minNotes: 1);
                    var dots = figure switch
                    {
                        NeckFigure n => n.Dots.Select(d => (d.String, d.Fret)),
                        TabFigure t => t.Columns,
                        _ => [],
                    };
                    Assert.All(dots, d => Assert.InRange(d.Item1, 0, context.Highest));
                }
            }
        }
    }

    private static void Playable(Song song, LessonContext context, int minNotes)
    {
        var track = Assert.Single(song.Tracks);
        Assert.Equal(context.Tuning, track.Tuning);
        Assert.True(track.Notes.Count >= minNotes);
        Assert.All(track.Notes, n =>
        {
            Assert.InRange(n.String, 0, context.Highest);
            Assert.InRange(n.Fret, 0, 15);
        });
        Assert.Equal(track.Notes.OrderBy(n => n.Time).Select(n => n.Time), track.Notes.Select(n => n.Time));
        Assert.True(song.Length > track.End, "the song runs on past its last note");
        Assert.NotEmpty(song.Beats);
    }

    [Fact]
    public void Every_text_has_english_words_and_every_placeholder_is_filled()
    {
        var english = Curriculum.English;
        foreach (var lesson in Curriculum.All)
        {
            Assert.True(english.ContainsKey(lesson.Title.Key), lesson.Title.Key);
            Assert.True(english.ContainsKey(lesson.Summary.Key), lesson.Summary.Key);
            if (!lesson.Ready) continue;
            foreach (var context in Curriculum.Contexts)
                foreach (var step in lesson.Build(context).Steps)
                    foreach (var text in new[] { step.Title, step.Body })
                    {
                        Assert.True(english.TryGetValue(text.Key, out var words), text.Key);
                        var filled = text.Fill(words);
                        Assert.DoesNotContain("{", filled);
                    }
        }
    }

    [Fact]
    public void Frets_are_found_by_pitch_class_from_a_fret_on()
    {
        var c = LessonContext.Standard;
        Assert.Equal(8, c.FretOf(0, 0, 1)); // C on the low E string
        Assert.Equal(3, c.FretOf(1, 0, 1)); // C on the A string
        Assert.Equal(12, c.FretOf(0, 4, 1)); // E above the open string
        Assert.Equal("F♯", c.NoteName(0, 2));
    }
}
