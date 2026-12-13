using System.Diagnostics.CodeAnalysis;

namespace RiffRind.Dsp.Primitives;

/// <summary>Linear ramp towards a target, per sample. Audio thread.</summary>
[SuppressMessage("Design", "CA1051", Justification = "Plain data stepped in place on the audio thread.")]
public struct Smoother
{
    public float Value, Target;
    private float _step;
    private int _remaining, _rampSamples;

    public void Configure(float sampleRate, float milliseconds) => _rampSamples = Math.Max(1, (int)(sampleRate * milliseconds / 1000));

    public void Snap(float value)
    {
        Value = Target = value;
        _remaining = 0;
    }

    public void SetTarget(float target)
    {
        if (target == Target) return;
        Target = target;
        _remaining = _rampSamples;
        _step = (target - Value) / _remaining;
    }

    public readonly bool IsRamping => _remaining > 0;

    public float Next()
    {
        if (_remaining == 0) return Value;
        Value = --_remaining == 0 ? Target : Value + _step;
        return Value;
    }

    /// <summary>Advances <paramref name="samples"/> at once and returns the value at the end (for per-block coefficients).</summary>
    public float Advance(int samples)
    {
        if (_remaining == 0) return Value;
        if (samples >= _remaining)
        {
            Snap(Target);
        }
        else
        {
            _remaining -= samples;
            Value += _step * samples;
        }
        return Value;
    }
}
