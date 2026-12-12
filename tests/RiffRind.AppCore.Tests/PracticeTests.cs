using RiffRind.Songs;

namespace RiffRind.AppCore.Tests;

public sealed class PracticeTests
{
    private static Song Song() => new()
    {
        Info = new SongInfo { Title = "Test", Length = 60 },
        Sections = [new Section("Intro", 2, 10), new Section("Verse", 10, 30), new Section("Chorus", 30, 60)],
    };

    [Fact]
    public void The_stretch_runs_either_way_and_the_first_section_reaches_the_top()
    {
        var practice = new Practice(Song(), null);
        Assert.True(practice.Whole);
        Assert.Equal((0, 60), (practice.Start, practice.End));
        (practice.From, practice.To) = (2, 1);
        Assert.Equal((1, 2, 10.0, 60.0), (practice.First, practice.Last, practice.Start, practice.End));
        practice.All();
        Assert.True(practice.Whole);
        Assert.Equal([-1.0, -1, -1], practice.Best);
    }
}
