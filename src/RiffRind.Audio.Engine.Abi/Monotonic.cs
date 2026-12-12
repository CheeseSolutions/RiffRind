using System.Diagnostics;

namespace RiffRind.Audio.Engine;

/// <summary>CLOCK_MONOTONIC in nanoseconds (the clock PipeWire and JACK use for cycle times on Linux).</summary>
public static class Monotonic
{
    private static readonly double NsPerTick = 1e9 / Stopwatch.Frequency;

    public static long NowNs() => Stopwatch.Frequency == 1_000_000_000
        ? Stopwatch.GetTimestamp()
        : (long)(Stopwatch.GetTimestamp() * NsPerTick);
}
