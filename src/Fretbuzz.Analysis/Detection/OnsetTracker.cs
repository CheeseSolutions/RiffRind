using System.Numerics;
using Fretbuzz.Dsp.Spectral;

namespace Fretbuzz.Analysis.Detection;

/// <summary>
/// Streaming log spectral flux onsets (S4). Frames of 23 ms every 5.8 ms; a peak counts when it beats the median of
/// ±8 frames by <see cref="Delta"/> (on a curve normalized by a slowly decaying running maximum). Reports onsets
/// 8 frames (~46 ms) after they happen.
/// </summary>
public sealed class OnsetTracker
{
    private const int Context = 8;
    private readonly int _frame, _hop, _fftSize, _firstBin;
    private readonly Fft<double> _fft;
    private readonly double[] _re, _im, _previous, _window;
    private readonly float[] _pending;
    private readonly double[] _flux = new double[2 * Context + 1], _sorted = new double[2 * Context + 1];
    private readonly long[] _fluxFrame = new long[2 * Context + 1];
    private readonly double _decay;
    private int _pendingCount, _fluxCount;
    private long _frames, _consumed;
    private double _max = 1e-6;

    public double Delta { get; init; } = 0.08;

    public OnsetTracker(int sampleRate)
    {
        Rate = sampleRate;
        _frame = (int)Math.Round(0.02322 * sampleRate);
        _hop = (int)Math.Round(0.005805 * sampleRate);
        _fftSize = (int)BitOperations.RoundUpToPowerOf2((uint)_frame);
        _fft = new Fft<double>(_fftSize);
        _re = new double[_fftSize];
        _im = new double[_fftSize];
        _previous = new double[_fftSize / 2];
        _window = new double[_frame];
        for (var i = 0; i < _frame; i++) _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (_frame - 1));
        _pending = new float[_frame];
        _firstBin = Math.Max(1, (int)Math.Round(86.0 / sampleRate * _fftSize));
        _decay = Math.Pow(0.5, _hop / (double)sampleRate / 20.0); // the running max halves in 20 s
    }

    public int Rate { get; }

    /// <summary>Feeds the next samples of the stream; onsets (stream sample indices) go to <paramref name="onsets"/>.</summary>
    public void Push(ReadOnlySpan<float> samples, Action<long> onsets)
    {
        while (samples.Length > 0)
        {
            var n = Math.Min(samples.Length, _frame - _pendingCount);
            samples[..n].CopyTo(_pending.AsSpan(_pendingCount));
            _pendingCount += n;
            samples = samples[n..];
            if (_pendingCount < _frame) break;
            Frame(onsets);
            // Slide by a hop.
            Array.Copy(_pending, _hop, _pending, 0, _frame - _hop);
            _pendingCount -= _hop;
            _consumed += _hop;
        }
    }

    private void Frame(Action<long> onsets)
    {
        Array.Clear(_im);
        Array.Clear(_re);
        for (var i = 0; i < _frame; i++) _re[i] = _pending[i] * _window[i];
        _fft.Forward(_re, _im);
        double flux = 0;
        for (var k = _firstBin; k < _fftSize / 2; k++)
        {
            var mag = Math.Log(1 + 100 * Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]));
            var d = mag - _previous[k];
            if (d > 0) flux += d;
            _previous[k] = mag;
        }
        _max = Math.Max(_max * _decay, flux);
        var value = flux / _max;
        // Shift the ±8 frame context; the middle frame is decided once 8 newer frames exist.
        if (_fluxCount == _flux.Length)
        {
            Array.Copy(_flux, 1, _flux, 0, _flux.Length - 1);
            Array.Copy(_fluxFrame, 1, _fluxFrame, 0, _fluxFrame.Length - 1);
            _fluxCount--;
        }
        _flux[_fluxCount] = value;
        _fluxFrame[_fluxCount] = _frames++;
        _fluxCount++;
        var mid = _fluxCount - 1 - Context;
        if (mid < 1) return;
        var f = _flux[mid];
        if (f < _flux[mid - 1] || f < _flux[mid + 1]) return;
        var from = Math.Max(0, mid - Context);
        var count = _fluxCount - from;
        _flux.AsSpan(from, count).CopyTo(_sorted);
        Array.Sort(_sorted, 0, count);
        if (f > _sorted[count / 2] + Delta) onsets(_fluxFrame[mid] * _hop + _frame / 2);
    }
}
