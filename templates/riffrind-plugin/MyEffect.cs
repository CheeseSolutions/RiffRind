using RiffRind.Sdk;

namespace MyPlugin;

/// <summary>
/// A starting point: a gain. Rename it, change the id, and write your sound in Process. Everything in Process,
/// Reset and OnParamChanged runs on the audio thread: no allocations, no locks, no I/O (RR0001 checks).
/// </summary>
public sealed class MyEffect : Effect
{
    // The id must stay the same once presets use it: they store "MyPlugin/my-effect".
    public override EffectInfo Info { get; } = new("my-effect", "My effect", "Custom",
    [
        new ParamInfo("gain", "Gain", -24, 24, 0, "dB"),
    ]);

    private Smoothed _gain; // smoothed so knob turns don't click

    // Control thread: allocate buffers and compute rate-dependent values here.
    protected override void OnPrepare() => _gain.Configure(SampleRate, 20, Db.ToGain(Param(0)));

    protected override void OnParamChanged(int index, float value)
    {
        if (index == 0) _gain.SetTarget(Db.ToGain(value));
    }

    // In place. right is empty while the signal is mono (set MakesStereo in Info to always get both channels).
    public override void Process(Span<float> left, Span<float> right)
    {
        for (var i = 0; i < left.Length; i++)
        {
            var g = _gain.Next();
            left[i] *= g;
            if (!right.IsEmpty) right[i] *= g;
        }
    }
}
