using RiffRind.Play.Playback;

namespace RiffRind.Play.Tests;

public class SilentClockTests
{
    [Fact]
    public void Silent_clock_plays_pauses_seeks_and_stops_at_the_end()
    {
        var clock = new SilentClock(10);
        Assert.Equal(0, clock.Position(RiffRind.Audio.Engine.Monotonic.NowNs(), 0));
        clock.Seek(9.95);
        clock.Play();
        Thread.Sleep(120);
        Assert.Equal(10, clock.Position(RiffRind.Audio.Engine.Monotonic.NowNs(), 0));
        Assert.False(clock.IsPlaying);
        clock.Play(); // from the top again
        Assert.InRange(clock.Position(RiffRind.Audio.Engine.Monotonic.NowNs(), 0), 0, 0.05);
        clock.Pause();
        var at = clock.Position(RiffRind.Audio.Engine.Monotonic.NowNs(), 0);
        Thread.Sleep(30);
        Assert.Equal(at, clock.Position(RiffRind.Audio.Engine.Monotonic.NowNs(), 0));
    }
}
