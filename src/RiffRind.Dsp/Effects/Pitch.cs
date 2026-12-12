using RiffRind.Dsp.Primitives;

namespace RiffRind.Dsp.Effects;

/// <summary>
/// Pitch shifter (octaver, harmony, detune, "whammy"): a read head moves through a short delay line faster or slower
/// than it is written. When it runs out of line it jumps back by a stretch of the signal that repeats (the best match
/// among jumps of 15 to 30 ms, so a whole number of periods of a single note) and crossfades over 8 ms. The dry signal
/// isn't delayed; the shifted voice lags by 5 to 60 ms. Single notes come out clean, chords warble a little.
/// </summary>
internal sealed class PitchShifter : Effect
{
    public static readonly EffectInfo Type = new("pitch", "Pitch shifter", "Pitch",
    [
        new("shift", "Shift", -24, 24, 12, "st"),
        new("fine", "Detune", -50, 50, 0, "ct"),
        new("tone", "Tone", 1000, 16000, 8000, "Hz", ParamCurve.Log),
        new("mix", "Mix", 0, 100, 50, "%"),
    ]);
    private const int Shift = 0, Fine = 1, Tone = 2, Mix = 3;
    private const float WindowMs = 30, FadeMs = 8, MatchMs = 10, LineMs = 80, StartMs = 5;
    private const float MaxSpeed = 3; // a head's fastest move, in samples per sample (two octaves up)

    private readonly DelayLine[] _lines = new DelayLine[2];
    private readonly Svf.State[] _state = new Svf.State[2];
    private Svf _tone;
    private float _delay, _next, _fade; // the head's delay; while _fade > 0 the head it crossfades to
    private int _window, _fadeSamples, _match;

    public PitchShifter() : base(Type)
    {
        var size = DelayLine.SizeFor((int)(MaxSampleRate * LineMs / 1000));
        for (var c = 0; c < 2; c++) _lines[c].Init(AllocNative(size));
    }

    protected override void OnSampleRate()
    {
        for (var c = 0; c < 2; c++) _lines[c].Configure((int)(SampleRate * LineMs / 1000));
        _window = (int)(SampleRate * WindowMs / 1000);
        _fadeSamples = (int)(SampleRate * FadeMs / 1000);
        _match = (int)(SampleRate * MatchMs / 1000);
    }

    public override void Reset()
    {
        foreach (var l in _lines) l.Clear();
        Array.Clear(_state);
        _delay = SampleRate * StartMs / 1000;
        _fade = 0;
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        _tone.Lowpass(P(Tone).Advance(frames), 0.7f, SampleRate);
        var fadeStep = 1f / _fadeSamples;
        // The head must be able to keep moving at full speed while a crossfade lasts.
        var nearest = 2 + _fadeSamples * MaxSpeed;
        var farthest = nearest + _window;
        for (var i = 0; i < frames; i++)
        {
            var speed = MathF.Pow(2, (P(Shift).Next() + P(Fine).Next() * 0.01f) / 12) - 1;
            var mix = P(Mix).Next() * 0.01f;
            _lines[0].Write(left[i]);
            if (stereo) _lines[1].Write(right[i]);

            _delay -= speed;
            if (_fade > 0)
            {
                _next -= speed;
                _fade += fadeStep;
                if (_fade >= 1) { _delay = _next; _fade = 0; }
            }
            else if (speed > 0 && _delay < nearest)
            {
                Jump(1);
            }
            else if (speed < 0 && _delay > farthest)
            {
                Jump(-1);
            }

            var wet = _tone.Process(ref _state[0], Head(0));
            left[i] += mix * (wet - left[i]);
            if (!stereo) continue;
            wet = _tone.Process(ref _state[1], Head(1));
            right[i] += mix * (wet - right[i]);
        }
    }

    private float Head(int c) => _fade > 0
        ? (1 - _fade) * _lines[c].Read(_delay) + _fade * _lines[c].Read(_next)
        : _lines[c].Read(_delay);

    /// <summary>
    /// Starts the crossfade to a head half a window to a whole window further back (<paramref name="direction"/> 1) or
    /// forward (−1): the distance at which the signal before the head looks most like the signal before the new one.
    /// A coarse pass over every 4th distance and sample, then a fine one around the best.
    /// </summary>
    private void Jump(int direction)
    {
        ref var line = ref _lines[0];
        var at = (int)_delay;
        var best = _window * 3 / 4;
        var bestError = float.MaxValue;
        for (var jump = _window / 2; jump <= _window; jump += 4)
        {
            var error = Mismatch(ref line, at, at + direction * jump, 4);
            if (error < bestError) (best, bestError) = (jump, error);
        }
        var coarse = best;
        bestError = float.MaxValue;
        for (var jump = Math.Max(_window / 2, coarse - 4); jump <= Math.Min(_window, coarse + 4); jump++)
        {
            var error = Mismatch(ref line, at, at + direction * jump, 1);
            if (error < bestError) (best, bestError) = (jump, error);
        }
        _next = _delay + direction * best;
        _fade = 1e-6f;
    }

    private float Mismatch(ref DelayLine line, int a, int b, int step)
    {
        var sum = 0f;
        for (var j = 1; j <= _match; j += step)
        {
            var d = line.ReadInt(a + j) - line.ReadInt(b + j);
            sum += d * d;
        }
        return sum;
    }
}
