using Fretbuzz.Dsp.Primitives;
using Fretbuzz.Dsp.Resampling;

namespace Fretbuzz.Dsp.Effects;

/// <summary>
/// A built-in amp, for tones that must work without a capture file: input voicing, one to three valve stages
/// (4× oversampled, with filters between them), a tone stack and presence. The voices are families of amps, not
/// models of circuits; a NAM capture (<see cref="Amp"/>) is the better sound when there is one. Mono, like the amp
/// block: a stereo signal is summed first. Follow it with a cabinet (<see cref="CabSim"/> or <see cref="Cab"/>).
/// </summary>
internal sealed class AmpSim : Effect
{
    public static readonly string[] Voices = ["Clean", "Tweed", "Chime", "Crunch", "Lead", "High gain", "Bass"];

    public static readonly EffectInfo Type = new("ampsim", "Amp", "Amp",
    [
        ParamInfo.Choice("voice", "Voice", Voices),
        new("gain", "Gain", 0, 10, 5),
        new("bass", "Bass", 0, 10, 5),
        new("mid", "Mid", 0, 10, 5),
        new("treble", "Treble", 0, 10, 5),
        new("presence", "Presence", 0, 10, 5),
        new("level", "Level", -24, 12, 0, "dB"),
    ]);
    private const int VoiceParam = 0, Gain = 1, Bass = 2, Mid = 3, Treble = 4, Presence = 5, Level = 6;
    private const int Step = 8, MaxStages = 3;

    /// <summary>
    /// What makes a family: how much low end reaches the valves (<c>InputHz</c>), the emphasis before them
    /// (<c>Bright*</c>, <c>Push*</c>), the gain range in dB over all stages, the band kept between stages, how lopsided
    /// the valves clip, where the tone stack works, and the output trim.
    /// </summary>
    private readonly record struct Voice(float InputHz, float BrightHz, float BrightDb, float PushHz, float PushDb,
        float GainMin, float GainMax, int Stages, float BetweenLowHz, float BetweenHighHz, float Asymmetry,
        float BassHz, float MidHz, float TrebleHz, float TrimDb);

    private static readonly Voice[] Table =
    [
        new(60, 2500, 4, 500, -3, 0, 26, 1, 20, 9000, 0.15f, 100, 450, 3000, -8),    // Clean: American, scooped, lots of headroom
        new(80, 2500, 1, 700, 2, 6, 38, 2, 90, 6500, 0.35f, 110, 600, 2600, -11),    // Tweed: small, mid-heavy, breaks up early
        new(90, 3000, 6, 1000, 1, 4, 36, 2, 100, 8000, 0.25f, 100, 700, 3200, -11),  // Chime: class A, bright
        new(110, 2000, 5, 800, 3, 10, 44, 2, 150, 7000, 0.3f, 100, 650, 3000, -12),  // Crunch: British stack
        new(140, 1800, 5, 800, 5, 18, 56, 3, 200, 6500, 0.3f, 100, 650, 3000, -13),  // Lead: the same, hot-rodded
        new(160, 1500, 3, 900, 2, 24, 66, 3, 250, 6000, 0.2f, 90, 650, 3200, -13),   // High gain: tight lows, saturated
        new(30, 2500, 0, 500, 0, 0, 30, 1, 20, 5000, 0.2f, 80, 500, 2500, -8),       // Bass
    ];

    private readonly Oversampler4x _os = new();
    private readonly NativeBuffer _buffer;
    private Svf _input, _bright, _push, _bass, _mid, _treble, _presence;
    private Svf.State _inputState, _brightState, _pushState, _bassState, _midState, _trebleState, _presenceState;
    private readonly float[] _low = new float[MaxStages], _high = new float[MaxStages];
    private float _lowCoefficient, _highCoefficient, _dcCoefficient, _dcX, _dcY;
    private bool _dirty = true;

    public AmpSim() : base(Type) => _buffer = AllocNative(4 * SubBlock);

