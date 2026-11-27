using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>Guitar EQ: low cut, low shelf, parametric mid, high shelf, high cut.</summary>
internal sealed class Equalizer : Effect
{
    public static readonly EffectInfo Type = new("eq", "Equalizer", "Filter",
    [
        new("lowcut", "Low cut", 20, 500, 20, "Hz", ParamCurve.Log),
        new("lowfreq", "Low freq", 50, 500, 120, "Hz", ParamCurve.Log),
        new("lowgain", "Low", -15, 15, 0, "dB"),
        new("midfreq", "Mid freq", 200, 5000, 800, "Hz", ParamCurve.Log),
        new("midgain", "Mid", -15, 15, 0, "dB"),
        new("midq", "Mid Q", 0.3f, 5, 1, "", ParamCurve.Log),
        new("highfreq", "High freq", 1000, 10000, 4000, "Hz", ParamCurve.Log),
        new("highgain", "High", -15, 15, 0, "dB"),
        new("highcut", "High cut", 2000, 20000, 20000, "Hz", ParamCurve.Log),
    ]);
    private const int LowCut = 0, LowFreq = 1, LowGain = 2, MidFreq = 3, MidGain = 4, MidQ = 5, HighFreq = 6, HighGain = 7, HighCut = 8;

    public Equalizer() : base(Type) { }

    private Svf _lowCut, _low, _mid, _high, _highCut;
    private readonly Svf.State[] _state = new Svf.State[10]; // 5 filters × 2 channels
    private bool _lowCutOn, _highCutOn;
    private bool _dirty = true;


    protected override void OnSampleRate() => _dirty = true;
    public override void Reset() => Array.Clear(_state);

    private void Update(int frames)
    {
        var ramping = false;
        for (var i = 0; i < Type.Params.Length; i++) ramping |= P(i).IsRamping;
        if (!ramping && !_dirty) return;
        _dirty = false;
        var rate = SampleRate;
        var lowCut = P(LowCut).Advance(frames);
        var highCut = P(HighCut).Advance(frames);
        _lowCutOn = lowCut > 20.5f;
        _highCutOn = highCut < 19900f;
        _lowCut.Highpass(lowCut, 0.7071f, rate);
        _highCut.Lowpass(highCut, 0.7071f, rate);
        _low.LowShelf(P(LowFreq).Advance(frames), 0.7071f, P(LowGain).Advance(frames), rate);
        _mid.Bell(P(MidFreq).Advance(frames), P(MidQ).Advance(frames), P(MidGain).Advance(frames), rate);
        _high.HighShelf(P(HighFreq).Advance(frames), 0.7071f, P(HighGain).Advance(frames), rate);
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        // While a parameter ramps, update the coefficients every 8 samples (finer steps, no zipper noise).
        const int step = 8;
        for (var o = 0; o < frames; o += step)
        {
            var n = Math.Min(step, frames - o);
            Update(n);
            Channel(left.Slice(o, n), 0);
            if (stereo) Channel(right.Slice(o, n), 5);
        }
    }

    private void Channel(Span<float> x, int s)
    {
        for (var i = 0; i < x.Length; i++)
        {
            var v = x[i];
            if (_lowCutOn) v = _lowCut.Process(ref _state[s], v);
            v = _low.Process(ref _state[s + 1], v);
            v = _mid.Process(ref _state[s + 2], v);
            v = _high.Process(ref _state[s + 3], v);
            if (_highCutOn) v = _highCut.Process(ref _state[s + 4], v);
            x[i] = v;
        }
    }
}

/// <summary>Wah: a resonant band-pass swept by a pedal position or the playing envelope (auto-wah).</summary>
internal sealed class Wah : Effect
{
    public static readonly EffectInfo Type = new("wah", "Wah", "Filter",
    [
        ParamInfo.Choice("mode", "Mode", ["Pedal", "Auto"]),
        new("position", "Pedal", 0, 100, 50, "%", SmoothingMs: 15),
        new("sensitivity", "Sensitivity", 0, 100, 50, "%"),
        new("q", "Resonance", 1, 12, 5, "", ParamCurve.Log),
        new("low", "Heel freq", 200, 800, 380, "Hz", ParamCurve.Log),
        new("high", "Toe freq", 1000, 4000, 2200, "Hz", ParamCurve.Log),
    ]);
    private const int Mode = 0, Position = 1, Sensitivity = 2, Q = 3, Low = 4, High = 5;

    public Wah() : base(Type) { }

    private Envelope _env;
    private readonly Svf.State[] _state = new Svf.State[2];
    private Svf _filter;


    protected override void OnSampleRate() => _env.Configure(4, 120, SampleRate);

    public override void Reset()
    {
        Array.Clear(_state);
        _env.Value = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var auto = D(Mode) == 1;
        var low = P(Low).Advance(frames);
        var high = P(High).Advance(frames);
        var sensitivity = P(Sensitivity).Advance(frames) * 0.01f;
        for (var i = 0; i < frames; i++)
        {
            var level = MathF.Abs(left[i]);
            if (stereo) level = MathF.Max(level, MathF.Abs(right[i]));
            var env = _env.Next(level);
            var position = auto ? MathF.Min(1, env * (2 + 60 * sensitivity * sensitivity)) : P(Position).Next() * 0.01f;
            var hz = low * MathF.Pow(high / low, position);
            _filter.Bandpass(hz, P(Q).Next(), SampleRate);
            var (lp, bp) = _filter.ProcessLowBand(ref _state[0], left[i]);
            left[i] = 1.6f * bp + 0.2f * lp;
            if (stereo)
            {
                (lp, bp) = _filter.ProcessLowBand(ref _state[1], right[i]);
                right[i] = 1.6f * bp + 0.2f * lp;
            }
        }
        _env.Value = SampleMath.Flush(_env.Value);
    }
}
