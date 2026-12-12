using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>
/// A first-order allpass (TPT one-pole: low = s + G·(in − s), allpass = 2·low − in), the stage of phasers and the
/// vibe: flat in level, a quarter turn of phase at its frequency.
/// </summary>
internal static class Allpass
{
    /// <summary>The stage's G = g/(1+g) for <paramref name="hz"/> (kept below 0.45 of the rate).</summary>
    public static float Gain(float hz, float rate)
    {
        var g = MathF.Tan(MathF.PI * MathF.Min(hz, rate * 0.45f) / rate);
        return g / (1 + g);
    }

    /// <summary>One stage on <paramref name="x"/>, its state in <paramref name="z"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Process(ref float z, float gain, float x)
    {
        var low = z + gain * (x - z);
        z = SampleMath.Flush(2 * low - z);
        return 2 * low - x;
    }
}
