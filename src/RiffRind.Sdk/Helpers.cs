
namespace RiffRind.Sdk;

/// <summary>A linear ramp towards a target, per sample: use it for parameters that would click when they jump.</summary>
public struct Smoothed
{
    private float _step;
    private int _remaining, _ramp;

    /// <summary>The current value.</summary>
    public float Value { get; private set; }
    /// <summary>Where the ramp is heading.</summary>
    public float Target { get; private set; }

    /// <summary>Sets the ramp length (call from <see cref="Effect"/>'s OnPrepare) and jumps to <paramref name="value"/>.</summary>
    public void Configure(float sampleRate, float milliseconds, float value)
    {
        _ramp = Math.Max(1, (int)(sampleRate * milliseconds / 1000));
        Value = Target = value;
        _remaining = 0;
    }

    /// <summary>Starts a ramp from the current value to <paramref name="target"/>.</summary>
    [AudioThread]
    public void SetTarget(float target)
    {
        if (target == Target) return;
        Target = target;
        _remaining = Math.Max(1, _ramp);
        _step = (target - Value) / _remaining;
    }

    /// <summary>Advances one sample and returns the value.</summary>
    [AudioThread]
    public float Next()
    {
        if (_remaining == 0) return Value;
        Value = --_remaining == 0 ? Target : Value + _step;
        return Value;
    }
}

/// <summary>Decibel conversions.</summary>
public static class Db
{
    /// <summary>dB → linear gain.</summary>
    public static float ToGain(float db) => MathF.Pow(10f, db / 20f);
    /// <summary>Linear gain → dB (−240 dB for silence).</summary>
    public static float FromGain(float gain) => 20f * MathF.Log10(MathF.Max(gain, 1e-12f));
}
