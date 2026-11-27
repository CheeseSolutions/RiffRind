using Fretbuzz.Audio.Sources;
namespace Fretbuzz.Dsp.Spectral;

/// <summary>
/// Plays stereo audio slower or faster without changing its pitch (practice mode): a phase vocoder with identity
/// phase locking (Laroche and Dolson): every spectral peak keeps turning at its own frequency, and the bins around
/// it keep their phase relation to it, so sustained notes and chords stay clean. Both channels share the peaks, which
/// keeps the stereo image. Output frame n is input time n × speed. Pull-based, for a feeder thread: it allocates
/// only when created.
/// </summary>
public sealed class TimeStretcher : IAudioSource
{
    /// <summary>The window: 85 ms at 48 kHz, long enough for a bass's low notes.</summary>
    public const int Size = 4096;
    private const int Hop = Size / 4, Bins = Size / 2 + 1;

    private readonly IAudioSource _source;
    private readonly double _speed;
    private readonly Fft<double> _fft = new(Size);
    private readonly double[] _window = new double[Size];
    private readonly double[][] _re = [new double[Size], new double[Size]], _im = [new double[Size], new double[Size]];
    private readonly double[][] _phase = [new double[Bins], new double[Bins]], _synth = [new double[Bins], new double[Bins]];
    private readonly double[] _magnitude = new double[Bins], _angle = new double[Bins];
    private readonly int[] _peakOf = new int[Bins];
    private readonly float[] _accumulator = new float[2 * Size];
    private readonly float[] _ready = new float[2 * Hop];
    private float[] _input = new float[2 * Size * 4];
    private long _inputStart;      // the input frame _input begins at
    private int _inputCount;       // frames in _input
    private bool _sourceEnded;
    private long _sourceFrames;    // frames read from the source so far (its length once it ended)
    private double _center;        // the input frame the next window is centred on
    private long _previousCenter;
    private bool _first = true;
    private int _readyAt = Hop;    // frames of _ready handed out
    private int _skip = Size / 2;  // the output starts half a window before input time 0
    private long _emitted;

