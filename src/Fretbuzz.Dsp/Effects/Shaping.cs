using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>Graphic EQ: eight bands an octave apart (50 Hz to 6.4 kHz) and a level.</summary>
internal sealed class GraphicEq : Effect
{
    internal static readonly float[] BandHz = [50, 100, 200, 400, 800, 1600, 3200, 6400];

    public static readonly EffectInfo Type = new("graphiceq", "Graphic EQ", "Filter",
    [
        .. BandHz.Select(hz => new ParamInfo($"b{hz:0}", hz < 1000 ? $"{hz:0} Hz" : $"{hz / 1000:0.#} kHz", -15, 15, 0, "dB")),
        new("level", "Level", -15, 15, 0, "dB"),
    ]);
    private const int Bands = 8, Level = 8, Step = 8;

    private readonly Svf[] _filters = new Svf[Bands];
    private readonly bool[] _flat = new bool[Bands];
    private readonly Svf.State[] _state = new Svf.State[2 * Bands];
    private bool _dirty = true;

    public GraphicEq() : base(Type) { }

    protected override void OnSampleRate() => _dirty = true;
    public override void Reset() => Array.Clear(_state);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var stereo = !right.IsEmpty;
        for (var o = 0; o < left.Length; o += Step)
        {
            var n = Math.Min(Step, left.Length - o);
            for (var b = 0; b < Bands; b++)
            {
                if (!P(b).IsRamping && !_dirty) continue;
                var db = P(b).Advance(n);
                _flat[b] = MathF.Abs(db) < 0.01f;
                _filters[b].Bell(BandHz[b], 1.4f, db, SampleRate);
            }
            _dirty = false;
            for (var i = o; i < o + n; i++)
            {
                var level = DbToGain(P(Level).Next());
                var v = left[i];
                for (var b = 0; b < Bands; b++)
                    if (!_flat[b]) v = _filters[b].Process(ref _state[b], v);
                left[i] = v * level;
                if (!stereo) continue;
                v = right[i];
                for (var b = 0; b < Bands; b++)
                    if (!_flat[b]) v = _filters[b].Process(ref _state[Bands + b], v);
                right[i] = v * level;
            }
        }
    }
}

/// <summary>Lo-fi filter: a narrow band with some grit, the sound of a telephone, a small radio or a megaphone.</summary>
internal sealed class LoFi : Effect
{
    public static readonly EffectInfo Type = new("lofi", "Lo-fi filter", "Filter",
    [
        new("low", "Low cut", 100, 2000, 400, "Hz", ParamCurve.Log),
        new("high", "High cut", 800, 8000, 3000, "Hz", ParamCurve.Log),
        new("drive", "Grit", 0, 100, 30, "%"),
        new("mix", "Mix", 0, 100, 100, "%"),
    ]);
    private const int Low = 0, High = 1, Drive = 2, Mix = 3;

    private Svf _low, _high;
    private readonly Svf.State[] _state = new Svf.State[8]; // 2 channels × (low cut ×2, high cut ×2)

    public LoFi() : base(Type) { }

    public override void Reset() => Array.Clear(_state);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        _low.Highpass(P(Low).Advance(frames), 0.7071f, SampleRate);
        _high.Lowpass(P(High).Advance(frames), 0.7071f, SampleRate);
        for (var i = 0; i < frames; i++)
        {
            var drive = 1 + 9 * P(Drive).Next() * 0.01f;
            var mix = P(Mix).Next() * 0.01f;
            left[i] += mix * (Channel(left[i], 0, drive) - left[i]);
            if (stereo) right[i] += mix * (Channel(right[i], 4, drive) - right[i]);
        }
    }

    // The grit sits between the two cuts: the band is narrow before it clips, and the high cut takes the clipper's edge off.
    private float Channel(float x, int s, float drive)
    {
        var v = _low.Process(ref _state[s + 1], _low.Process(ref _state[s], x));
        v = SampleMath.SoftClip(v * drive) / MathF.Sqrt(drive);
        return _high.Process(ref _state[s + 3], _high.Process(ref _state[s + 2], v));
    }
}

