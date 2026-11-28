using Fretbuzz.Dsp.Primitives;

namespace Fretbuzz.Dsp.Effects;

/// <summary>
/// Rotary speaker (Leslie): the signal is split at 800 Hz into a horn and a drum that turn at their own speeds, each
/// heard by two microphones. Turning gives every band a Doppler shift (a modulated delay), a level change and, for
/// the horn, a duller sound while it faces away. The rotors have inertia: a new rate is reached in about a second
/// (horn) and several seconds (drum), which is the sound of switching between slow and fast.
/// </summary>
internal sealed class Rotary : Effect
{
    public static readonly EffectInfo Type = new("rotary", "Rotary speaker", "Modulation",
    [
        new("rate", "Rate", 0.3f, 9, 6, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 100, 70, "%"),
        new("balance", "Horn / drum", 0, 100, 50, "%"),
        new("drive", "Drive", 0, 100, 20, "%"),
        new("spread", "Spread", 0, 100, 80, "%"),
        new("mix", "Mix", 0, 100, 100, "%"),
    ], MakesStereo: true);
    private const int Rate = 0, Depth = 1, Balance = 2, Drive = 3, Spread = 4, Mix = 5;
    private const float CrossoverHz = 800, HornSeconds = 0.8f, DrumSeconds = 3.2f, DrumRatio = 0.86f;
    private const float BaseMs = 1.2f, HornDopplerMs = 0.55f, DrumDopplerMs = 0.18f;

    private DelayLine _horn, _drum;
    private Svf _crossover;
    private Svf.State _split;
    private float _hornRate = -1, _drumRate, _hornPhase, _drumPhase, _hornCoefficient, _drumCoefficient, _dullCoefficient;
    private readonly float[] _dull = new float[2];

    public Rotary() : base(Type)
    {
        var size = DelayLine.SizeFor(MaxSampleRate * 4 / 1000);
        _horn.Init(AllocNative(size));
        _drum.Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        _horn.Configure((int)(SampleRate * 0.004f));
        _drum.Configure((int)(SampleRate * 0.004f));
        _crossover.Lowpass(CrossoverHz, 0.5f, SampleRate);
        _hornCoefficient = 1 - MathF.Exp(-1 / (HornSeconds * SampleRate));
        _drumCoefficient = 1 - MathF.Exp(-1 / (DrumSeconds * SampleRate));
        _dullCoefficient = 1 - MathF.Exp(-2 * MathF.PI * 1800 / SampleRate);
    }

    public override void Reset()
    {
        _horn.Clear();
        _drum.Clear();
        _split = default;
        Array.Clear(_dull);
        _hornRate = -1; // start at the set rate, without the run-up
        _hornPhase = _drumPhase = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var msToSamples = SampleRate / 1000;
        for (var i = 0; i < frames; i++)
        {
            var target = P(Rate).Next();
            if (_hornRate < 0) { _hornRate = target; _drumRate = target * DrumRatio; }
            _hornRate += _hornCoefficient * (target - _hornRate);
            _drumRate += _drumCoefficient * (target * DrumRatio - _drumRate);
            _hornPhase += _hornRate / SampleRate;
            if (_hornPhase >= 1) _hornPhase -= 1;
            _drumPhase -= _drumRate / SampleRate; // the drum turns the other way
            if (_drumPhase < 0) _drumPhase += 1;

            var depth = P(Depth).Next() * 0.01f;
            var balance = P(Balance).Next() * 0.01f;
            var drive = 1 + 4 * P(Drive).Next() * 0.01f;
            var mic = P(Spread).Next() * 0.0025f; // each microphone up to a quarter turn off the middle
            var mix = P(Mix).Next() * 0.01f;
            var hornGain = MathF.Min(1, 2 * balance);
            var drumGain = MathF.Min(1, 2 * (1 - balance));

            var inL = left[i];
            var inR = stereo ? right[i] : inL;
            var x = SampleMath.SoftClip(0.5f * (inL + inR) * drive) / drive; // the cabinet's own amplifier
            var low = _crossover.Process(ref _split, x);
            _horn.Write(x - low);
            _drum.Write(low);

            var wetL = Rotor(ref _horn, _hornPhase - mic, depth, HornDopplerMs * msToSamples, 0.7f, ref _dull[0], true) * hornGain
                       + Rotor(ref _drum, _drumPhase - mic, depth, DrumDopplerMs * msToSamples, 0.45f, ref _dull[0], false) * drumGain;
            left[i] = inL + mix * (wetL - inL);
            if (!stereo) continue;
            var wetR = Rotor(ref _horn, _hornPhase + mic, depth, HornDopplerMs * msToSamples, 0.7f, ref _dull[1], true) * hornGain
                       + Rotor(ref _drum, _drumPhase + mic, depth, DrumDopplerMs * msToSamples, 0.45f, ref _dull[1], false) * drumGain;
            right[i] = inR + mix * (wetR - inR);
        }
        _dull[0] = SampleMath.Flush(_dull[0]);
        _dull[1] = SampleMath.Flush(_dull[1]);
    }

