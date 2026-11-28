using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>
/// Tape echo: every repeat goes through the tape again, so it loses highs and lows, is saturated a little more and
/// wobbles in pitch with the transport (slow wow, quick flutter). A new time is reached by crossfading to a second
/// read head, as in <see cref="Delay"/>.
/// </summary>
internal sealed class TapeEcho : Effect
{
    public static readonly EffectInfo Type = new("tape", "Tape echo", "Time",
    [
        new("time", "Time", 40, 1500, 375, "ms", ParamCurve.Log, SmoothingMs: 0),
        new("feedback", "Feedback", 0, 95, 40, "%"),
        new("wobble", "Wow & flutter", 0, 100, 30, "%", SmoothingMs: 100),
        new("tone", "Tone", 800, 8000, 3200, "Hz", ParamCurve.Log),
        new("drive", "Saturation", 0, 100, 30, "%"),
        new("mix", "Mix", 0, 100, 35, "%"),
    ]);
    private const int Time = 0, Feedback = 1, Wobble = 2, Tone = 3, Drive = 4, Mix = 5;
    private const float CrossfadeMs = 40, MaxSeconds = 1.52f;
    // Wow: two slow turns that never line up (±1.5 % of pitch together at full); flutter: ±0.5 % at 7 Hz.
    private const float WowHz = 0.47f, Wow2Hz = 1.13f, FlutterHz = 7.1f, WowMs = 3.2f, Wow2Ms = 0.8f, FlutterMs = 0.11f;

    private readonly DelayLine[] _lines = new DelayLine[2];
    private readonly Svf.State[] _high = new Svf.State[2], _low = new Svf.State[2];
    private Svf _highCut, _lowCut;
    private Lfo _wow, _wow2, _flutter;
    private float _head = -1, _nextHead, _fade;

    public TapeEcho() : base(Type)
    {
        var size = DelayLine.SizeFor((int)(MaxSampleRate * MaxSeconds));
        for (var c = 0; c < 2; c++) _lines[c].Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        for (var c = 0; c < 2; c++) _lines[c].Configure((int)(SampleRate * MaxSeconds));
        _lowCut.Highpass(110, 0.6f, SampleRate);
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        Array.Clear(_high);
        Array.Clear(_low);
        _wow.Phase = _wow2.Phase = _flutter.Phase = 0;
        _head = -1;
        _fade = 0;
    }

    private float Tap(int line, float mod) =>
        _fade > 0
            ? (1 - _fade) * _lines[line].Read(_head + mod) + _fade * _lines[line].Read(_nextHead + mod)
            : _lines[line].Read(_head + mod);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        _highCut.Lowpass(P(Tone).Advance(frames), 0.6f, SampleRate);
        var drive = 1 + 3 * P(Drive).Advance(frames) * 0.01f;
        var msToSamples = SampleRate / 1000;
        var fadeStep = 1 / (CrossfadeMs * msToSamples);
        for (var i = 0; i < frames; i++)
        {
            var target = P(Time).Next() * msToSamples;
            if (_head < 0) _head = target;
            if (_fade == 0 && MathF.Abs(target - _head) > 0.5f) { _nextHead = target; _fade = fadeStep; }
            var feedback = P(Feedback).Next() * 0.01f;
            var mix = P(Mix).Next() * 0.01f;
            var mod = P(Wobble).Next() * 0.01f * msToSamples * (WowMs * _wow.NextSine(WowHz, SampleRate)
                + Wow2Ms * _wow2.NextSine(Wow2Hz, SampleRate) + FlutterMs * _flutter.NextSine(FlutterHz, SampleRate));
            left[i] = Channel(0, left[i], mod, feedback, drive, mix);
            if (stereo) right[i] = Channel(1, right[i], mod, feedback, drive, mix);
            if (_fade == 0) continue;
            _fade += fadeStep;
            if (_fade < 1) continue;
            _head = _nextHead;
            _fade = 0;
        }
    }

    private float Channel(int c, float x, float mod, float feedback, float drive, float mix)
    {
        var wet = _lowCut.Process(ref _low[c], _highCut.Process(ref _high[c], Tap(c, mod)));
        // What goes onto the tape is saturated: loud repeats compress instead of building up.
        _lines[c].Write(SampleMath.Flush(SampleMath.SoftClip((x + feedback * wet) * drive) / drive));
        return x + mix * wet;
    }
}