/// <summary>
/// Acoustic simulator: shapes an electric guitar towards a miked acoustic one. The pickup's mids are cut, the body's
/// two lowest resonances and the strings' top end are raised. A rough likeness, as these pedals are.
/// </summary>
internal sealed class AcousticSim : Effect
{
    public static readonly EffectInfo Type = new("acoustic", "Acoustic simulator", "Filter",
    [
        new("body", "Body", 0, 100, 50, "%"),
        new("top", "Top", 0, 100, 60, "%"),
        new("mid", "Mid", -12, 12, -5, "dB"),
        new("level", "Level", -15, 15, 0, "dB"),
    ]);
    private const int Body = 0, Top = 1, Mid = 2, Level = 3, Filters = 6, Step = 8;

    private readonly Svf[] _filters = new Svf[Filters];
    private readonly Svf.State[] _state = new Svf.State[2 * Filters];
    private bool _dirty = true;

    public AcousticSim() : base(Type) { }

    protected override void OnSampleRate() => _dirty = true;
    public override void Reset() => Array.Clear(_state);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var stereo = !right.IsEmpty;
        for (var o = 0; o < left.Length; o += Step)
        {
            var n = Math.Min(Step, left.Length - o);
            if (_dirty || P(Body).IsRamping || P(Top).IsRamping || P(Mid).IsRamping)
            {
                _dirty = false;
                var body = P(Body).Advance(n) * 0.01f;
                var top = P(Top).Advance(n) * 0.01f;
                _filters[0].Highpass(75, 0.8f, SampleRate);
                _filters[1].Bell(105, 1.6f, 9 * body, SampleRate);  // the air in the body
                _filters[2].Bell(210, 2.2f, 5 * body, SampleRate);  // the top plate
                _filters[3].Bell(750, 0.8f, P(Mid).Advance(n), SampleRate);
                _filters[4].HighShelf(3200, 0.7071f, 12 * top, SampleRate);
                _filters[5].Lowpass(13000, 0.7071f, SampleRate);
            }
            for (var i = o; i < o + n; i++)
            {
                var level = DbToGain(P(Level).Next()) * 0.7f;
                var v = left[i];
                for (var f = 0; f < Filters; f++) v = _filters[f].Process(ref _state[f], v);
                left[i] = v * level;
                if (!stereo) continue;
                v = right[i];
                for (var f = 0; f < Filters; f++) v = _filters[f].Process(ref _state[Filters + f], v);
                right[i] = v * level;
            }
        }
    }
}

/// <summary>
/// Booster in front of an amp: clean (everything louder), treble (a treble booster: the lows stay behind, which keeps
/// a driven amp tight and bright) or mid (a mid hump, as an overdrive pedal with its gain down). It doesn't clip itself.
/// </summary>
internal sealed class Boost : Effect
{
    public static readonly EffectInfo Type = new("boost", "Boost", "Drive",
    [
        new("gain", "Gain", 0, 30, 12, "dB"),
        ParamInfo.Choice("voice", "Voice", ["Clean", "Treble", "Mid"]),
    ]);
    private const int Gain = 0, Voice = 1;

    private Svf _high, _low;
    private readonly Svf.State[] _state = new Svf.State[4];

    public Boost() : base(Type) { }

    protected override void OnSampleRate() => OnDiscreteChanged();

    protected override void OnDiscreteChanged()
    {
        _high.Highpass(D(Voice) == 1 ? 1400 : 720, 0.5f, SampleRate);
        _low.Lowpass(D(Voice) == 1 ? 18000 : 3800, 0.5f, SampleRate);
    }

    public override void Reset() => Array.Clear(_state);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var voice = D(Voice);
        for (var i = 0; i < frames; i++)
        {
            var gain = DbToGain(P(Gain).Next());
            left[i] = Channel(left[i], 0, gain, voice);
            if (stereo) right[i] = Channel(right[i], 2, gain, voice);
        }
    }

    private float Channel(float x, int s, float gain, int voice)
    {
        if (voice == 0) return x * gain;
        var band = _low.Process(ref _state[s + 1], _high.Process(ref _state[s], x));
        // Treble: only the band is passed on, with a little of the rest. Mid: the band is added to the whole signal.
        return voice == 1 ? gain * band + 0.25f * x : x + (gain - 1) * band;
    }
}
