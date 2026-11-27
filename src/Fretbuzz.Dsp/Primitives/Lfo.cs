using System.Runtime.CompilerServices;

namespace Fretbuzz.Dsp.Primitives;

/// <summary>Sine LFO with a phase accumulator.</summary>
internal struct Lfo
{
    public float Phase; // 0..1

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float NextSine(float hz, float rate, float phaseOffset = 0)
    {
        var p = Phase + phaseOffset;
        Phase += hz / rate;
        if (Phase >= 1) Phase -= 1;
        return MathF.Sin(2 * MathF.PI * p);
    }
}
