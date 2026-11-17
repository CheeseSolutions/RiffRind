using System.Runtime.CompilerServices;

namespace Fretbuzz.Dsp;

public static class SampleMath
{
    /// <summary>Flushes values that would become denormal in recursive state (no FTZ control in .NET).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Flush(float x) => MathF.Abs(x) < 1e-20f ? 0f : x;

    /// <summary>Smooth saturator, tanh-like, exact limits ±1 (rational approximation).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SoftClip(float x)
    {
        if (x > 3) return 1;
        if (x < -3) return -1;
        var x2 = x * x;
        return x * (27 + x2) / (27 + 9 * x2);
    }

    /// <summary>A level in dB as a linear gain; −90 dB and below is silence.</summary>
    public static float DbToGain(float db) => db <= -90f ? 0f : MathF.Pow(10f, db / 20f);
}
