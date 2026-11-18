using Fretbuzz.Dsp.Spectral;

namespace Fretbuzz.Analysis;

public readonly record struct Pitch(double Frequency, double Clarity, double Rms)
{
    public bool IsValid => Frequency > 0;
}

/// <summary>
/// Monophonic pitch detection with the McLeod Pitch Method (McLeod &amp; Wyvill, 2005): normalized square
/// difference function computed through FFT autocorrelation, first key maximum above k × the highest one
/// (avoids octave errors), parabolic interpolation of the lag. Allocation-free after construction.
/// </summary>
public sealed class PitchDetector
{
    private readonly int _window;
    private readonly FftDouble _fft;
    private readonly double[] _re, _im, _nsdf, _specRe, _specIm, _acRe, _acIm, _signal, _refineWindow, _refineSignal;

    /// <param name="window">Samples per analysis. 4096 at 48 kHz holds 2.5 periods of a 31 Hz low B (5-string bass).</param>
    /// <param name="refineWindow">Samples for <see cref="RefineFundamental"/>. 16384 at 48 kHz keeps the 2nd partial ≥ 4 bins away down to 25 Hz.</param>
    public PitchDetector(int window = 4096, double minFrequency = 25, double maxFrequency = 1500, int refineWindow = 16384)
    {
        _window = window;
        _fft = new FftDouble((int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(2 * window)));
        _re = new double[_fft.Size];
        _im = new double[_fft.Size];
        _nsdf = new double[window];
        _specRe = new double[_fft.Size];
        _specIm = new double[_fft.Size];
        _acRe = new double[_fft.Size];
        _acIm = new double[_fft.Size];
        _signal = new double[window];
        _refineWindow = new double[refineWindow];
        _refineSignal = new double[refineWindow];
        for (var i = 0; i < refineWindow; i++)
        {
            // 4-term Blackman-Harris: −92 dB sidelobes, so neighbouring partials don't pull the peak.
            var t = 2 * Math.PI * i / (refineWindow - 1);
            _refineWindow[i] = 0.35875 - 0.48829 * Math.Cos(t) + 0.14128 * Math.Cos(2 * t) - 0.01168 * Math.Cos(3 * t);
        }
        MinFrequency = minFrequency;
        MaxFrequency = maxFrequency;
    }

    public int Window => _window;
    public double MinFrequency { get; }
    public double MaxFrequency { get; }

    /// <summary>Key maxima at or above this fraction of the highest one are candidates; the first wins.</summary>
    public double KeyThreshold { get; init; } = 0.9;

    /// <summary>Below this RMS (linear) the input counts as silence. Default −60 dBFS.</summary>
    public double SilenceRms { get; init; } = 0.001;

    /// <summary>Results with a lower NSDF peak are not pitched (noise, chords, attacks).</summary>
    public double MinClarity { get; init; } = 0.8;

    /// <summary>
    /// Coarse pitch from the last <see cref="Window"/> samples. Strings are stiff, so their partials run
    /// sharp (inharmonicity) and this period-based estimate lands up to ~5 cents above the fundamental;
    /// use <see cref="RefineFundamental"/> for tuning accuracy.
    /// </summary>
    public Pitch Detect(ReadOnlySpan<float> samples, int sampleRate)
    {
        if (samples.Length < _window) throw new ArgumentException($"Need {_window} samples.", nameof(samples));
        var x = samples[^_window..];

        double energy = 0;
        for (var i = 0; i < _window; i++) energy += x[i] * (double)x[i];
        var rms = Math.Sqrt(energy / _window);
        if (rms < SilenceRms) return new Pitch(0, 0, rms);

        for (var i = 0; i < _window; i++) _signal[i] = x[i];
        Spectrum(_signal, _specRe, _specIm);
        Nsdf(_signal, _specRe, _specIm);
        var minTau = Math.Max(2, (int)(sampleRate / MaxFrequency));
        var maxTau = Math.Min(_window / 2, (int)Math.Ceiling(sampleRate / MinFrequency));
        var (period, clarity) = PickPeak(minTau, maxTau);
        return period > 0 && clarity >= MinClarity ? new Pitch(sampleRate / period, clarity, rms) : new Pitch(0, clarity, rms);
    }

    /// <summary>Samples needed by <see cref="RefineFundamental"/> (≈ 0.34 s at 48 kHz).</summary>
    public int RefineWindow => _refineWindow.Length;