    /// <summary>One rotor as one microphone hears it: nearest and loudest when it faces the microphone.</summary>
    private float Rotor(ref DelayLine line, float phase, float depth, float doppler, float tremolo, ref float dull, bool horn)
    {
        var facing = MathF.Cos(2 * MathF.PI * phase); // 1: towards the microphone
        var v = line.Read(BaseMs * SampleRate / 1000 - depth * doppler * facing);
        if (horn)
        {
            // Facing away, the horn's highs don't reach the microphone.
            dull += _dullCoefficient * (v - dull);
            var away = depth * 0.5f * (1 - facing);
            v += 0.8f * away * (dull - v);
        }
        return v * (1 - depth * tremolo * 0.5f * (1 - facing));
    }
}

/// <summary>Tremolo: the level goes up and down, from a smooth amp tremolo (sine) to a chopped one (square).</summary>
internal sealed class Tremolo : Effect
{
    public static readonly EffectInfo Type = new("tremolo", "Tremolo", "Modulation",
    [
        new("rate", "Rate", 0.5f, 15, 5, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 100, 60, "%"),
        new("shape", "Shape", 0, 100, 0, "%"),
    ]);
    private const int Rate = 0, Depth = 1, Shape = 2;

    private Lfo _lfo;

    public Tremolo() : base(Type) { }

    public override void Reset() => _lfo.Phase = 0;

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        for (var i = 0; i < frames; i++)
        {
            var depth = P(Depth).Next() * 0.01f;
            // Shape: the sine driven into a soft clipper, up to nearly square (its edges stay a few ms wide).
            var push = 1 + 11 * P(Shape).Next() * 0.01f;
            var wave = SampleMath.SoftClip(push * _lfo.NextSine(P(Rate).Next(), SampleRate, 0.25f)) / SampleMath.SoftClip(push);
            var g = 1 - depth * 0.5f * (1 - wave);
            left[i] *= g;
            if (stereo) right[i] *= g;
        }
    }
}

/// <summary>
/// Vibe (Uni-Vibe style): four phase-shift stages with staggered ranges, swept by a lamp that brightens faster than
/// it dims. "Chorus" mixes the shifted signal with the dry one (the throbbing, phaser-like sound), "Vibrato" plays
/// the shifted signal alone (a pitch wobble).
/// </summary>
internal sealed class Vibe : Effect
{
    public static readonly EffectInfo Type = new("vibe", "Vibe", "Modulation",
    [
        new("rate", "Rate", 0.3f, 12, 1.6f, "Hz", ParamCurve.Log),
        new("depth", "Depth", 0, 100, 70, "%"),
        ParamInfo.Choice("mode", "Mode", ["Chorus", "Vibrato"]),
    ]);
    private const int Rate = 0, Depth = 1, Mode = 2;
    // The four stages' centre frequencies with the lamp half lit (the original's capacitors: 15 nF, 220 nF, 470 pF, 4.7 nF).
    private static readonly float[] StageHz = [530, 36, 16900, 1690];

    private readonly float[] _state = new float[2 * 4];
    private Lfo _lfo;
    private float _lamp, _brighten, _dim;

    public Vibe() : base(Type) { }

    protected override void OnSampleRate()
    {
        _brighten = Envelope.Coefficient(8, SampleRate);
        _dim = Envelope.Coefficient(30, SampleRate);
    }

    public override void Reset()
    {
        Array.Clear(_state);
        _lfo.Phase = 0;
        _lamp = 0.5f;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var vibrato = D(Mode) == 1;
        Span<float> gg = stackalloc float[4];
        for (var i = 0; i < frames; i++)
        {
            var drive = 0.5f + 0.5f * _lfo.NextSine(P(Rate).Next(), SampleRate);
            _lamp += (drive > _lamp ? _brighten : _dim) * (drive - _lamp);
            var sweep = MathF.Pow(15, P(Depth).Next() * 0.01f * (_lamp - 0.5f) * 2); // up to ±3.9 octaves
            for (var k = 0; k < 4; k++)
            {
                var g = MathF.Tan(MathF.PI * MathF.Min(StageHz[k] * sweep, SampleRate * 0.45f) / SampleRate);
                gg[k] = g / (1 + g);
            }
            left[i] = Voice(0, left[i], gg, vibrato);
            if (stereo) right[i] = Voice(4, right[i], gg, vibrato);
        }
    }

    private float Voice(int s, float x, ReadOnlySpan<float> gg, bool vibrato)
    {
        var v = x;
        for (var k = 0; k < 4; k++)
        {
            ref var z = ref _state[s + k];
            var low = z + gg[k] * (v - z);
            z = SampleMath.Flush(2 * low - z);
            v = 2 * low - v;
        }
        return vibrato ? v : 0.6f * (x + v);
    }
}
