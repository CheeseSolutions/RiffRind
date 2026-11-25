using Fretbuzz.Dsp.Spectral;
using Fretbuzz.Music;

namespace Fretbuzz.Analysis.Detection;

/// <summary>
/// Magnitude spectra of short Hann windows (zero-padded to <see cref="Padded"/>) and what verification reads from
/// them (S4): harmonic salience from true spectral peaks, partial energy for strike timing, the noise floor.
/// Reuses its buffers: one instance per thread, no allocation per call.
/// </summary>
public sealed class HarmonicSpectrum
{
    public const int Padded = 8192;
    private const double MaxPartialHz = 5000;
    private readonly int _rate;
    private readonly FftDouble _fft = new(Padded);
    private readonly double[] _re = new double[Padded], _im = new double[Padded];
    private readonly double[] _scratch = new double[Padded / 2];

    public HarmonicSpectrum(int sampleRate) => _rate = sampleRate;

    public int Rate => _rate;
    public double BinHz => (double)_rate / Padded;

    /// <summary>
    /// The magnitudes of <paramref name="samples"/> under a Hann window of their length into <paramref name="magnitudes"/>
    /// (<see cref="Padded"/>/2 bins). Samples outside the source are given as zeros by the caller.
    /// </summary>
    public void Transform(ReadOnlySpan<float> samples, Span<double> magnitudes)
    {
        var length = Math.Min(samples.Length, Padded);
        Array.Clear(_re);
        Array.Clear(_im);
        for (var i = 0; i < length; i++) _re[i] = samples[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1)));
        _fft.Transform(_re, _im);
        for (var k = 0; k < Padded / 2; k++) magnitudes[k] = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
    }

    /// <summary>The noise floor: the median magnitude over 60 Hz–5 kHz.</summary>
    public double Floor(ReadOnlySpan<double> m)
    {
        var lo = (int)(60 / BinHz);
        var hi = Math.Min(m.Length - 1, (int)(MaxPartialHz / BinHz));
        var n = hi - lo;
        var slice = _scratch.AsSpan(0, n);
        m[lo..hi].CopyTo(slice);
        slice.Sort();
        return Math.Max(slice[n / 2], 1e-9);
    }

    /// <summary>Whether partial <paramref name="h"/> of <paramref name="midi"/> lies within 45 cents of a partial of another expected note.</summary>
    private static bool Shared(double midi, int h, ReadOnlySpan<int> others, int maxHarmonics, double cents)
    {
        var f = h * Notes.Frequency(midi + cents / 100);
        foreach (var o in others)
        {
            if (o == (int)Math.Round(midi)) continue;
            var fo = Notes.Frequency(o + cents / 100);
            for (var k = 1; k <= maxHarmonics; k++)
                if (Math.Abs(1200 * Math.Log2(f / (k * fo))) < 45) return true;
        }
        return false;
    }

    /// <summary>
    /// Harmonic salience of <paramref name="midi"/>: for each partial, the strongest true peak whose interpolated
    /// frequency is within ±50 cents of it (a semitone-off pitch finds no peak where it needs one), log-compressed
    /// against <paramref name="floor"/> and weighted 1/√h. Partials another expected note (<paramref name="others"/>)
    /// shares are skipped, unless fewer than two would remain. <paramref name="cents"/>: the whole track's detuning from A440.
    /// </summary>
    public double Salience(ReadOnlySpan<double> m, double midi, double floor, ReadOnlySpan<int> others = default, int maxHarmonics = 12, double cents = 0)
    {
        var f0 = Notes.Frequency(midi + cents / 100);
        Span<bool> shared = stackalloc bool[maxHarmonics + 1];
        var unique = 0;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            shared[h] = Shared(midi, h, others, maxHarmonics, cents);
            if (!shared[h] && h * f0 <= MaxPartialHz) unique++;
        }
        var skipShared = unique >= 2;
        double sum = 0, weights = 0;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            var f = h * f0 * Math.Sqrt(1 + 0.0001 * h * h);
            if (f > MaxPartialHz) break;
            if (skipShared && shared[h]) continue;
            var lo = (int)Math.Floor(f * Math.Pow(2, -50 / 1200.0) / BinHz) - 1;
            var hi = (int)Math.Ceiling(f * Math.Pow(2, 50 / 1200.0) / BinHz) + 1;
            double peak = 0;
            for (var k = Math.Max(2, lo); k <= hi && k < m.Length - 1; k++)
            {
                if (m[k] <= m[k - 1] || m[k] < m[k + 1] || m[k] <= peak) continue;
                double a0 = Math.Log(m[k - 1] + 1e-12), a1 = Math.Log(m[k] + 1e-12), a2 = Math.Log(m[k + 1] + 1e-12);
                var denom = a0 - 2 * a1 + a2;
                var offset = Math.Abs(denom) > 1e-12 ? 0.5 * (a0 - a2) / denom : 0;
                if (Math.Abs(1200 * Math.Log2((k + offset) * BinHz / f)) <= 50) peak = m[k];
            }
            var w = 1 / Math.Sqrt(h);
            sum += w * Math.Log(1 + peak / floor);
            weights += w;
        }
        return weights > 0 ? sum / weights : 0;
    }

    /// <summary>The strongest true peak within ±50 cents of <paramref name="f"/> (0: none), as <see cref="Salience"/> finds it.</summary>
    public double PeakAt(ReadOnlySpan<double> m, double f)
    {
        var lo = (int)Math.Floor(f * Math.Pow(2, -50 / 1200.0) / BinHz) - 1;
        var hi = (int)Math.Ceiling(f * Math.Pow(2, 50 / 1200.0) / BinHz) + 1;
        double peak = 0;
        for (var k = Math.Max(2, lo); k <= hi && k < m.Length - 1; k++)
        {
            if (m[k] <= m[k - 1] || m[k] < m[k + 1] || m[k] <= peak) continue;
            double a0 = Math.Log(m[k - 1] + 1e-12), a1 = Math.Log(m[k] + 1e-12), a2 = Math.Log(m[k + 1] + 1e-12);
            var denom = a0 - 2 * a1 + a2;
            var offset = Math.Abs(denom) > 1e-12 ? 0.5 * (a0 - a2) / denom : 0;
            if (Math.Abs(1200 * Math.Log2((k + offset) * BinHz / f)) <= 50) peak = m[k];
        }
        return peak;
    }

    /// <summary>The strongest magnitude between 60 Hz and 5 kHz: what the loudest thing sounding has.</summary>
    public double Strongest(ReadOnlySpan<double> m)
    {
        var hi = Math.Min(m.Length - 1, (int)(MaxPartialHz / BinHz));
        double max = 1e-12;
        for (var k = (int)(60 / BinHz); k <= hi; k++) max = Math.Max(max, m[k]);
        return max;
    }

    /// <summary>
    /// How strong <paramref name="midi"/>'s first partials are: the mean of the first <paramref name="partials"/>
    /// (those under 5 kHz), log-compressed against <paramref name="floor"/> like <see cref="Salience"/>.
    /// </summary>
    public double Own(ReadOnlySpan<double> m, double midi, double floor, double cents = 0, int partials = 4)
    {
        var f0 = Notes.Frequency(midi + cents / 100);
        double sum = 0;
        var n = 0;
        for (var h = 1; h <= partials && h * f0 <= MaxPartialHz; h++, n++) sum += Math.Log(1 + PeakAt(m, h * f0) / floor);
        return n > 0 ? sum / n : 0;
    }

    /// <summary>
    /// How strong the partials of the note <paramref name="divisor"/> times lower than <paramref name="midi"/> are
    /// where <paramref name="midi"/> has none (the lower note's partials that are no multiple of the divisor), up to
    /// the frequency <see cref="Own"/> looks at. When this is as much as <see cref="Own"/>, the lower note sounds and
    /// <paramref name="midi"/> is only among its overtones.
    /// </summary>
    /// <param name="ringing">Notes known to sound besides: where one of them has a partial, that is no sign of the lower note.</param>
    public double Between(ReadOnlySpan<double> m, double midi, int divisor, double floor, double cents = 0, ReadOnlySpan<int> ringing = default, int partials = 4)
    {
        var f0 = Notes.Frequency(midi + cents / 100) / divisor;
        var lower = midi - 12 * Math.Log2(divisor);
        double sum = 0;
        var n = 0;
        for (var j = 1; j < partials * divisor && j * f0 <= MaxPartialHz; j++)
        {
            if (j % divisor == 0) continue;
            if (j * f0 < 60) continue;
            if (!ringing.IsEmpty && Shared(lower, j, ringing, 12, cents)) continue;
            sum += Math.Log(1 + PeakAt(m, j * f0) / floor);
            n++;
        }
        return n > 0 ? sum / n : 0;
    }

    /// <summary>
    /// How much stronger <paramref name="midi"/>'s partials that are no multiple of <paramref name="divisor"/> are than
    /// those that are (log-compressed like <see cref="Salience"/>, the first <paramref name="partials"/> under 5 kHz).
    /// Very negative: only every <paramref name="divisor"/>-th partial sounds, which is what a higher note sounds like
    /// (2: the octave above or the fifth below; 3: the fifth or twelfth above, the fourth below; 4: the fourth above).
    /// Partials an expected note of <paramref name="others"/> shares are left out. +∞ when either side has none.
    /// </summary>
    public double Unshared(ReadOnlySpan<double> m, double midi, int divisor, double floor, double cents = 0, ReadOnlySpan<int> others = default, int partials = 8)
    {
        var f0 = Notes.Frequency(midi + cents / 100);
        double sumOwn = 0, sumShared = 0;
        int nOwn = 0, nShared = 0;
        for (var h = 1; h <= partials && h * f0 <= MaxPartialHz; h++)
        {
            if (h * f0 < 60 || !others.IsEmpty && Shared(midi, h, others, 12, cents)) continue;
            var a = Math.Log(1 + PeakAt(m, h * f0) / floor);
            if (h % divisor == 0) { sumShared += a; nShared++; }
            else { sumOwn += a; nOwn++; }
        }
        return nOwn > 0 && nShared > 0 ? sumOwn / nOwn - sumShared / nShared : double.PositiveInfinity;
    }

    /// <summary>
    /// Energy at <paramref name="midi"/>'s unshared partials (strongest bin within ±50 cents, at least ±1 bin), for
    /// timing changes rather than telling pitches apart, so a short window's smear is fine.
    /// </summary>
    public double Energy(ReadOnlySpan<double> m, double midi, double floor, ReadOnlySpan<int> others = default, int maxHarmonics = 10, double cents = 0)
    {
        var f0 = Notes.Frequency(midi + cents / 100);
        double sum = 0;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            var f = h * f0;
            if (f > MaxPartialHz) break;
            if (Shared(midi, h, others, maxHarmonics, cents)) continue;
            var c = f / BinHz;
            var lo = (int)Math.Min(c - 1, f * Math.Pow(2, -50 / 1200.0) / BinHz);
            var hi = (int)Math.Max(c + 1, f * Math.Pow(2, 50 / 1200.0) / BinHz);
            double peak = 0;
            for (var k = Math.Max(1, lo); k <= hi && k < m.Length; k++) peak = Math.Max(peak, m[k]);
            sum += Math.Log(1 + peak / floor) / Math.Sqrt(h);
        }
        return sum;
    }
}
