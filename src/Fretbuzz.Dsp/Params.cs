namespace Fretbuzz.Dsp;

public enum ParamCurve
{
    /// <summary>Continuous, linear slider.</summary>
    Linear,
    /// <summary>Continuous, logarithmic slider (frequencies, times). Min must be > 0.</summary>
    Log,
    /// <summary>Discrete: an index into <see cref="ParamInfo.Choices"/>.</summary>
    Choice,
    /// <summary>Discrete: 0 or 1.</summary>
    Toggle,
}

/// <summary>A parameter's description. Values are in display units (dB, Hz, ms, %).</summary>
public sealed record ParamInfo(string Id, string Name, float Min, float Max, float Default, string Unit = "",
    ParamCurve Curve = ParamCurve.Linear, string[]? Choices = null, float SmoothingMs = 20)
{
    public bool IsDiscrete => Curve is ParamCurve.Choice or ParamCurve.Toggle;

    public float Clamp(float value)
    {
        if (float.IsNaN(value)) return Default;
        value = Math.Clamp(value, Min, Max);
        return IsDiscrete ? MathF.Round(value) : value;
    }

    public static ParamInfo Choice(string id, string name, string[] choices, int defaultIndex = 0) =>
        new(id, name, 0, choices.Length - 1, defaultIndex, "", ParamCurve.Choice, choices, 0);

    public static ParamInfo Toggle(string id, string name, bool on = false) => new(id, name, 0, 1, on ? 1 : 0, "", ParamCurve.Toggle, null, 0);
}

/// <summary>The file a block needs, if any.</summary>
public enum ResourceKind { None, NamModel, ImpulseResponse }

/// <summary>An effect type: its id in presets, display name, category and parameters.</summary>
public sealed record EffectInfo(string Type, string Name, string Category, ParamInfo[] Params, bool MakesStereo = false,
    ResourceKind Resource = ResourceKind.None)
{
    public int IndexOf(string paramId) => Array.FindIndex(Params, p => p.Id == paramId);
}

/// <summary>Linear ramp towards a target, per sample. Audio thread.</summary>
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
        if (samples >= _remaining) Snap(Target);
        else
        {
            _remaining -= samples;
            Value += _step * samples;
        }
        return Value;
    }
}