    /// <summary>
    /// Measures the fundamental (first partial) precisely: the peak of the Blackman-Harris-windowed spectrum
    /// near <paramref name="coarse"/>, found by golden-section search on the DTFT. Assumes the pitch was stable
    /// over the last <see cref="RefineWindow"/> samples. Returns <paramref name="coarse"/> if the fundamental is
    /// missing (the peak lands far away).
    /// </summary>
    public double RefineFundamental(ReadOnlySpan<float> samples, int sampleRate, double coarse)
    {
        var n = _refineWindow.Length;
        if (samples.Length < n || coarse <= 0) return coarse;
        var x = samples[^n..];
        for (var i = 0; i < n; i++) _refineSignal[i] = x[i] * _refineWindow[i];

        // Search ±30 cents, but stay inside the main lobe (±4 bins for Blackman-Harris) so the peak is unimodal.
        var bin = (double)sampleRate / n;
        var span = Math.Min(coarse * (Math.Pow(2, 30 / 1200.0) - 1), 3 * bin);
        double lo = coarse - span, hi = coarse + span;
        const double phi = 0.6180339887498949;
        double c = hi - phi * (hi - lo), d = lo + phi * (hi - lo);
        double fc = Power(c, sampleRate), fd = Power(d, sampleRate);
        while (hi - lo > coarse * 1e-6) // ≈ 0.002 cents
        {
            if (fc > fd) { hi = d; d = c; fd = fc; c = hi - phi * (hi - lo); fc = Power(c, sampleRate); }
            else { lo = c; c = d; fc = fd; d = lo + phi * (hi - lo); fd = Power(d, sampleRate); }
        }
        var refined = 0.5 * (lo + hi);
        // A peak pinned to the edge of the search range means there was no fundamental to find.
        return Math.Abs(refined - coarse) > 0.95 * span ? coarse : refined;
    }

    /// <summary>|DTFT|² of the windowed refine buffer at frequency f (rotating-phasor recurrence).</summary>
    private double Power(double f, int sampleRate)
    {
        var w = 2 * Math.PI * f / sampleRate;
        double cr = Math.Cos(w), ci = -Math.Sin(w);
        double pr = 1, pi = 0, re = 0, im = 0;
        var x = _refineSignal;
        for (var i = 0; i < x.Length; i++)
        {
            re += x[i] * pr;
            im += x[i] * pi;
            var t = pr * cr - pi * ci;
            pi = pr * ci + pi * cr;
            pr = t;
            if ((i & 1023) == 1023) { var mag = Math.Sqrt(pr * pr + pi * pi); pr /= mag; pi /= mag; } // keep |phasor| = 1
        }
        return re * re + im * im;
    }

    /// <summary>FFT of the signal zero-padded to the FFT size.</summary>
    private void Spectrum(double[] signal, double[] re, double[] im)
    {
        Array.Clear(re);
        Array.Clear(im);
        Array.Copy(signal, re, _window);
        _fft.Transform(re, im);
    }

    /// <summary>NSDF n(τ) = 2 r(τ) / m(τ); r from |X|² (inverse FFT), m(τ) = Σ x[j]² + x[j+τ]² updated incrementally.</summary>
    private void Nsdf(double[] x, double[] specRe, double[] specIm)
    {
        for (var i = 0; i < _fft.Size; i++)
        {
            _acRe[i] = specRe[i] * specRe[i] + specIm[i] * specIm[i];
            _acIm[i] = 0;
        }
        _fft.Transform(_acRe, _acIm, inverse: true);
        double m = 0;
        for (var i = 0; i < _window; i++) m += 2 * x[i] * x[i];
        for (var tau = 0; tau < _window; tau++)
        {
            if (tau > 0) m -= x[tau - 1] * x[tau - 1] + x[_window - tau] * x[_window - tau];
            _nsdf[tau] = m > 1e-12 ? 2 * _acRe[tau] / m : 0;
        }
    }

    /// <summary>
    /// MPM peak picking. Key maxima are the highest points of positive regions after the first
    /// negative-going zero crossing; the first one ≥ k × the highest wins (avoids octave errors).
    /// Returns the parabolically interpolated lag and NSDF value, or (0, 0).
    /// </summary>
    private (double Period, double Clarity) PickPeak(int minTau, int maxTau)
    {
        Span<int> keys = stackalloc int[128];
        var keyCount = 0;
        var tau = 1;
        while (tau < maxTau && _nsdf[tau] > 0) tau++;
        var best = -1;
        var highest = 0.0;
        for (; tau < maxTau; tau++)
        {
            if (_nsdf[tau] > 0)
            {
                if (best < 0 || _nsdf[tau] > _nsdf[best]) best = tau;
            }
            else if (best >= 0)
            {
                if (best >= minTau && keyCount < keys.Length) { keys[keyCount++] = best; highest = Math.Max(highest, _nsdf[best]); }
                best = -1;
            }
        }
        if (best >= minTau && keyCount < keys.Length) { keys[keyCount++] = best; highest = Math.Max(highest, _nsdf[best]); }
        if (keyCount == 0) return (0, 0);

        var chosen = keys[0];
        var threshold = KeyThreshold * highest;
        for (var i = 0; i < keyCount; i++)
            if (_nsdf[keys[i]] >= threshold) { chosen = keys[i]; break; }

        double period = chosen, clarity = _nsdf[chosen];
        if (chosen > 0 && chosen < _window - 1)
        {
            double a = _nsdf[chosen - 1], b = _nsdf[chosen], c = _nsdf[chosen + 1];
            var denominator = a - 2 * b + c;
            if (Math.Abs(denominator) > 1e-12)
            {
                var delta = 0.5 * (a - c) / denominator;
                period = chosen + delta;
                clarity = b - 0.25 * (a - c) * delta;
            }
        }
        return (period, clarity);
    }
}
