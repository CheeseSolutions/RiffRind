using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Dsp.Resampling;

/// <summary>
/// Reads a decoded song as interleaved stereo at another sample rate: mono is duplicated, extra channels are
/// dropped, and a 32-tap windowed-sinc filter (Blackman-Harris, 512 phases, linearly interpolated) changes the
/// rate. Equal rates pass straight through. Not thread-safe; allocates only in the constructor.
/// </summary>
public sealed class StereoResampler : IAudioSource
{
    private const int HalfTaps = 16, Taps = 2 * HalfTaps, Phases = 512;
    private readonly IAudioSource _source;
    private readonly double _step;             // input frames per output frame
    private readonly float[]? _table;          // [Phases + 1][Taps]
    private readonly float[] _raw;             // source frames, source channel layout
    private readonly float[] _buffer;          // stereo input window
    private int _count;                        // frames in _buffer
    private double _position;                  // in _buffer frames
    private bool _ended;

    public int OutputRate { get; }
    int IAudioSource.SampleRate => OutputRate;
    public int Channels => 2;
    public bool Passthrough => _table is null;

    public StereoResampler(IAudioSource source, int outputRate)
    {
        _source = source;
        OutputRate = outputRate;
        _step = (double)source.SampleRate / outputRate;
        _raw = new float[4096 * Math.Max(1, source.Channels)];
        _buffer = new float[2 * (4096 + 2 * Taps)];
        if (source.SampleRate == outputRate) return;
        // Cut off below the lower Nyquist frequency (anti-aliasing when going down).
        var cutoff = Math.Min(1.0, 1.0 / _step) * 0.94;
        _table = new float[(Phases + 1) * Taps];
        for (var p = 0; p <= Phases; p++)
        {
            var frac = (double)p / Phases;
            double sum = 0;
            for (var j = 0; j < Taps; j++)
            {
                var t = j - (HalfTaps - 1) - frac; // distance from the output point to tap j
                var x = Math.PI * cutoff * t;
                var sinc = Math.Abs(t) < 1e-9 ? 1.0 : Math.Sin(x) / x;
                var w = (t + HalfTaps) / (2.0 * HalfTaps); // 0..1 across the window
                var window = w is < 0 or > 1 ? 0 : 0.35875 - 0.48829 * Math.Cos(2 * Math.PI * w) + 0.14128 * Math.Cos(4 * Math.PI * w) - 0.01168 * Math.Cos(6 * Math.PI * w);
                _table[p * Taps + j] = (float)(sinc * window);
                sum += sinc * window;
            }
            for (var j = 0; j < Taps; j++) _table[p * Taps + j] /= (float)sum; // unity DC gain per phase
        }
        // Start with HalfTaps - 1 frames of silence before the first input frame.
        _count = HalfTaps - 1;
        _position = HalfTaps - 1;
    }

    /// <summary>Reads source frames as stereo into <paramref name="stereo"/>; returns frames (0 at the end).</summary>
    private int Pull(Span<float> stereo)
    {
        var channels = _source.Channels;
        var frames = Math.Min(stereo.Length / 2, _raw.Length / Math.Max(1, channels));
        var n = _source.Read(_raw.AsSpan(0, frames * channels));
        for (var i = 0; i < n; i++)
        {
            var l = _raw[i * channels];
            stereo[2 * i] = l;
            stereo[2 * i + 1] = channels > 1 ? _raw[i * channels + 1] : l;
        }
        return n;
    }

    /// <summary>Fills <paramref name="output"/> with stereo frames; returns frames written (fewer only at the end).</summary>
    public int Read(Span<float> output)
    {
        var want = output.Length / 2;
        if (_table is null)
        {
            var done = 0;
            while (done < want)
            {
                var n = Pull(output.Slice(2 * done, 2 * (want - done)));
                if (n == 0) break;
                done += n;
            }
            return done;
        }

        var written = 0;
        while (written < want && _position < _endPosition)
        {
            var i0 = (int)_position;
            if (i0 + HalfTaps >= _count)
            {
                if (!Refill()) break;
                continue;
            }
            var frac = _position - i0;
            var phase = frac * Phases;
            var p = (int)phase;
            var mix = (float)(phase - p);
            var a = p * Taps;
            var b = a + Taps;
            float l = 0, r = 0;
            var first = i0 - (HalfTaps - 1);
            for (var j = 0; j < Taps; j++)
            {
                var c = _table[a + j] + mix * (_table[b + j] - _table[a + j]);
                l += c * _buffer[2 * (first + j)];
                r += c * _buffer[2 * (first + j) + 1];
            }
            output[2 * written] = l;
            output[2 * written + 1] = r;
            written++;
            _position += _step;
        }
        return written;
    }

    /// <summary>Keeps the filter's history, appends source frames (or trailing silence once); false when done.</summary>
    private bool Refill()
    {
        var keepFrom = Math.Max(0, (int)_position - HalfTaps);
        var keep = _count - keepFrom;
        _buffer.AsSpan(2 * keepFrom, 2 * keep).CopyTo(_buffer);
        _count = keep;
        _position -= keepFrom;
        var space = _buffer.Length / 2 - _count;
        if (_ended) return false;
        var n = Pull(_buffer.AsSpan(2 * _count, 2 * space));
        if (n == 0)
        {
            // Flush the filter: HalfTaps frames of silence let the last input frames through.
            _ended = true;
            var pad = Math.Min(space, HalfTaps + 1);
            _buffer.AsSpan(2 * _count, 2 * pad).Clear();
            _count += pad;
            // Stop once the output reaches the last real frame.
            _endPosition = _count - pad;
            return true;
        }
        _count += n;
        return true;
    }

    private double _endPosition = double.MaxValue;

    /// <summary>True once every input frame has been turned into output.</summary>
    public bool Finished => _ended && _position >= _endPosition;
}
