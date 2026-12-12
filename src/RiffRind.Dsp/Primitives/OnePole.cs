using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>Coefficients of one-pole smoothing (y += c·(x − y)).</summary>
internal static class OnePole
{
    /// <summary>A one-pole lowpass at <paramref name="hz"/>.</summary>
    public static float Lowpass(float hz, float rate) => 1 - MathF.Exp(-2 * MathF.PI * hz / rate);

    /// <summary>Following with a time constant of <paramref name="seconds"/>.</summary>
    public static float Follow(float seconds, float rate) => 1 - MathF.Exp(-1 / (seconds * rate));
}

/// <summary>Reverb decay.</summary>
internal static class Rt60
{
    /// <summary>The gain of a loop <paramref name="loopMs"/> long so that it falls by 60 dB in <paramref name="seconds"/> (RT60).</summary>
    public static float LoopGain(float loopMs, float seconds) => LoopGain(loopMs, 1, seconds);

    /// <summary>The same for a loop of <paramref name="loopMs"/> × <paramref name="scale"/> (a room's size).</summary>
    public static float LoopGain(float loopMs, float scale, float seconds) => MathF.Pow(10, -3 * loopMs * scale / 1000 / seconds);
}

/// <summary>Takes DC off a signal (asymmetric curves make some): a first-order highpass at a few hertz.</summary>
internal struct DcBlocker
{
    private float _coefficient, _x, _y;

    public void Configure(float hz, float rate) => _coefficient = 1 - 2 * MathF.PI * hz / rate;

    public void Reset() => _x = _y = 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Process(float x)
    {
        _y = x - _x + _coefficient * _y;
        _x = x;
        return _y;
    }

    /// <summary>After a block: no denormals left in the state.</summary>
    public void Flush() => _y = SampleMath.Flush(_y);
}
