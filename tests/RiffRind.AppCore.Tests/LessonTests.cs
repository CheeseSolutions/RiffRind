using RiffRind.Learn;
using RiffRind.Music;

namespace RiffRind.AppCore.Tests;

public sealed class LessonTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffrind-lessons-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Lesson_progress_keeps_the_furthest_step_the_best_score_and_done()
    {
        var paths = new AppPaths(_dir);
        var store = new ProgressStore(paths);
        var now = new DateTime(2026, 11, 28, 12, 0, 0);
        store.RecordLesson("p", InstrumentKind.Guitar, "T1.1", 3, null, false, now);
        store.RecordLesson("p", InstrumentKind.Guitar, "T1.1", 1, 0.9, false, now);
        store.RecordLesson("p", InstrumentKind.Guitar, "T1.1", 2, 0.7, true, now);

        var read = new ProgressStore(paths).Lesson("p", InstrumentKind.Guitar, "T1.1");
        Assert.NotNull(read);
        Assert.Equal((3, 0.9, 0.7, true, now), (read.Step, read.Best, read.Last, read.Done, read.LastDone));
        Assert.Null(store.Lesson("p", InstrumentKind.Guitar, "T1.2"));
    }

    [Fact]
    public void Lesson_progress_from_before_the_kinds_is_the_guitars()
    {
        var paths = new AppPaths(_dir);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.ProgressFile("p"))!);
        File.WriteAllText(paths.ProgressFile("p"), """{"Parts": {}, "Lessons": {"T1.1": {"Step": 2, "Best": 0.8, "Last": 0.8, "Done": true}}}""");
        Assert.True(new ProgressStore(paths).Lesson("p", InstrumentKind.Guitar, "T1.1") is { Done: true, Step: 2 });
    }

    [Fact]
    public void A_lesson_forces_only_what_it_names()
    {
        var mine = new ViewSettings { Theory = TheoryLabels.Off, Guitar = new GuitarViewSettings { ScalePositions = false, GhostHands = false, Mode = ViewMode.Highway, FingerNumbers = false } };
        Assert.Same(mine, Lessons.Apply(mine, LessonView.None));

        var scale = Lessons.Apply(mine, new LessonView { ScalePositions = true, Tab = true });
        Assert.True(scale.Guitar.ScalePositions);
        Assert.Equal(TheoryLabels.Names, scale.Theory); // scale positions need the labels
        Assert.Equal(ViewMode.HighwayAndTab, scale.Guitar.Mode);
        Assert.False(scale.Guitar.GhostHands);

        var quiet = Lessons.Apply(new ViewSettings(), new LessonView { Theory = false, FingerNumbers = true });
        Assert.Equal(TheoryLabels.Off, quiet.Theory);
        Assert.True(quiet.Guitar.FingerNumbers);
        Assert.Equal(ViewMode.Highway, quiet.Guitar.Mode);
    }
}
