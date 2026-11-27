using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>
/// Stereo delay up to 2 s: damped feedback, light modulation, optional ping-pong. A new time is reached by
/// crossfading to a second read head (no click and no pitch sweep).
/// </summary>
public sealed partial class Delay : Effect
{
    public static readonly EffectInfo Type = new("delay", "Delay", "Time",
    [
        new("time", "Time", 20, 2000, 400, "ms", ParamCurve.Log, SmoothingMs: 0),
        new("feedback", "Feedback", 0, 95, 35, "%"),
        new("tone", "Tone", 1000, 20000, 6000, "Hz", ParamCurve.Log),
        new("modulation", "Modulation", 0, 100, 10, "%"),
        ParamInfo.Toggle("pingpong", "Ping-pong"),
        new("mix", "Mix", 0, 100, 30, "%"),
    ], MakesStereo: true);
    private const int Time = 0, Feedback = 1, Tone = 2, Modulation = 3, PingPong = 4, Mix = 5;

    private readonly DelayLine[] _lines = new DelayLine[2];
    private readonly Svf.State[] _damp = new Svf.State[2];
    private Svf _dampFilter;
    private Lfo _lfo;
    private float _head = -1, _nextHead, _fade; // read heads (samples); _fade > 0 while crossfading to _nextHead
    private const float CrossfadeMs = 40;

    public Delay() : base(Type)
    {
        var size = DelayLine.SizeFor(MaxSampleRate * 2 + MaxSampleRate / 50);
        for (var c = 0; c < 2; c++) _lines[c].Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        for (var c = 0; c < 2; c++) _lines[c].Configure((int)(SampleRate * 2.02f));
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        Array.Clear(_damp);
        _lfo.Phase = 0;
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
        _dampFilter.Lowpass(P(Tone).Advance(frames), 0.6f, SampleRate);
        var pingPong = D(PingPong) == 1 && stereo;
        var msToSamples = SampleRate / 1000;
        var fadeStep = 1 / (CrossfadeMs * msToSamples);
        for (var i = 0; i < frames; i++)
        {
            var target = P(Time).Next() * msToSamples;
            if (_head < 0) _head = target;
            if (_fade == 0 && MathF.Abs(target - _head) > 0.5f) { _nextHead = target; _fade = fadeStep; }
            var feedback = P(Feedback).Next() * 0.01f;
            var mod = P(Modulation).Next() * 0.01f * 0.002f * SampleRate * _lfo.NextSine(0.6f, SampleRate); // ±2 ms at 100 %
            var mix = P(Mix).Next() * 0.01f;
            var wetL = _dampFilter.Process(ref _damp[0], Tap(0, mod));
            if (!stereo)
            {
                _lines[0].Write(SampleMath.Flush(left[i] + feedback * wetL));
                left[i] += mix * wetL;
                AdvanceFade(fadeStep);
                continue;
            }
            var wetR = _dampFilter.Process(ref _damp[1], Tap(1, -mod));
            float inL = left[i], inR = right[i];
            if (pingPong)
            {
                // Mono input enters on the left; each repeat crosses to the other side.
                _lines[0].Write(SampleMath.Flush(0.5f * (inL + inR) + feedback * wetR));
                _lines[1].Write(SampleMath.Flush(feedback * wetL));
            }
            else
            {
                _lines[0].Write(SampleMath.Flush(inL + feedback * wetL));
                _lines[1].Write(SampleMath.Flush(inR + feedback * wetR));
            }
            // Delay mix keeps the dry signal at full level (it's an add-on, unlike a chorus).
            left[i] = inL + mix * wetL;
            right[i] = inR + mix * wetR;
            AdvanceFade(fadeStep);
        }
    }
}

public sealed partial class Delay
{
    private void AdvanceFade(float step)
    {
        if (_fade == 0) return;
        _fade += step;
        if (_fade < 1) return;
        _head = _nextHead;
        _fade = 0;
    }
}

/// <summary>
/// Algorithmic stereo reverb: pre-delay, four input diffusers, an 8-line feedback delay network with a Hadamard
/// matrix, per-line damping and slow modulation against metallic ringing.
/// </summary>
internal sealed class Reverb : Effect
{
    public static readonly EffectInfo Type = new("reverb", "Reverb", "Time",
    [
        new("decay", "Decay", 0.2f, 12, 2, "s", ParamCurve.Log),
        new("size", "Size", 20, 100, 70, "%", SmoothingMs: 1000),
        new("predelay", "Pre-delay", 0, 200, 10, "ms", SmoothingMs: 100),
        new("damping", "Damping", 1000, 20000, 6000, "Hz", ParamCurve.Log),
        new("mix", "Mix", 0, 100, 25, "%"),
    ], MakesStereo: true);
    private const int Decay = 0, Size = 1, PreDelay = 2, Damping = 3, Mix = 4;

