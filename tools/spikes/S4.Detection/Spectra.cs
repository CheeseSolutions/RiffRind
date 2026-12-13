using RiffRind.Dsp.Spectral;

namespace S4.Detection;

/// <summary>Magnitude spectra of short windows of a mono signal, and harmonic salience of MIDI pitches in them.</summary>
public sealed class Spectra
{
    public const int Window = 2048, Padded = 8192;
    private readonly float[] _x;
    private readonly int _rate;
    private readonly Fft<double> _fft = new(Padded);
    private readonly double[] _re = new double[Padded], _im = new double[Padded], _hann = new double[Window];

    public Spectra(float[] samples, int sampleRate)
    {
        _x = samples;
        _rate = sampleRate;
        for (var i = 0; i < Window; i++) _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Window - 1));
    }

    public int Rate => _rate;
    public float[] Samples => _x;
    public double BinHz => (double)_rate / Padded;

    /// <summary>Magnitudes (Padded/2 bins) of the Hann window starting at <paramref name="start"/> samples, truncated to <paramref name="length"/>.</summary>
    public double[] At(int start, int length = Window)
    {
        length = Math.Clamp(length, 256, Window);
        Array.Clear(_re);
        Array.Clear(_im);
        for (var i = 0; i < length; i++)
        {
            var j = start + i;
            var w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1));
            _re[i] = j >= 0 && j < _x.Length ? _x[j] * w : 0;
        }
        _fft.Forward(_re, _im);
        var m = new double[Padded / 2];
        for (var k = 0; k < m.Length; k++) m[k] = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
        return m;
    }

    /// <summary>
    /// Energy at <paramref name="midi"/>'s partials (strongest bin within ±50 cents, at least ±1 bin): for timing
    /// changes, not for telling pitches apart, so a short window's smear is fine.
    /// </summary>
    public double Energy(double[] m, double midi, double floor, ReadOnlySpan<int> others = default, int maxHarmonics = 10)
    {
        var f0 = Hz(midi);
        double sum = 0;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            var f = h * f0;
            if (f > 5000) break;
            var shared = false;
            foreach (var o in others)
            {
                if (o != (int)midi)
                {
                    for (var k = 1; k <= maxHarmonics && !shared; k++)
                        shared = Math.Abs(1200 * Math.Log2(f / (k * Hz(o)))) < 45;
                }
            }

            if (shared) continue;
            var c = f / BinHz;
            var lo = (int)Math.Min(c - 1, f * Math.Pow(2, -50 / 1200.0) / BinHz);
            var hi = (int)Math.Max(c + 1, f * Math.Pow(2, 50 / 1200.0) / BinHz);
            double peak = 0;
            for (var k = Math.Max(1, lo); k <= hi && k < m.Length; k++) peak = Math.Max(peak, m[k]);
            sum += Math.Log(1 + peak / floor) / Math.Sqrt(h);
        }
        return sum;
    }

    public static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12.0);

    /// <summary>The spectrum's noise floor: its median magnitude over 60 Hz–5 kHz.</summary>
    public double Floor(double[] m)
    {
        var lo = (int)(60 / BinHz);
        var hi = Math.Min(m.Length - 1, (int)(5000 / BinHz));
        var slice = m[lo..hi];
        Array.Sort(slice);
        return Math.Max(slice[slice.Length / 2], 1e-9);
    }

    /// <summary>
    /// Harmonic salience of <paramref name="midi"/>: the strongest bin near each partial (allowing for string
    /// inharmonicity), log-compressed against the floor, weighted toward the low partials.
    /// </summary>
    public double Salience(double[] m, double midi, double floor, int maxHarmonics = 12, ReadOnlySpan<int> others = default)
    {
        var f0 = Hz(midi);
        double sum = 0, weights = 0;
        // Score-informed: skip partials another expected note also has (unless that leaves fewer than two).
        Span<bool> shared = stackalloc bool[maxHarmonics + 1];
        var unique = 0;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            foreach (var o in others)
            {
                if (o == (int)midi) continue;
                var fo = Hz(o);
                for (var k = 1; k <= maxHarmonics && !shared[h]; k++)
                    if (Math.Abs(1200 * Math.Log2(h * f0 / (k * fo))) < 45) shared[h] = true;
            }
            if (!shared[h] && h * f0 <= 5000) unique++;
        }
        var skipShared = unique >= 2;
        for (var h = 1; h <= maxHarmonics; h++)
        {
            var f = h * f0 * Math.Sqrt(1 + 0.0001 * h * h);
            if (f > 5000) break;
            if (skipShared && shared[h]) continue;
            // The strongest true peak whose interpolated frequency is within ±50 cents of the partial: a semitone-off
            // pitch finds no peak where it needs one, however wide the window's main lobe is.
            var lo = (int)Math.Floor(f * Math.Pow(2, -50 / 1200.0) / BinHz) - 1;
            var hi = (int)Math.Ceiling(f * Math.Pow(2, 50 / 1200.0) / BinHz) + 1;
            double peak = 0;
            for (var k = Math.Max(2, lo); k <= hi && k < m.Length - 1; k++)
            {
                if (m[k] <= m[k - 1] || m[k] < m[k + 1] || m[k] <= peak) continue;
                // Parabolic interpolation on log magnitudes.
                double a0 = Math.Log(m[k - 1] + 1e-12), a1 = Math.Log(m[k] + 1e-12), a2 = Math.Log(m[k + 1] + 1e-12);
                var denom = a0 - 2 * a1 + a2;
                var offset = Math.Abs(denom) > 1e-12 ? 0.5 * (a0 - a2) / denom : 0;
                var freq = (k + offset) * BinHz;
                if (Math.Abs(1200 * Math.Log2(freq / f)) <= 50) peak = m[k];
            }
            var w = 1 / Math.Sqrt(h);
            sum += w * Math.Log(1 + peak / floor);
            weights += w;
        }
        return weights > 0 ? sum / weights : 0;
    }
}
