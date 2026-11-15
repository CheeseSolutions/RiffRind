using System.Runtime.InteropServices;

namespace S1.Engine;

/// <summary>Percentiles of one timing histogram, in µs.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Dist
{
    public long P50, P99, P999, P9999, Max;
}

/// <summary>Blittable snapshot of the engine's statistics, so it can cross the NativeAOT boundary.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct EngineStats
{
    public long Cycles, Xruns, Late, Late50, Lost, BytesAllocatedInCallback;
    public Dist EntryDelay, Duration, EndOffset, Interval;
    public float PeriodUsecs;
    public uint Frames;
    public uint SampleRate;
    public long ClockSkewUsecs;
    /// <summary>Gen0 collections of the runtime the engine lives in (for option B: the isolated runtime).</summary>
    public int EngineRuntimeGcCount;
}
