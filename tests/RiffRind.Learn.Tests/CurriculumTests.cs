using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Learn.Tests;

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
                    var bar = 60 / exercise.Song.Tempos[0].Bpm * exercise.Song.TimeSignatures[0].Numerator;
                    Assert.True(exercise.FirstNote >= bar - 1e-9, "a bar of count-in comes first");
                }
                if (step is ReadStep { Figure: { } figure })
                {
                    if (figure.Sound is { } sound) Playable(sound, context, minNotes: 1, sound: true);
                    var dots = figure switch
                    {
                        NeckFigure n => n.Dots.Select(d => (d.String, d.Fret)),
                        TabFigure t => t.Columns,
                        _ => [],
                    };
                    foreach (var d in dots)
                        Assert.True(d.Item1 >= 0 && d.Item1 <= context.Highest && d.Item2 >= 0, $"{id} {step.Title.Key} on {string.Join(',', context.Tuning)}: dot {d}");
                    if (figure is ChordFigure chords)
                        Assert.All(chords.Chords, x => Assert.Equal(context.IsBass ? 6 : context.Strings, x.Shape.Frets.Length));
                }
            }
        }
    }

    /// <param name="sound">A figure's or question's sound: on a bass, chords sound on a standard guitar.</param>
    private static void Playable(Song song, GuitarContext context, int minNotes, bool sound = false)
    {
        var track = Assert.Single(song.GuitarParts());
        if (sound && context.IsBass && track.Tuning.SequenceEqual(GuitarContext.Standard.Tuning)) context = GuitarContext.Standard;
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
            {
                foreach (var step in lesson.Build(context).Steps)
                {
                    foreach (var text in new[] { step.Title, step.Body })
                    {
                        Assert.True(english.TryGetValue(text.Key, out var words), text.Key);
                        var filled = text.Fill(words);
                        Assert.DoesNotContain("{", filled);
                    }
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(ReadyLessons))]
    public void Quiz_answers_agree_with_the_theory_code(string id)
    {
        var english = Curriculum.English;
        foreach (var context in Curriculum.Contexts)
        {
            foreach (var quiz in Curriculum.Find(id)!.Build(context).Steps.OfType<QuizStep>())
            {
                for (var seed = 0; seed < 20; seed++)
                {
                    var random = new Random(seed);
                    for (var i = 0; i < quiz.Quiz.Count; i++)
                    {
                        var q = quiz.Quiz.Ask(random, i);
                        var where = $"{id} {quiz.Title.Key} #{i} on {string.Join(',', context.Tuning)}";
                        Assert.True(english.TryGetValue(q.Prompt.Key, out var words), where + ": " + q.Prompt.Key);
                        Assert.DoesNotContain("{", q.Prompt.Fill(words!));
                        if (q.Sound is { } sound) Playable(sound, context, minNotes: 1, sound: true);
                        if (q.Ear) Assert.NotNull(q.Sound);
                        switch (q.Answer)
                        {
                            case Choose choose:
                                Assert.InRange(choose.Correct, 0, choose.Options.Count - 1);
                                Assert.True(choose.Options.Count >= 2, where);
                                var shown = choose.Options.Select(o => o.Literal ?? o.Key).ToArray();
                                Assert.True(shown.Distinct().Count() == shown.Length, where + ": options repeat");
                                Assert.All(choose.Options, o => Assert.True(o.Literal is not null || english.ContainsKey(o.Key), where + ": " + o.Key));
                                break;
                            case PlayNote note:
                                if (note.Where is { } at)
                                {
                                    Assert.InRange(at.String, 0, context.Highest);
                                    Assert.InRange(at.Fret, 0, 24);
                                    var pitch = context.Pitch(at.String, at.Fret);
                                    Assert.True(note.AnyOctave ? (pitch - note.Pitch) % 12 == 0 : pitch == note.Pitch, where + ": the place shown plays another note");
                                }
                                break;
                            case PlayChord chord:
                                if (context.IsBass) break;
                                var shape = Assert.IsType<Music.Guitar.ChordFingering>(chord.Shape);
                                for (var s = 0; s < shape.Frets.Length; s++)
                                {
                                    if (shape.Frets[s] >= 0)
                                        Assert.True(chord.Chord.Has(context.Pitch(s, shape.Frets[s])), where + $": {shape} isn't {chord.Chord.Name()}");
                                }

                                break;
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void A_text_key_has_the_same_words_on_every_instrument()
    {
        // Lessons that word a step differently on a bass must use another key for it (the table keeps one wording per key).
        var seen = new Dictionary<string, string>();
        foreach (var context in Curriculum.Contexts)
        {
            var english = new Dictionary<string, string>();
            foreach (var lesson in Curriculum.All.Where(l => l.Ready))
            {
                foreach (var step in lesson.Content!(new LessonBuilder(lesson.Id, context, english)))
                {
                    if (step is QuizStep quiz)
                        for (var i = 0; i < quiz.Quiz.Count; i++) quiz.Quiz.Ask(new Random(i), i);
                }
            }

            foreach (var (key, words) in english)
            {
                if (seen.TryGetValue(key, out var before)) Assert.True(before == words, $"{key} is worded differently on {string.Join(',', context.Tuning)}");
                else seen[key] = words;
            }
        }
    }

    [Fact]
    public void Frets_are_found_by_pitch_class_from_a_fret_on()
    {
        var c = GuitarContext.Standard;
        Assert.Equal(8, c.FretOf(0, 0, 1)); // C on the low E string
        Assert.Equal(3, c.FretOf(1, 0, 1)); // C on the A string
        Assert.Equal(12, c.FretOf(0, 4, 1)); // E above the open string
        Assert.Equal("F♯", c.NoteName(0, 2));
    }
}
