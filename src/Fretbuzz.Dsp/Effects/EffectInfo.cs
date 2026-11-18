
namespace Fretbuzz.Dsp.Effects;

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
