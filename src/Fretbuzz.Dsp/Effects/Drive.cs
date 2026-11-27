using Fretbuzz.Dsp.Primitives;
using Fretbuzz.Dsp.Resampling;

namespace Fretbuzz.Dsp.Effects;

public enum DriveKind { Overdrive, Distortion, Fuzz }

/// <summary>
/// Overdrive, distortion and fuzz: pre-filter, gain, a 4× oversampled waveshaper, DC blocker, tone and level.
/// The three differ in their pre-filter and curve:
/// - Overdrive: mid-focused (cuts lows before clipping), smooth symmetric soft clip, some clean signal kept.
/// - Distortion: full range, harder, slightly asymmetric clip.
/// - Fuzz: biased, asymmetric hard clip with sag at high settings.
/// </summary>
public sealed class Drive : Effect
{
    public static readonly EffectInfo OverdriveType = Make("overdrive", "Overdrive", 18);
    public static readonly EffectInfo DistortionType = Make("distortion", "Distortion", 30);
    public static readonly EffectInfo FuzzType = Make("fuzz", "Fuzz", 36);

    private static EffectInfo Make(string type, string name, float drive) => new(type, name, "Drive",
    [
        new("drive", "Drive", 0, 48, drive, "dB"),
        new("tone", "Tone", 0, 100, 50, "%"),
        new("level", "Level", -30, 12, 0, "dB"),
    ]);
    private const int DriveDb = 0, Tone = 1, Level = 2;
    private const float OutputTrim = 0.3f; // a clipped full-scale signal is ≈ 10 dB above a clean guitar

    private readonly DriveKind _kind;
    private readonly Oversampler4x[] _os = [new(), new()];
    private readonly NativeBuffer _buffer; // the oversampled sub-block
    private readonly Svf.State[] _pre = new Svf.State[2], _post = new Svf.State[2];
    private readonly float[] _dcX = new float[2], _dcY = new float[2];
    private Svf _preFilter, _toneFilter;
    private float _dcCoefficient, _sag;

    public Drive(DriveKind kind) : base(kind switch
    {
        DriveKind.Overdrive => OverdriveType,
        DriveKind.Distortion => DistortionType,
        _ => FuzzType,
    })
    {
        _kind = kind;
        _buffer = AllocNative(4 * SubBlock);
    }

    protected override void OnSampleRate()
    {
        _preFilter.Highpass(_kind switch { DriveKind.Overdrive => 600, DriveKind.Distortion => 90, _ => 40 }, 0.6f, SampleRate);
        _dcCoefficient = 1 - 2 * MathF.PI * 10 / SampleRate;
    }

    public override void Reset()
    {
        foreach (var o in _os) o.Reset();
        Array.Clear(_pre); Array.Clear(_post); Array.Clear(_dcX); Array.Clear(_dcY);
        _sag = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        Span<float> gain = stackalloc float[frames];
        for (var i = 0; i < frames; i++) gain[i] = DbToGain(P(DriveDb).Next());
        var tone = P(Tone).Advance(frames) * 0.01f;
        _toneFilter.Lowpass(700 * MathF.Pow(12, tone), 0.6f, SampleRate * 1f); // 700 Hz .. 8.4 kHz
        Channel(left, 0, gain);
        if (stereo) Channel(right, 1, gain);
        for (var i = 0; i < frames; i++)
        {
            var level = DbToGain(P(Level).Next()) * OutputTrim;
            left[i] *= level;
            if (stereo) right[i] *= level;
        }
    }

    private void Channel(Span<float> x, int ch, ReadOnlySpan<float> gain)
    {
        var frames = x.Length;
        gain = gain[..frames];
        // Pre-filter: overdrive keeps the lows clean by blending them back after the clipper.
        Span<float> clean = stackalloc float[frames];
        for (var i = 0; i < frames; i++)
        {
            var hp = _preFilter.Process(ref _pre[ch], x[i]);
            clean[i] = x[i] - hp;
            x[i] = hp * gain[i];
        }

        var os = _buffer.Slice(0, 4 * frames);
        _os[ch].Up(x, os);
        var n = os.Length;
        switch (_kind)
        {
            case DriveKind.Overdrive:
                for (var i = 0; i < n; i++) os[i] = SampleMath.SoftClip(os[i]);
                break;
            case DriveKind.Distortion:
                for (var i = 0; i < n; i++)
                {
                    var v = os[i] * 1.5f;
                    os[i] = v > 0 ? SampleMath.SoftClip(v) : SampleMath.SoftClip(v * 1.25f) * 0.85f;
                }
                break;
            default:
                // Fuzz: the bias shifts with the envelope ("sag"), and the clip is hard and lopsided.
                for (var i = 0; i < n; i++)
                {
                    var v = os[i] * 2f;
                    _sag += 0.0005f * (MathF.Abs(v) - _sag);
                    v += 0.25f - 0.1f * MathF.Min(_sag, 2);
                    os[i] = Math.Clamp(v, -1f, 0.7f);
                }
                _sag = SampleMath.Flush(_sag);
                break;
        }
        _os[ch].Down(os, x);

        var keepClean = _kind == DriveKind.Overdrive ? 0.5f : 0f;
        float dcX = _dcX[ch], dcY = _dcY[ch];
        for (var i = 0; i < frames; i++)
        {
            // DC blocker (asymmetric curves produce DC), tone, clean blend.
            var v = x[i];
            dcY = v - dcX + _dcCoefficient * dcY;
            dcX = v;
            x[i] = _toneFilter.Process(ref _post[ch], dcY) + keepClean * clean[i] * gain[i] * 0.05f;
        }
        _dcX[ch] = dcX;
        _dcY[ch] = SampleMath.Flush(dcY);
    }
}