    /// <param name="source">Stereo audio to stretch.</param>
    /// <param name="speed">0.25 to 2: below 1 is slower.</param>
    public TimeStretcher(IAudioSource source, double speed)
    {
        if (source.Channels != 2) throw new ArgumentException($"Stereo only ({source.Channels} channels).", nameof(source));
        _source = source;
        _speed = Math.Clamp(speed, 0.25, 2);
        for (var i = 0; i < Size; i++) _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size);
    }

    public double Speed => _speed;
    public int Channels => 2;
    public int SampleRate => _source.SampleRate;

    /// <summary>Reads up to <c>buffer.Length / 2</c> interleaved stereo frames; returns the frames read, 0 at the end.</summary>
    public int Read(Span<float> buffer)
    {
        var wanted = buffer.Length / 2;
        var done = 0;
        while (done < wanted)
        {
            if (_readyAt == Hop && !Next()) break;
            var n = Math.Min(wanted - done, Hop - _readyAt);
            if (_skip > 0)
            {
                n = Math.Min(n, _skip);
                _skip -= n;
                _readyAt += n;
                continue;
            }
            // Not past the end of the song as stretched.
            if (_sourceEnded)
            {
                var left = (long)Math.Ceiling(_sourceFrames / _speed) - _emitted;
                if (left <= 0) break;
                n = (int)Math.Min(n, left);
            }
            _ready.AsSpan(2 * _readyAt, 2 * n).CopyTo(buffer[(2 * done)..]);
            _readyAt += n;
            done += n;
            _emitted += n;
        }
        return done;
    }

    /// <summary>One more window: the next <see cref="Hop"/> output frames into <see cref="_ready"/>. False at the end.</summary>
    private bool Next()
    {
        var center = (long)Math.Round(_center);
        Fill(center + Size / 2);
        if (_sourceEnded && center - Size / 2 >= _sourceFrames) return false;

        // The window around the centre, zeros outside the source.
        for (var c = 0; c < 2; c++)
        {
            var re = _re[c];
            var im = _im[c];
            for (var i = 0; i < Size; i++)
            {
                var at = center - Size / 2 + i - _inputStart;
                re[i] = at >= 0 && at < _inputCount ? _input[2 * at + c] * _window[i] : 0;
                im[i] = 0;
            }
            _fft.Forward(re, im);
        }

        for (var k = 0; k < Bins; k++)
            _magnitude[k] = Math.Sqrt(_re[0][k] * _re[0][k] + _im[0][k] * _im[0][k]) + Math.Sqrt(_re[1][k] * _re[1][k] + _im[1][k] * _im[1][k]);
        FindPeaks();

        var hop = (double)(center - _previousCenter);
        for (var c = 0; c < 2; c++)
        {
            double[] re = _re[c], im = _im[c], phase = _phase[c], synth = _synth[c];
            for (var k = 0; k < Bins; k++) _angle[k] = Math.Atan2(im[k], re[k]);
            for (var k = 0; k < Bins; k++)
            {
                var p = _peakOf[k];
                double rotation = 0;
                if (!_first)
                {
                    // How far the peak's phase really moved over the analysis hop gives its frequency; that frequency
                    // carried over the synthesis hop gives its new phase.
                    var omega = 2 * Math.PI * p / Size;
                    var deviation = Wrap(_angle[p] - phase[p] - omega * hop);
                    var frequency = omega + (hop > 0 ? deviation / hop : 0);
                    rotation = synth[p] + frequency * Hop - _angle[p];
                }
                if (rotation != 0)
                {
                    double cos = Math.Cos(rotation), sin = Math.Sin(rotation);
                    var r = re[k] * cos - im[k] * sin;
                    im[k] = re[k] * sin + im[k] * cos;
                    re[k] = r;
                }
                // Kept until every bin of the peak's region is done: the peak's own values are read above.
                _magnitude[k] = _angle[k] + rotation;
            }
            for (var k = 0; k < Bins; k++)
            {
                phase[k] = _angle[k];
                synth[k] = Wrap(_magnitude[k]);
            }
            for (var k = 1; k < Size / 2; k++)
            {
                re[Size - k] = re[k];
                im[Size - k] = -im[k];
            }
            _fft.Inverse(re, im);
            // Hann windows squared, overlapped four times, add up to 1.5.
            for (var i = 0; i < Size; i++) _accumulator[2 * i + c] += (float)(re[i] * _window[i] / 1.5);
        }
        _first = false;
        _previousCenter = center;
        _center += Hop * _speed;

        // The first hop of the accumulator is final now.
        _accumulator.AsSpan(0, 2 * Hop).CopyTo(_ready);
        _accumulator.AsSpan(2 * Hop).CopyTo(_accumulator);
        _accumulator.AsSpan(2 * (Size - Hop)).Clear();
        _readyAt = 0;
        return true;
    }

    /// <summary>Every bin gets the peak it belongs to: the nearest local maximum, regions split halfway between peaks.</summary>
    private void FindPeaks()
    {
        var last = -1;
        for (var k = 0; k < Bins; k++)
        {
            var m = _magnitude[k];
            var peak = (k < 1 || m > _magnitude[k - 1]) && (k < 2 || m > _magnitude[k - 2])
                && (k + 1 >= Bins || m >= _magnitude[k + 1]) && (k + 2 >= Bins || m >= _magnitude[k + 2]);
            if (!peak) continue;
            var from = last < 0 ? 0 : (last + k) / 2 + 1;
            for (var i = last < 0 ? 0 : last + 1; i < from; i++) _peakOf[i] = last;
            for (var i = from; i <= k; i++) _peakOf[i] = k;
            last = k;
        }
        for (var i = last + 1; i < Bins; i++) _peakOf[i] = last < 0 ? i : last;
    }

    private static double Wrap(double phase) => phase - 2 * Math.PI * Math.Round(phase / (2 * Math.PI));

    /// <summary>Reads the source up to input frame <paramref name="end"/>, dropping what no window needs any more.</summary>
    private void Fill(long end)
    {
        var keepFrom = Math.Max(_inputStart, (long)Math.Round(_center) - Size / 2);
        var drop = (int)Math.Min(_inputCount, keepFrom - _inputStart);
        if (drop > 0)
        {
            _input.AsSpan(2 * drop, 2 * (_inputCount - drop)).CopyTo(_input);
            _inputStart += drop;
            _inputCount -= drop;
        }
        while (!_sourceEnded && _inputStart + _inputCount < end)
        {
            if (2 * (_inputCount + 1024) > _input.Length) Array.Resize(ref _input, _input.Length * 2);
            var n = _source.Read(_input.AsSpan(2 * _inputCount, 2 * 1024));
            if (n <= 0) { _sourceEnded = true; break; }
            _inputCount += n;
            _sourceFrames += n;
        }
    }
}