    private const int Lines = 8;
    private static readonly float[] LineMs = [29.7f, 37.1f, 41.1f, 43.7f, 53.1f, 59.3f, 67.3f, 73.1f];
    private static readonly float[] DiffuserMs = [4.7f, 3.6f, 12.7f, 9.3f];
    private const float DiffuserGain = 0.65f;

    private readonly DelayLine[] _lines = new DelayLine[Lines];
    private readonly DelayLine[] _diffusers = new DelayLine[4];
    private DelayLine _pre;
    private readonly float[] _damp = new float[Lines];
    private readonly float[] _v = new float[Lines];
    private readonly float[] _gains = new float[Lines];
    private Lfo _lfo;

    public Reverb() : base(Type)
    {
        foreach (ref var line in _lines.AsSpan())
        {
            var size = DelayLine.SizeFor(MaxSampleRate * 76 / 1000);
            line.Init(AllocNative(size));
        }
        foreach (ref var d in _diffusers.AsSpan())
        {
            var size = DelayLine.SizeFor(MaxSampleRate * 13 / 1000);
            d.Init(AllocNative(size));
        }
        var preSize = DelayLine.SizeFor(MaxSampleRate / 5 + 64);
        _pre.Init(AllocNative(preSize));
    }

    protected override void OnSampleRate()
    {
        foreach (ref var line in _lines.AsSpan()) line.Configure((int)(SampleRate * 0.076f));
        foreach (ref var d in _diffusers.AsSpan()) d.Configure((int)(SampleRate * 0.013f));
        _pre.Configure((int)(SampleRate * 0.2f) + 64);
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        foreach (var d in _diffusers) d.Clear();
        _pre.Clear();
        Array.Clear(_damp);
        _lfo.Phase = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var rate = SampleRate;
        var decay = P(Decay).Advance(frames);
        var size = P(Size).Advance(frames) * 0.01f;
        var damping = 1 - MathF.Exp(-2 * MathF.PI * P(Damping).Advance(frames) / rate);
        for (var k = 0; k < Lines; k++)
            _gains[k] = MathF.Pow(10, -3 * LineMs[k] * size / 1000 / decay); // −60 dB after `decay` seconds
        var msToSamples = rate / 1000;
        for (var i = 0; i < frames; i++)
        {
            var pre = P(PreDelay).Next() * msToSamples;
            var mix = P(Mix).Next() * 0.01f;
            var inL = left[i];
            var inR = stereo ? right[i] : inL;
            _pre.Write(0.5f * (inL + inR));
            var x = _pre.Read(MathF.Max(1, pre));

            // Input diffusion (Schroeder allpasses).
            for (var d = 0; d < 4; d++)
            {
                var delayed = _diffusers[d].ReadInt(Math.Max(1, (int)(DiffuserMs[d] * msToSamples)));
                var w = x + DiffuserGain * delayed;
                _diffusers[d].Write(SampleMath.Flush(w));
                x = delayed - DiffuserGain * w;
            }

            // Read the lines (two of them slowly modulated), damp, mix with Hadamard, feed back.
            var mod = 0.0008f * rate * _lfo.NextSine(0.3f, rate); // ±0.8 ms
            for (var k = 0; k < Lines; k++)
            {
                var len = LineMs[k] * size * msToSamples + (k == 2 ? mod : k == 5 ? -mod : 0);
                var y = _lines[k].Read(len);
                _damp[k] += damping * (y - _damp[k]);
                _v[k] = _damp[k] * _gains[k];
            }
            Hadamard8(_v);
            var outL = 0f;
            var outR = 0f;
            for (var k = 0; k < Lines; k++)
            {
                _lines[k].Write(SampleMath.Flush(_v[k] + ((k & 1) == 0 ? x : -x)));
                if ((k & 1) == 0) outL += _damp[k]; else outR += _damp[k];
            }
            outL *= 0.35f;
            outR *= 0.35f;
            // Dry stays at full level; the reverb is added (as on a pedal).
            left[i] = inL + mix * outL;
            if (stereo) right[i] = inR + mix * outR;
        }
        for (var k = 0; k < Lines; k++) _damp[k] = SampleMath.Flush(_damp[k]);
    }

    /// <summary>In-place fast Walsh–Hadamard transform, scaled to stay orthonormal (energy preserving).</summary>
    private static void Hadamard8(float[] v)
    {
        for (var h = 1; h < Lines; h *= 2)
            for (var i = 0; i < Lines; i += 2 * h)
                for (var j = i; j < i + h; j++)
                {
                    var a = v[j];
                    var b = v[j + h];
                    v[j] = a + b;
                    v[j + h] = a - b;
                }
        const float scale = 0.35355339f; // 1/√8
        for (var k = 0; k < Lines; k++) v[k] *= scale;
    }
}
