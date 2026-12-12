using RiffRind.Learn.Index;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Tests.Tones;

namespace RiffRind.Learn.Tests;

/// <summary>
/// Lessons written for any instrument (<see cref="Lesson.For"/> null) build on a context that has nothing of the
/// guitar's: their words, sounds and questions use only what every <see cref="LessonContext"/> has.
/// </summary>
public sealed class AnyInstrumentTests
{
    /// <summary>An instrument of pitches only: its charts are <see cref="TonePart"/>s.</summary>
    private sealed record ToneContext() : LessonContext(Instrument.Guitar)
    {
        public override string InstrumentWord => "tone box";
        public override LessonContext Sounds => this;
        public override int Comfortable => 60;
        public override ChartBuilder Chart(double bpm, int beatsPerBar = 4, int countInBars = 1) => new ToneChartBuilder(bpm, beatsPerBar, countInBars);
        public override PartFit? Fit(PartFacts part) => null;
    }

    private sealed class ToneChartBuilder(double bpm, int beatsPerBar, int countInBars) : ChartBuilder(bpm, beatsPerBar, countInBars)
    {
        private readonly TonePart _part = new() { Name = "Tones" };
        private double _last;

        public override ChartBuilder Play(double beat, int pitch, double beats = 1)
        {
            _part.Notes.Add((Time(beat), beats * SecondsPerBeat, pitch));
            _last = Math.Max(_last, beat + beats);
            return this;
        }

        public override ChartBuilder Chord(double beat, ChordSymbol chord, double beats = 1)
        {
            foreach (var tone in chord.Quality.Tones) Play(beat, 48 + chord.Root + tone, beats);
            _part.Named.Add((Time(beat), chord.Name()));
            return this;
        }

        public override ChartBuilder Scale(int root, Scale scale) => this;
        public override ChartBuilder Backing(double beat, ChordSymbol chord, double beats, double every = 2) => this;
        public override ChartBuilder Drone(double beat, int pitchClass, double beats) => this;
        public override Part? BuildBacking() => null;

        public override Song Build(string title, string section)
        {
            var bars = (int)Math.Ceiling((_last + 0.001) / BeatsPerBar) + CountInBars + 1;
            return Song.Steady(new SongInfo { Title = title, Format = "lesson", Length = bars * BeatsPerBar * SecondsPerBeat }, _part, Bpm, BeatsPerBar, bars * BeatsPerBar);
        }
    }

    [Fact]
    public void There_is_a_lesson_for_any_instrument() => Assert.Contains(Curriculum.All, l => l.Ready && l.For is null);

    [Fact]
    public void Lessons_for_any_instrument_build_without_a_guitar()
    {
        var context = new ToneContext();
        foreach (var lesson in Curriculum.All.Where(l => l.Ready && l.For is null))
        {
            var steps = lesson.Build(context).Steps;
            Assert.NotEmpty(steps);
            foreach (var step in steps)
            {
                // No figure of a neck, no answer on a string: nothing a guitar would have to draw or hear.
                Assert.False(step is ReadStep { Figure: not null } or WatchStep or TryStep or ListenStep or ToolStep, $"{lesson.Id}: {step.GetType().Name}");
                if (step is not QuizStep quiz) continue;
                for (var seed = 0; seed < 5; seed++)
                {
                    for (var i = 0; i < quiz.Quiz.Count; i++)
                    {
                        var question = quiz.Quiz.Ask(new Random(seed), i);
                        Assert.IsType<Choose>(question.Answer);
                        Assert.Null(question.Figure);
                        var sound = Assert.IsType<TonePart>(question.Sound!.Parts[0]);
                        Assert.Equal(2, sound.Notes.Count);
                    }
                }
            }
        }
    }

    [Fact]
    public void A_guitar_lesson_is_not_built_for_another_kind_of_instrument()
    {
        var lesson = Curriculum.Find("T1.1")!;
        Assert.Equal(InstrumentKind.Guitar, lesson.For);
        Assert.True(lesson.Fits(Guitar.GuitarContext.Standard));
        // (There is one kind of instrument so far, so a lesson's kind can only be told from a context's by hand.)
        Assert.False((lesson with { For = (InstrumentKind)99 }).Fits(Guitar.GuitarContext.Standard));
        Assert.Empty((lesson with { For = (InstrumentKind)99 }).Build(Guitar.GuitarContext.Standard).Steps);
    }
}