    protected override void OnSampleRate() => OnDiscreteChanged();

    protected override void OnDiscreteChanged()
    {
        if (SampleRate <= 0) return;
        ref readonly var v = ref Table[D(VoiceParam)];
        _input.Highpass(v.InputHz, 0.7071f, SampleRate);
        _bright.HighShelf(v.BrightHz, 0.7071f, v.BrightDb, SampleRate);
        _push.Bell(v.PushHz, 0.7f, v.PushDb, SampleRate);
        _lowCoefficient = 1 - MathF.Exp(-2 * MathF.PI * v.BetweenLowHz / (4 * SampleRate));
        _highCoefficient = 1 - MathF.Exp(-2 * MathF.PI * v.BetweenHighHz / (4 * SampleRate));
        _dcCoefficient = 1 - 2 * MathF.PI * 15 / SampleRate;
        _dirty = true;
    }

    public override void Reset()
    {
        _os.Reset();
        _inputState = _brightState = _pushState = _bassState = _midState = _trebleState = _presenceState = default;
        Array.Clear(_low);
        Array.Clear(_high);
        _dcX = _dcY = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        ref readonly var voice = ref Table[D(VoiceParam)];
        Span<float> x = stackalloc float[frames];
        Span<float> gain = stackalloc float[frames];
        for (var i = 0; i < frames; i++)
        {
            var v = stereo ? 0.5f * (left[i] + right[i]) : left[i];
            v = _input.Process(ref _inputState, v);
            v = _bright.Process(ref _brightState, v);
            x[i] = _push.Process(ref _pushState, v);
            // The gain knob in dB, shared out over the stages.
            gain[i] = DbToGain((voice.GainMin + (voice.GainMax - voice.GainMin) * P(Gain).Next() * 0.1f) / voice.Stages);
        }

        var os = _buffer.Slice(0, 4 * frames);
        _os.Up(x, os);
        var lopsided = 1 + voice.Asymmetry;
        for (var stage = 0; stage < voice.Stages; stage++)
        {
            float low = _low[stage], high = _high[stage];
            for (var i = 0; i < os.Length; i++)
            {
                var v = os[i] * gain[i >> 2];
                // A valve: the negative half clips earlier and harder. Each stage inverts, so the next one clips the other half.
                v = v > 0 ? SampleMath.SoftClip(v) : SampleMath.SoftClip(v * lopsided) / lopsided;
                low += _lowCoefficient * (v - low);      // coupling capacitor: no DC, fewer lows into the next stage
                high += _highCoefficient * (v - low - high);
                os[i] = -high;
            }
            _low[stage] = SampleMath.Flush(low);
            _high[stage] = SampleMath.Flush(high);
        }
        _os.Down(os, x);

        var trim = voice.TrimDb;
        for (var o = 0; o < frames; o += Step)
        {
            var n = Math.Min(Step, frames - o);
            if (_dirty || P(Bass).IsRamping || P(Mid).IsRamping || P(Treble).IsRamping || P(Presence).IsRamping)
            {
                _dirty = false;
                _bass.LowShelf(voice.BassHz, 0.7071f, 2.4f * (P(Bass).Advance(n) - 5), SampleRate);
                _mid.Bell(voice.MidHz, 0.7f, 2 * (P(Mid).Advance(n) - 5), SampleRate);
                _treble.HighShelf(voice.TrebleHz, 0.7071f, 2.4f * (P(Treble).Advance(n) - 5), SampleRate);
                _presence.HighShelf(4500, 0.7071f, 1.2f * (P(Presence).Advance(n) - 5), SampleRate);
            }
            for (var i = o; i < o + n; i++)
            {
                var v = x[i];
                _dcY = v - _dcX + _dcCoefficient * _dcY;
                _dcX = v;
                v = _bass.Process(ref _bassState, _dcY);
                v = _mid.Process(ref _midState, v);
                v = _treble.Process(ref _trebleState, v);
                v = _presence.Process(ref _presenceState, v) * DbToGain(P(Level).Next() + trim);
                left[i] = v;
                if (stereo) right[i] = v;
            }
        }
        _dcY = SampleMath.Flush(_dcY);
    }
}

