using Xunit;

namespace Fretbuzz.Tests;

/// <summary>Checks the rule that code on the audio thread, or drawing a frame, allocates nothing.</summary>
public static class Allocations
{
    /// <summary>
    /// Runs <paramref name="body"/> (already warmed up by the caller, if it needs it) and fails with the number of
    /// bytes it allocated on this thread. Code that allocates as it runs does so every time, so the body gets up to
    /// three goes: what the runtime allocates once behind its back (a first call's set-up, a method recompiled
    /// while the machine is busy with the other tests) doesn't count.
    /// </summary>
    public static void AssertNone(Action body)
    {
        long bytes = 0;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            body();
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (bytes == 0) return;
        }
        Assert.Fail($"allocated {bytes} bytes in its third round");
    }
}
