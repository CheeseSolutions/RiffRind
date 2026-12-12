using RiffRind.Sdk;

namespace RiffRind.SamplePlugins;

/// <summary>Volume modulated by a low-frequency oscillator. Mono in, mono out.</summary>
public sealed class Tremolo : Effect
{
    private static readonly string[] Shapes = ["Sine", "Triangle", "Square"];

    public override EffectInfo Info { get; } = new("tremolo", "Tremolo (sample)", "Modulation",
    [
        new ParamInfo("rate", "Rate", 0.5f, 15, 5, "Hz", ParamCurve.Log),
        new ParamInfo("depth", "Depth", 0, 100, 60, "%"),
        ParamInfo.Choice("shape", "Shape", Shapes),
    ], Description: "A sample plugin: edit it, run install-plugin.sh, and hear the change without restarting.");

    private double _phase;      // 0..1
    private Smoothed _depth;    // 0..1, smoothed so turning the knob doesn't click

    protected override void OnPrepare() => _depth.Configure(SampleRate, 20, Param(1) / 100);

    protected override void OnParamChanged(int index, float value)
    {
        if (index == 1) _depth.SetTarget(value / 100);
    }

    public override void Reset() => _phase = 0;

    public override void Process(Span<float> left, Span<float> right)
    {
        var step = Param(0) / SampleRate;
        var shape = (int)Param(2);
        for (var i = 0; i < left.Length; i++)
        {
            var lfo = shape switch // 0..1
            {
                0 => 0.5f + 0.5f * MathF.Sin(2 * MathF.PI * (float)_phase),
                1 => 1 - 2 * MathF.Abs((float)_phase - 0.5f),
                _ => SoftSquare((float)_phase),
            };
            var gain = 1 - _depth.Next() * (1 - lfo);
            left[i] *= gain;
            if (!right.IsEmpty) right[i] *= gain;
            _phase += step;
            if (_phase >= 1) _phase -= 1;
        }
    }

    /// <summary>A square with short ramps (a hard edge clicks).</summary>
    private static float SoftSquare(float phase) => Math.Clamp(0.5f + 20 * MathF.Sin(2 * MathF.PI * phase), 0, 1);
}