/// <summary>
/// A built-in speaker cabinet made of filters: the cabinet's low resonance, a dip in the low mids, the cone's
/// presence peak and the steep fall above it. Rougher than an impulse response (<see cref="Cab"/>), but needs no file.
/// </summary>
internal sealed class CabSim : Effect
{
    public static readonly string[] Cabinets = ["1x12 open", "2x12 open", "4x12 vintage", "4x12 modern", "1x15 bass", "8x10 bass"];

    public static readonly EffectInfo Type = new("cabsim", "Cabinet", "Amp",
    [
        ParamInfo.Choice("type", "Type", Cabinets, 2),
        new("mic", "Mic position", 0, 100, 50, "%"),
        new("resonance", "Resonance", 0, 100, 50, "%"),
        new("level", "Level", -15, 15, 0, "dB"),
    ]);
    private const int Kind = 0, Mic = 1, Resonance = 2, Level = 3, Filters = 6, Step = 8;

    private readonly record struct Shape(float LowHz, float LowQ, float ThumpHz, float ThumpDb, float DipHz, float DipDb,
        float PresenceHz, float PresenceDb, float TopHz);

    private static readonly Shape[] Table =
    [
        new(85, 0.9f, 130, 2, 450, -2, 2600, 4, 5200),
        new(80, 1.0f, 120, 3, 400, -2.5f, 2800, 4.5f, 5500),
        new(95, 1.2f, 120, 4, 500, -2, 2400, 5, 4600),
        new(90, 1.3f, 110, 5, 450, -4, 3000, 6, 5200),
        new(45, 1.0f, 80, 3, 400, -3, 1800, 2, 3500),
        new(40, 0.9f, 90, 2, 500, -2, 2500, 3, 4500),
    ];

    private readonly Svf[] _filters = new Svf[Filters];
    private readonly Svf.State[] _state = new Svf.State[2 * Filters];
    private bool _dirty = true;

    public CabSim() : base(Type) { }

    protected override void OnSampleRate() => _dirty = true;
    protected override void OnDiscreteChanged() => _dirty = true;
    public override void Reset() => Array.Clear(_state);

    protected override void Process(Span<float> left, Span<float> right)
    {
        var stereo = !right.IsEmpty;
        ref readonly var shape = ref Table[D(Kind)];
        for (var o = 0; o < left.Length; o += Step)
        {
            var n = Math.Min(Step, left.Length - o);
            if (_dirty || P(Mic).IsRamping || P(Resonance).IsRamping)
            {
                _dirty = false;
                var mic = P(Mic).Advance(n) * 0.01f;       // 0: at the cone's edge (dark), 1: at its middle (bright)
                var resonance = P(Resonance).Advance(n) * 0.01f;
                var top = shape.TopHz * (0.8f + 0.4f * mic);
                _filters[0].Highpass(shape.LowHz, shape.LowQ * (0.7f + 0.6f * resonance), SampleRate);
                _filters[1].Bell(shape.ThumpHz, 1.2f, shape.ThumpDb * 2 * resonance, SampleRate);
                _filters[2].Bell(shape.DipHz, 1, shape.DipDb, SampleRate);
                _filters[3].Bell(shape.PresenceHz * (0.85f + 0.3f * mic), 1.5f, shape.PresenceDb + 6 * (mic - 0.5f), SampleRate);
                _filters[4].Lowpass(top, 0.54f, SampleRate); // a 4th-order Butterworth in two sections
                _filters[5].Lowpass(top, 1.31f, SampleRate);
            }
            for (var i = o; i < o + n; i++)
            {
                var level = DbToGain(P(Level).Next());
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