/// <summary>
/// Spring reverb: three springs, each a delay loop whose signal passes a chain of stretched allpass filters on every
/// round trip. The allpasses delay the highs (up to about 5 kHz) more than the lows, which makes each echo a short
/// downward chirp: the "drip" of a spring tank.
/// </summary>
internal sealed class SpringReverb : Effect
{
    public static readonly EffectInfo Type = new("spring", "Spring reverb", "Time",
    [
        new("decay", "Decay", 0.5f, 6, 2.5f, "s", ParamCurve.Log),
        new("tone", "Tone", 1500, 6000, 3800, "Hz", ParamCurve.Log),
        new("drip", "Drip", 0, 100, 60, "%"),
        new("mix", "Mix", 0, 100, 25, "%"),
    ]);
    private const int Decay = 0, Tone = 1, Drip = 2, Mix = 3;

    private const int Springs = 3, Sections = 24, MaxStretch = 32;
    private static readonly float[] LoopMs = [37.1f, 44.3f, 53.9f];
    private static readonly float[] ChirpHz = [4300, 4700, 5100]; // each spring's allpasses work below this

    private readonly DelayLine[] _lines = new DelayLine[Springs];
    private readonly float[] _w = new float[Springs * Sections * MaxStretch];
    private readonly int[] _stretch = new int[Springs], _at = new int[Springs];
    private readonly float[] _damp = new float[Springs], _gain = new float[Springs], _out = new float[Springs];
    private Svf _inputCut;
    private Svf.State _input;

    public SpringReverb() : base(Type)
    {
        foreach (ref var line in _lines.AsSpan()) line.Init(AllocNative(DelayLine.SizeFor(MaxSampleRate * 56 / 1000)));
    }

    protected override void OnSampleRate()
    {
        for (var s = 0; s < Springs; s++)
        {
            _lines[s].Configure((int)(SampleRate * 0.056f));
            _stretch[s] = Math.Clamp((int)MathF.Round(SampleRate / (2 * ChirpHz[s])), 1, MaxStretch);
        }
        _inputCut.Highpass(140, 0.6f, SampleRate);
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        Array.Clear(_w);
        Array.Clear(_at);
        Array.Clear(_damp);
        _input = default;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var decay = P(Decay).Advance(frames);
        var damping = 1 - MathF.Exp(-2 * MathF.PI * P(Tone).Advance(frames) / SampleRate);
        var a = 0.3f + 0.4f * P(Drip).Advance(frames) * 0.01f;
        for (var s = 0; s < Springs; s++) _gain[s] = MathF.Pow(10, -3 * (LoopMs[s] + 5) / 1000 / decay);
        var msToSamples = SampleRate / 1000;
        for (var i = 0; i < frames; i++)
        {
            var mix = P(Mix).Next() * 0.01f;
            var inL = left[i];
            var inR = stereo ? right[i] : inL;
            var x = _inputCut.Process(ref _input, 0.5f * (inL + inR));
            for (var s = 0; s < Springs; s++)
            {
                var v = _lines[s].ReadInt(Math.Max(1, (int)(LoopMs[s] * msToSamples)));
                // Stretched allpasses: w[n] = x[n] − a·w[n−K], y[n] = a·w[n] + w[n−K].
                var k = _stretch[s];
                var at = _at[s];
                var w = _w.AsSpan(s * Sections * MaxStretch, Sections * MaxStretch);
                for (var n = 0; n < Sections; n++)
                {
                    ref var old = ref w[n * MaxStretch + at];
                    var now = v - a * old;
                    v = a * now + old;
                    old = SampleMath.Flush(now);
                }
                _at[s] = at + 1 >= k ? 0 : at + 1;
                _damp[s] += damping * (v - _damp[s]);
                _out[s] = _damp[s];
                _lines[s].Write(SampleMath.Flush(x + _gain[s] * _damp[s]));
            }
            // Dry stays at full level; the springs are added, a little differently on each side.
            left[i] = inL + mix * 0.5f * (_out[0] - _out[1] + _out[2]);
            if (stereo) right[i] = inR + mix * 0.5f * (_out[0] + _out[1] - _out[2]);
        }
        for (var s = 0; s < Springs; s++) _damp[s] = SampleMath.Flush(_damp[s]);
    }
}
