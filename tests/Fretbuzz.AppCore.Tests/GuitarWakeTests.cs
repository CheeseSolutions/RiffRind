namespace Fretbuzz.AppCore.Tests;

public sealed class GuitarWakeTests
{
    [Fact]
    public void Falls_asleep_without_presses_and_wakes_from_low_high_low()
    {
        var wake = new GuitarWake();
        Assert.True(wake.Pluck(0, 2, 6, 1));
        wake.Update(1 + GuitarWake.SleepAfterSeconds - 1);
        Assert.True(wake.Awake);
        wake.Update(1 + GuitarWake.SleepAfterSeconds + 1);
        Assert.False(wake.Awake);

        Assert.False(wake.Pluck(0, 0, 6, 30));
        Assert.False(wake.Pluck(0, 5, 6, 30.5));
        Assert.False(wake.Pluck(0, 0, 6, 31)); // the pluck that wakes presses nothing
        Assert.True(wake.Awake);
        Assert.True(wake.Pluck(0, 0, 6, 31.5));
    }

    [Fact]
    public void Noodling_and_slow_or_mixed_up_plucks_do_not_wake()
    {
        var wake = new GuitarWake();
        wake.Toggle(0);
        Assert.False(wake.Awake);
        wake.Update(1000); // asleep by hand stays asleep
        foreach (var s in new[] { 0, 1, 5, 0, 5, 5, 0, 3, 0, 2, 5, 0 }) Assert.False(wake.Pluck(0, s, 6, 1000));
        // In time for each seat by itself only: two seats don't add up, and too slow doesn't count.
        wake.Pluck(0, 0, 6, 2000);
        wake.Pluck(1, 5, 6, 2000.2);
        wake.Pluck(0, 0, 6, 2000.4);
        Assert.False(wake.Awake);
        wake.Pluck(0, 0, 6, 3000);
        wake.Pluck(0, 5, 6, 3001);
        wake.Pluck(0, 0, 6, 3000 + GuitarWake.GestureSeconds + 0.5);
        Assert.False(wake.Awake);
        // A false start, then the real thing.
        wake.Pluck(0, 0, 4, 4000);
        wake.Pluck(0, 0, 4, 4000.3);
        wake.Pluck(0, 3, 4, 4000.6);
        wake.Pluck(0, 0, 4, 4000.9);
        Assert.True(wake.Awake);
    }
}
