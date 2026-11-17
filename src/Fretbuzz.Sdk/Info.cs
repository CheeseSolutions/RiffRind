
namespace Fretbuzz.Sdk;

/// <summary>How a parameter's knob behaves.</summary>
public enum ParamCurve
{
    /// <summary>Continuous, linear.</summary>
    Linear,
    /// <summary>Continuous, logarithmic (frequencies, times). <see cref="ParamInfo.Min"/> must be &gt; 0.</summary>
    Log,
    /// <summary>An index into <see cref="ParamInfo.Choices"/>.</summary>
    Choice,
    /// <summary>0 or 1.</summary>
    Toggle,
}

/// <summary>A parameter: id (stable: presets store values by it), display name, range, default and unit.</summary>
public sealed record ParamInfo(string Id, string Name, float Min, float Max, float Default, string Unit = "",
    ParamCurve Curve = ParamCurve.Linear, string[]? Choices = null)
{
    /// <summary>A choice or toggle (whole numbers).</summary>
    public bool IsDiscrete => Curve is ParamCurve.Choice or ParamCurve.Toggle;

    /// <summary>The value within range (rounded for discrete parameters; NaN gives the default).</summary>
    public float Clamp(float value)
    {
        if (float.IsNaN(value)) return Default;
        value = Math.Clamp(value, Min, Max);
        return IsDiscrete ? MathF.Round(value) : value;
    }

    /// <summary>A parameter that picks one of <paramref name="choices"/>.</summary>
    public static ParamInfo Choice(string id, string name, string[] choices, int defaultIndex = 0) =>
        new(id, name, 0, choices.Length - 1, defaultIndex, "", ParamCurve.Choice, choices);

    /// <summary>An on/off parameter.</summary>
    public static ParamInfo Toggle(string id, string name, bool on = false) => new(id, name, 0, 1, on ? 1 : 0, "", ParamCurve.Toggle);
}

/// <summary>
/// An effect's description. <see cref="Id"/> is stable and unique within its assembly (presets store
/// "assembly/id"). <see cref="MakesStereo"/>: the effect outputs a stereo signal.
/// </summary>
public sealed record EffectInfo(string Id, string Name, string Category, IReadOnlyList<ParamInfo> Params,
    bool MakesStereo = false, string? Description = null);

/// <summary>
/// Marks a method that runs on the processing thread, so the analyzer checks it for allocations too (overrides of
/// <see cref="Effect.Process"/>, <see cref="Effect.Reset"/> and <see cref="Effect.OnParamChanged"/> are checked anyway).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property, Inherited = false)]
public sealed class AudioThreadAttribute : Attribute;
