using RiffRind.Dsp.Primitives;

namespace RiffRind.Dsp.Effects;

/// <summary>Noise gate with hysteresis and hold; stereo-linked.</summary>
internal sealed class Gate : Effect
{
    public static readonly EffectInfo Type = new("gate", "Noise gate", "Dynamics",
    [
        new("threshold", "Threshold", -90, 0, -50, "dB"), // the Rocksmith cable's noise peaks around −50 dBFS
        new("hold", "Hold", 0, 500, 50, "ms"),
        new("release", "Release", 5, 1000, 100, "ms", ParamCurve.Log),
        new("range", "Range", -90, 0, -90, "dB"),
    ]);
    private const int Threshold = 0, Hold = 1, Release = 2, Range = 3;
    private const float HysteresisDb = 6;

    public Gate() : base(Type) { }

    private Envelope _detector;
    private float _gain, _attack, _holdLeft;
    private bool _open;


    protected override void OnSampleRate()
    {
        _detector.Configure(0.1f, 20, SampleRate);
        _attack = Envelope.Coefficient(0.5f, SampleRate);
    }

    public override void Reset()
    {
        _detector.Value = 0;
        _gain = 0;
        _open = false;
        _holdLeft = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var openAt = DbToGain(P(Threshold).Advance(frames));
        var closeAt = openAt * DbToGain(-HysteresisDb);
        var holdSamples = P(Hold).Advance(frames) * SampleRate / 1000;
        var release = Envelope.Coefficient(P(Release).Advance(frames), SampleRate);
        var floor = DbToGain(P(Range).Advance(frames));
        if (floor < 0.0001f) floor = 0;
        for (var i = 0; i < frames; i++)
        {
            var level = MathF.Abs(left[i]);
            if (stereo) level = MathF.Max(level, MathF.Abs(right[i]));
            var env = _detector.Next(level);
            if (env >= openAt) { _open = true; _holdLeft = holdSamples; }
            else if (env < closeAt && _open && --_holdLeft <= 0)
            {
                _open = false;
            }

            var target = _open ? 1f : floor;
            _gain += (target > _gain ? _attack : release) * (target - _gain);
            left[i] *= _gain;
            if (stereo) right[i] *= _gain;
        }
    }
}

/// <summary>Feed-forward compressor with soft knee, makeup gain and parallel mix; stereo-linked.</summary>
internal sealed class Compressor : Effect
{
    public static readonly EffectInfo Type = new("compressor", "Compressor", "Dynamics",
    [
        new("threshold", "Threshold", -60, 0, -20, "dB"),
        new("ratio", "Ratio", 1, 20, 4, ":1", ParamCurve.Log),
        new("attack", "Attack", 0.1f, 100, 5, "ms", ParamCurve.Log),
        new("release", "Release", 10, 1000, 100, "ms", ParamCurve.Log),
        new("knee", "Knee", 0, 12, 6, "dB"),
        new("makeup", "Makeup", 0, 30, 0, "dB"),
        new("mix", "Mix", 0, 100, 100, "%"),
    ]);
    private const int Threshold = 0, Ratio = 1, Attack = 2, Release = 3, Knee = 4, Makeup = 5, Mix = 6;

    public Compressor() : base(Type) { }

    private float _reductionDb; // ≥ 0


    /// <summary>Current gain reduction in dB (for a meter).</summary>
    public float GainReductionDb => Volatile.Read(ref _reductionDb);

    public override void Reset() => _reductionDb = 0;

    /// <summary>Static curve: gain reduction (dB, ≥ 0) for an input level.</summary>
    internal static float Reduction(float levelDb, float threshold, float ratio, float knee)
    {
        var over = levelDb - threshold;
        var slope = 1 - 1 / ratio;
        if (knee > 0 && over > -knee / 2 && over < knee / 2)
        {
            var x = over + knee / 2;
            return slope * x * x / (2 * knee);
        }
        return over <= 0 ? 0 : slope * over;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var threshold = P(Threshold).Advance(frames);
        var ratio = P(Ratio).Advance(frames);
        var knee = P(Knee).Advance(frames);
        var attack = Envelope.Coefficient(P(Attack).Advance(frames), SampleRate);
        var release = Envelope.Coefficient(P(Release).Advance(frames), SampleRate);
        var reduction = _reductionDb;
        for (var i = 0; i < frames; i++)
        {
            var level = MathF.Abs(left[i]);
            if (stereo) level = MathF.Max(level, MathF.Abs(right[i]));
            var target = Reduction(20 * MathF.Log10(level + 1e-9f), threshold, ratio, knee);
            reduction += (target > reduction ? attack : release) * (target - reduction);
            var makeup = P(Makeup).Next();
            var mix = P(Mix).Next() * 0.01f;
            var g = DbToGain(makeup - reduction);
            var wet = 1 - mix + mix * g;
            left[i] *= wet;
            if (stereo) right[i] *= wet;
        }
        _reductionDb = SampleMath.Flush(reduction);
    }
}

/// <summary>Volume / expression pedal.</summary>
public sealed class Volume : Effect
{
    public static readonly EffectInfo Type = new("volume", "Volume", "Utility",
    [
        new("volume", "Volume", -60, 12, 0, "dB"),
        new("expression", "Expression", 0, 100, 100, "%"),
        ParamInfo.Choice("taper", "Taper", ["Audio", "Linear"]),
    ]);
    private const int VolumeDb = 0, Expression = 1, Taper = 2;

    public Volume() : base(Type) { }

    public override void Reset() { }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var audio = D(Taper) == 0;
        for (var i = 0; i < frames; i++)
        {
            var e = P(Expression).Next() * 0.01f;
            var g = DbToGain(P(VolumeDb).Next()) * (audio ? e * e * e : e); // cubic ≈ a log pot over 40 dB
            left[i] *= g;
            if (stereo) right[i] *= g;
        }
    }
}
