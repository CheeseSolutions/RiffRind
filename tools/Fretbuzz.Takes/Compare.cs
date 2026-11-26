using Fretbuzz.Game.Playback;
using Fretbuzz.Songs;

/// <summary>
/// --compare &lt;take.json&gt;: the synthesized guitar (<see cref="PartSynth"/>) against a real DI take of the same chart,
/// note by note. For every plain single note that rings on its own: harmonic levels early, mid and late (how they
/// decay), how far the upper partials sit from exact multiples (inharmonicity), the attack's burst of highs, the
/// harmonics-to-noise ratio, pitch wobble and the floor before the note. Medians of each, real against synthesized.
/// </summary>
static class Compare
{
    private const int Harmonics = 12;
    private static readonly double[] Times = [0.02, 0.25, 0.6];

    public static void Run(Take take)
    {
        var rate = take.Rate;
        var synth = PartSynth.Render(take.Track, take.From, take.To, rate);
        var notes = take.Track.Notes;
        var real = new List<Features>();
        var made = new List<Features>();
        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            if (n.Chord >= 0 || n.Techniques != Technique.None || n.Bend is not null || n.Time < take.From || n.Time > take.To - 1) continue;
            var gap = double.MaxValue;
            for (var j = 0; j < notes.Count; j++)
                if (j != i && notes[j].Time > n.Time - 0.3 && notes[j].Time < n.Time + 1) gap = Math.Min(gap, notes[j].Time > n.Time ? notes[j].Time - n.Time : 0);
            if (gap < 0.7) continue; // rings on its own for at least 0.7 s
            var pitch = take.Track.Pitch(n) + take.Track.CentOffset / 100;
            var length = Math.Min(gap, 1.0);
            if (Measure(take.Audio, (int)take.SampleAt(n.Time), rate, Hz(pitch + take.TuningOffset / 100), length) is { } r) real.Add(r);
            if (Measure(synth, (int)Math.Round((n.Time - take.From) * rate), rate, Hz(pitch), length) is { } s) made.Add(s);
        }
        Console.WriteLine($"{take.Title}: {real.Count} real / {made.Count} synthesized single notes that ring alone");
        if (real.Count == 0 || made.Count == 0) return;
        Console.WriteLine("Harmonics, dB against the fundamental at 20 ms (median):");
        for (var t = 0; t < Times.Length; t++)
        {
            Console.WriteLine($"  {Times[t] * 1000,4:0} ms real  " + string.Join(" ", Enumerable.Range(0, Harmonics).Select(k => $"{Median(real, f => f.Levels[t][k]),4:0}")));
            Console.WriteLine($"  {Times[t] * 1000,4:0} ms synth " + string.Join(" ", Enumerable.Range(0, Harmonics).Select(k => $"{Median(made, f => f.Levels[t][k]),4:0}")));
        }
        var distance = Enumerable.Range(0, Times.Length).SelectMany(t => Enumerable.Range(1, Harmonics - 1)
            .Select(k => Math.Abs(Median(real, f => f.Levels[t][k]) - Median(made, f => f.Levels[t][k])))).Where(d => !double.IsNaN(d)).Average();
        Console.WriteLine($"  timbre distance: {distance:0.0} dB (mean over h2..h12 and the three times)");
        Console.WriteLine("Partials off exact multiples at 250 ms, cents (h2..h12):");
        Console.WriteLine("  real  " + string.Join(" ", Enumerable.Range(1, Harmonics - 1).Select(k => $"{Median(real, f => f.Cents[k]),4:0}")));
        Console.WriteLine("  synth " + string.Join(" ", Enumerable.Range(1, Harmonics - 1).Select(k => $"{Median(made, f => f.Cents[k]),4:0}")));
        void Row(string what, Func<Features, double> get) => Console.WriteLine($"  {what,-42} real {Median(real, get),7:0.0}   synth {Median(made, get),7:0.0}");
        Row("attack highs (first 5 ms vs 40-80 ms), dB", f => f.AttackHighs);
        Row("attack time (10 % to 90 %), ms", f => f.Rise);
        Row("harmonics-to-noise 100-300 ms, dB", f => f.Hnr);
        Row("pitch wobble 100-600 ms, cents rms", f => f.Wobble);
        Row("floor before the note, dBFS", f => f.Floor);
        Row("level 20 ms, dBFS", f => f.Level);
    }

    private sealed record Features(double[][] Levels, double[] Cents, double AttackHighs, double Rise, double Hnr, double Wobble, double Floor, double Level);

    private static Features? Measure(float[] x, int near, int rate, double f0, double length)
    {
        // The attack: where the level first passes 30 % of its peak within 60 ms of where it should be.
        var frame = rate / 500;
        int from = near - rate * 6 / 100, to = near + rate * 8 / 100;
        if (from < rate / 10 || to + (int)(length * rate) >= x.Length) return null;
        double peak = 0;
        for (var p = from; p < to; p += frame) peak = Math.Max(peak, Rms(x, p, frame));
        var onset = from;
        while (onset < to && Rms(x, onset, frame) < 0.3 * peak) onset += frame;
        if (peak < 1e-4) return null;
        // 10 % to 90 % of the attack's peak (1 ms frames).
        var ms = rate / 1000;
        double attackPeak = 0;
        for (var p = onset - 4 * ms; p < onset + 30 * ms; p += ms) attackPeak = Math.Max(attackPeak, Rms(x, p, ms));
        int a10 = onset - 4 * ms, a90;
        while (Rms(x, a10, ms) < 0.1 * attackPeak) a10 += ms;
        a90 = a10;
        while (Rms(x, a90, ms) < 0.9 * attackPeak) a90 += ms;

        var levels = new double[Times.Length][];
        var cents = new double[Harmonics];
        double reference = 0;
        for (var t = 0; t < Times.Length; t++)
        {
            levels[t] = new double[Harmonics];
            var start = onset + (int)(Times[t] * rate);
            var window = rate / 25;
            if (Times[t] + 0.04 > length) { Array.Fill(levels[t], double.NaN); continue; }
            for (var k = 1; k <= Harmonics; k++)
            {
                // The partial's peak near k·f0 (it may sit sharp: stiff strings).
                double best = 0, bestRatio = 1;
                for (var d = -0.01; d <= 0.03; d += 0.0005)
                {
                    var m = Magnitude(x, start, window, k * f0 * (1 + d), rate);
                    if (m > best) (best, bestRatio) = (m, 1 + d);
                }
                if (t == 0 && k == 1) reference = best;
                levels[t][k - 1] = 20 * Math.Log10(best / Math.Max(1e-12, reference) + 1e-12);
                if (t == 1) cents[k - 1] = 1200 * Math.Log2(bestRatio);
            }
        }
        // The burst of highs: the first difference's energy in the first 5 ms against 40-80 ms.
        var highs = 10 * Math.Log10(DiffEnergy(x, onset, rate * 5 / 1000) / Math.Max(1e-15, DiffEnergy(x, onset + rate * 40 / 1000, rate * 40 / 1000)));
        return new Features(levels, cents, highs, (a90 - a10) * 1000.0 / rate, Hnr(x, onset + rate / 10, rate / 5, rate, f0),
            Wobble(x, onset, rate, f0, Math.Min(length, 0.6)), 20 * Math.Log10(Rms(x, onset - rate * 8 / 100, rate * 5 / 100) + 1e-9),
            20 * Math.Log10(Rms(x, onset + rate / 50, rate / 50) + 1e-9));
    }

    private static double Rms(float[] x, int start, int n)
    {
        double s = 0;
        for (var i = 0; i < n; i++) s += x[start + i] * (double)x[start + i];
        return Math.Sqrt(s / n);
    }

    private static double DiffEnergy(float[] x, int start, int n)
    {
        double s = 0;
        for (var i = 0; i < n; i++) { double d = x[start + i] - x[start + i - 1]; s += d * d; }
        return s / n;
    }

    /// <summary>The Hann-windowed DFT magnitude at <paramref name="hz"/>.</summary>
    private static double Magnitude(float[] x, int start, int n, double hz, int rate)
    {
        double re = 0, im = 0, w = 2 * Math.PI * hz / rate;
        for (var i = 0; i < n; i++)
        {
            var win = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
            re += x[start + i] * win * Math.Cos(w * i);
            im += x[start + i] * win * Math.Sin(w * i);
        }
        return Math.Sqrt(re * re + im * im) * 2 / n;
    }

    /// <summary>Harmonics-to-noise ratio (normalized autocorrelation at the period).</summary>
    private static double Hnr(float[] x, int start, int n, int rate, double f0)
    {
        var period = rate / f0;
        double best = 0;
        for (var lag = (int)(period * 0.97); lag <= (int)(period * 1.03) + 1; lag++)
        {
            double xy = 0, xx = 0, yy = 0;
            for (var i = 0; i < n; i++) { xy += x[start + i] * (double)x[start + i + lag]; xx += x[start + i] * (double)x[start + i]; yy += x[start + i + lag] * (double)x[start + i + lag]; }
            best = Math.Max(best, xy / Math.Sqrt(xx * yy + 1e-30));
        }
        best = Math.Min(best, 0.999999);
        return 10 * Math.Log10(best / (1 - best));
    }

    /// <summary>The fundamental's wobble in cents rms over 30 ms frames, a straight line taken out (bends aren't in these notes).</summary>
    private static double Wobble(float[] x, int onset, int rate, double f0, double length)
    {
        var values = new List<double>();
        for (var t = 0.1; t + 0.03 <= length; t += 0.01)
        {
            var start = onset + (int)(t * rate);
            double best = 0, at = 0;
            for (var c = -40.0; c <= 40; c += 1)
            {
                var m = Magnitude(x, start, rate * 3 / 100 * 4, f0 * Math.Pow(2, c / 1200), rate);
                if (m > best) (best, at) = (m, c);
            }
            values.Add(at);
        }
        if (values.Count < 4) return double.NaN;
        // Least-squares line out.
        double n = values.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
        for (var i = 0; i < values.Count; i++) { sx += i; sy += values[i]; sxx += i * i; sxy += i * values[i]; }
        var slope = (n * sxy - sx * sy) / (n * sxx - sx * sx);
        var icept = (sy - slope * sx) / n;
        return Math.Sqrt(values.Select((v, i) => Math.Pow(v - icept - slope * i, 2)).Average());
    }

    private static double Median(List<Features> list, Func<Features, double> get)
    {
        var v = list.Select(get).Where(d => !double.IsNaN(d) && !double.IsInfinity(d)).OrderBy(d => d).ToArray();
        return v.Length == 0 ? double.NaN : v[v.Length / 2];
    }

    private static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);
}
