using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>Peak envelope follower with separate attack and release.</summary>
internal struct Envelope
{
    public float Value;
    private float _attack, _release;

    public void Configure(float attackMs, float releaseMs, float rate)
    {
        _attack = Coefficient(attackMs, rate);
        _release = Coefficient(releaseMs, rate);
    }

    public static float Coefficient(float ms, float rate) => ms <= 0 ? 1 : 1 - MathF.Exp(-1000f / (ms * rate));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float level)
    {
        Value += (level > Value ? _attack : _release) * (level - Value);
        return Value;
    }
}
