using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>Stereo chorus: a modulated delay per channel, LFOs offset by up to 180° (width).</summary>
public sealed class Chorus : Effect
{
    public static readonly EffectInfo Type = new("chorus", "Chorus", "Modulation",
    [
        new("rate", "Rate", 0.05f, 5, 0.8f, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 10, 3, "ms"),
        new("delay", "Delay", 5, 30, 12, "ms"),
        new("width", "Width", 0, 100, 100, "%"),
        new("mix", "Mix", 0, 100, 50, "%"),
    ], MakesStereo: true);
    private const int Rate = 0, Depth = 1, Delay = 2, Width = 3, Mix = 4;

    private readonly DelayLine[] _lines = new DelayLine[2];
    private Lfo _lfo;

    public Chorus() : base(Type)
    {
        var size = DelayLine.SizeFor(MaxSampleRate * 41 / 1000);
        for (var c = 0; c < 2; c++) _lines[c].Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        for (var c = 0; c < 2; c++) _lines[c].Configure((int)(SampleRate * 0.041f));
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        _lfo.Phase = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var msToSamples = SampleRate / 1000;
        for (var i = 0; i < frames; i++)
        {
            var rate = P(Rate).Next();
            var depth = P(Depth).Next() * msToSamples;
            var delay = P(Delay).Next() * msToSamples;
            var offset = P(Width).Next() * 0.005f; // 100 % → half a cycle
            var mix = P(Mix).Next() * 0.01f;
            var phase = _lfo.Phase;
            var modL = _lfo.NextSine(rate, SampleRate);
            var modR = MathF.Sin(2 * MathF.PI * (phase + offset));
            left[i] = Voice(ref _lines[0], left[i], delay + depth * 0.5f * (1 + modL), mix);
            if (stereo) right[i] = Voice(ref _lines[1], right[i], delay + depth * 0.5f * (1 + modR), mix);
        }
    }

    private static float Voice(ref DelayLine line, float x, float delay, float mix)
    {
        line.Write(x);
        return x + mix * (line.Read(delay) - x);
    }
}

/// <summary>Stereo flanger: short modulated delay with feedback (negative feedback = hollow sound).</summary>
internal sealed class Flanger : Effect
{
    public static readonly EffectInfo Type = new("flanger", "Flanger", "Modulation",
    [
        new("rate", "Rate", 0.02f, 5, 0.25f, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 100, 70, "%"),
        new("manual", "Manual", 0.1f, 8, 1, "ms", ParamCurve.Log),
        new("feedback", "Feedback", -95, 95, 50, "%"),
        new("mix", "Mix", 0, 100, 50, "%"),
    ], MakesStereo: true);
    private const int Rate = 0, Depth = 1, Manual = 2, Feedback = 3, Mix = 4;
    private const float SweepMs = 6;

    private readonly DelayLine[] _lines = new DelayLine[2];
    private readonly float[] _last = new float[2];
    private Lfo _lfo;

    public Flanger() : base(Type)
    {
        var size = DelayLine.SizeFor(MaxSampleRate * 16 / 1000);
        for (var c = 0; c < 2; c++) _lines[c].Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        for (var c = 0; c < 2; c++) _lines[c].Configure((int)(SampleRate * 0.016f));
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        Array.Clear(_last);
        _lfo.Phase = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var msToSamples = SampleRate / 1000;
        for (var i = 0; i < frames; i++)
        {
            var rate = P(Rate).Next();
            var depth = P(Depth).Next() * 0.01f * SweepMs * msToSamples;
            var manual = P(Manual).Next() * msToSamples;
            var feedback = P(Feedback).Next() * 0.01f;
            var mix = P(Mix).Next() * 0.01f;
            var phase = _lfo.Phase;
            var modL = 0.5f * (1 + _lfo.NextSine(rate, SampleRate));
            var modR = 0.5f * (1 + MathF.Sin(2 * MathF.PI * (phase + 0.25f)));
            left[i] = Voice(0, left[i], manual + depth * modL, feedback, mix);
            if (stereo) right[i] = Voice(1, right[i], manual + depth * modR, feedback, mix);
        }
    }

    private float Voice(int c, float x, float delay, float feedback, float mix)
    {
        _lines[c].Write(x + feedback * _last[c]);
        var wet = SampleMath.Flush(_lines[c].Read(delay));
        _last[c] = wet;
        return x + mix * (wet - x);
    }
}

/// <summary>Phaser: 4–12 first-order allpass stages swept together, with feedback.</summary>
internal sealed class Phaser : Effect
{
    public static readonly EffectInfo Type = new("phaser", "Phaser", "Modulation",
    [
        new("rate", "Rate", 0.02f, 8, 0.5f, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 100, 80, "%"),
        new("center", "Center", 100, 4000, 700, "Hz", ParamCurve.Log),
        new("feedback", "Feedback", -95, 95, 40, "%"),
        ParamInfo.Choice("stages", "Stages", ["4", "6", "8", "12"], 1),
        new("mix", "Mix", 0, 100, 50, "%"),
    ]);
    private const int Rate = 0, Depth = 1, Center = 2, Feedback = 3, Stages = 4, Mix = 5;
    private static readonly int[] StageCounts = [4, 6, 8, 12];

    private readonly float[] _state = new float[2 * 12];
    private readonly float[] _last = new float[2];
    private Lfo _lfo;

    public Phaser() : base(Type) { }

    public override void Reset()
    {
        Array.Clear(_state);
        Array.Clear(_last);
        _lfo.Phase = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var stages = StageCounts[D(Stages)];
        for (var i = 0; i < frames; i++)
        {
            var rate = P(Rate).Next();
            var depth = P(Depth).Next() * 0.01f;
            var center = P(Center).Next();
            var feedback = P(Feedback).Next() * 0.01f * 0.9f;
            var mix = P(Mix).Next() * 0.01f;
            // ±2 octaves around the centre at full depth.
            var hz = center * MathF.Pow(4, depth * _lfo.NextSine(rate, SampleRate));
            var g = MathF.Tan(MathF.PI * MathF.Min(hz, SampleRate * 0.45f) / SampleRate);
            var gg = g / (1 + g);
            left[i] = Voice(0, left[i], gg, stages, feedback, mix);
            if (stereo) right[i] = Voice(1, right[i], gg, stages, feedback, mix);
        }
    }

    private float Voice(int c, float x, float gg, int stages, float feedback, float mix)
    {
        var v = x + feedback * _last[c];
        var s = c * 12;
        for (var k = 0; k < stages; k++)
        {
            // TPT one-pole: low = s + g/(1+g)·(in − s); allpass = 2·low − in.
            ref var z = ref _state[s + k];
            var low = z + gg * (v - z);
            z = SampleMath.Flush(2 * low - z);
            v = 2 * low - v;
        }
        _last[c] = v;
        return x + mix * (v - x);
    }
}
