using RiffRind.Sdk;

namespace RiffRind.SamplePlugins;

/// <summary>Moves the sound between left and right. Makes the signal stereo.</summary>
public sealed class AutoPan : Effect
{
    public override EffectInfo Info { get; } = new("autopan", "Auto-pan (sample)", "Modulation",
    [
        new ParamInfo("rate", "Rate", 0.05f, 10, 0.5f, "Hz", ParamCurve.Log),
        new ParamInfo("width", "Width", 0, 100, 80, "%"),
    ], MakesStereo: true);

    private double _phase;
    private Smoothed _width;

    protected override void OnPrepare() => _width.Configure(SampleRate, 20, Param(1) / 100);

    protected override void OnParamChanged(int index, float value)
    {
        if (index == 1) _width.SetTarget(value / 100);
    }

    public override void Reset() => _phase = 0;

    public override void Process(Span<float> left, Span<float> right)
    {
        var step = Param(0) / SampleRate;
        for (var i = 0; i < left.Length; i++)
        {
            // Equal-power pan: position -1 (left) .. 1 (right).
            var position = _width.Next() * MathF.Sin(2 * MathF.PI * (float)_phase);
            var angle = (position + 1) * MathF.PI / 4;
            var mono = 0.5f * (left[i] + right[i]); // right starts as a copy of left (or a stereo input)
            left[i] = mono * MathF.Cos(angle) * MathF.Sqrt(2);
            right[i] = mono * MathF.Sin(angle) * MathF.Sqrt(2);
            _phase += step;
            if (_phase >= 1) _phase -= 1;
        }
    }
}
