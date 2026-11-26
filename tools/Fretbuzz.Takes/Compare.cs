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

    public static void Run(Take take, string? chain = null, string? outFolder = null)
    {
        var rate = take.Rate;
        var synth = PartSynth.Render(take.Track, take.From, take.To, rate);
        var audio = take.Audio;
        if (chain is not null)
        {
            // Both through the same chain, the real take scaled to the synth's level first (the synth is normalized).
            audio = Through.Run(chain, audio, rate);
            synth = Through.Run(chain, synth, rate);
            Console.WriteLine($"through {chain}");
        }
        if (outFolder is not null)
        {
            Directory.CreateDirectory(outFolder);
            var a = (int)take.SampleAt(take.From);
            var n = Math.Min(synth.Length, audio.Length - a);
            var suffix = chain is null ? "dry" : chain;
            Through.Write(Path.Combine(outFolder, $"real-{suffix}.wav"), audio.AsSpan(a, n).ToArray(), rate);
            Through.Write(Path.Combine(outFolder, $"synth-{suffix}.wav"), synth.AsSpan(0, n).ToArray(), rate);
        }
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
            if (Measure(audio, (int)take.SampleAt(n.Time), rate, Hz(pitch + take.TuningOffset / 100), length) is { } r) real.Add(r);
            if (Measure(synth, (int)Math.Round((n.Time - take.From) * rate), rate, Hz(pitch), length) is { } s) made.Add(s);
        }
        Gaps(take, audio, synth, rate);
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
        Row("envelope roughness 50-600 ms, dB sd", f => f.Roughness);
        Console.WriteLine($"  {"spectrum frame to frame, correlation",-42} real {Median(real, f => f.Steadiness),7:0.0000}   synth {Median(made, f => f.Steadiness),7:0.0000}");
        Row("pitch at 10-40 ms against 150-250 ms, cents", f => f.Glide);
        Console.WriteLine("Spectrum 50-500 ms, third octaves from 100 Hz, dB against the loudest band:");
        Console.WriteLine("  real  " + string.Join(" ", Enumerable.Range(0, BandCount).Select(b => $"{Median(real, f => f.Bands[b]),4:0}")));
        Console.WriteLine("  synth " + string.Join(" ", Enumerable.Range(0, BandCount).Select(b => $"{Median(made, f => f.Bands[b]),4:0}")));
    }

    private sealed record Features(double[][] Levels, double[] Cents, double AttackHighs, double Rise, double Hnr, double Wobble, double Floor, double Level, double Roughness, double Steadiness, double[] Bands, double Glide);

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
            20 * Math.Log10(Rms(x, onset + rate / 50, rate / 50) + 1e-9), Roughness(x, onset, rate, Math.Min(length, 0.6)),
            Steadiness(x, onset, rate, Math.Min(length, 0.5)), Profile(x, onset, rate, Math.Min(length, 0.5)),
            PitchAt(x, onset + rate / 100, rate * 3 / 100, rate, f0) - PitchAt(x, onset + rate * 15 / 100, rate / 10, rate, f0));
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

    /// <summary>The 2nd-4th partials' common peak near f0, in cents (finer than the fundamental alone).</summary>
    private static double PitchAt(float[] x, int start, int n, int rate, double f0)
    {
        double best = 0, at = 0;
        for (var c = -40.0; c <= 40; c += 0.5)
        {
            var hz = f0 * Math.Pow(2, c / 1200);
            var m = Magnitude(x, start, n, hz, rate) + Magnitude(x, start, n, 2 * hz, rate) + Magnitude(x, start, n, 3 * hz, rate);
            if (m > best) (best, at) = (m, c);
        }
        return at;
    }

    /// <summary>
    /// What sounds just before each picked note (all of them, chords too): 50 ms ending 8 ms before the attack. Its
    /// level against the note's, and its spectrum against the note's (third octaves, dB): ringing, noise, damping.
    /// </summary>
    private static void Gaps(Take take, float[] audio, float[] synth, int rate)
    {
        var rel = new List<(double Real, double Synth)>();
        var realGap = new double[BandCount];
        var synthGap = new double[BandCount];
        var realNote = new double[BandCount];
        var synthNote = new double[BandCount];
        double last = -1;
        foreach (var n in take.Track.Notes)
        {
            if (n.Has(Technique.Ignore) || n.Time < take.From + 0.2 || n.Time > take.To - 1 || n.Time - last < 0.08) { last = Math.Max(last, n.Time); continue; }
            last = n.Time;
            var a = (int)take.SampleAt(n.Time);
            var b = (int)Math.Round((n.Time - take.From) * rate);
            // The real attack may be off the chart by tens of ms: find its rise in ±60 ms.
            a = Rise(audio, a, rate);
            b = Rise(synth, b, rate);
            if (a < 0 || b < 0) continue;
            var gapA = Rms(audio, a - rate * 58 / 1000, rate / 20);
            var gapB = Rms(synth, b - rate * 58 / 1000, rate / 20);
            var noteA = Rms(audio, a + rate / 100, rate / 20);
            var noteB = Rms(synth, b + rate / 100, rate / 20);
            rel.Add((20 * Math.Log10(gapA / noteA + 1e-9), 20 * Math.Log10(gapB / noteB + 1e-9)));
            if (Environment.GetEnvironmentVariable("FRETBUZZ_GAPS") is not null)
                Console.WriteLine($"    {n.Time,7:0.00} s{n.String}f{n.Fret} {n.Techniques,-12} sus {n.Sustain:0.00}  real {rel[^1].Real,6:0.0}  synth {rel[^1].Synth,6:0.0}  (synth rise {(b / (double)rate + take.From - n.Time) * 1000:0} ms off)");
            void Add(double[] into, float[] x, int at) { var bands = Bands(x, at, rate); for (var i = 0; i < BandCount; i++) into[i] += Math.Pow(10, bands[i] / 10); }
            Add(realGap, audio, a - rate * 51 / 1000); Add(synthGap, synth, b - rate * 51 / 1000);
            Add(realNote, audio, a + rate / 100); Add(synthNote, synth, b + rate / 100);
        }
        if (rel.Count == 0) return;
        // How a note dies: picked notes followed by nothing on any string for 1.6 s, level (50 ms rms) against 10 ms.
        var curves = new List<(double[] Real, double[] Synth)>();
        double[] at = [0.1, 0.3, 0.6, 1.0, 1.5];
        var notes = take.Track.Notes;
        for (var i = 0; i < notes.Count; i++)
        {
            var n = notes[i];
            if (n.Has(Technique.Ignore) || n.Chord >= 0 || n.Techniques.HasFlag(Technique.PalmMute) || n.Techniques.HasFlag(Technique.Mute) || n.Time < take.From + 0.2 || n.Time > take.To - 2) continue;
            if (notes.Any(m => m.Time > n.Time + 1e-3 && m.Time < n.Time + 1.6) || notes.Any(m => m.Time < n.Time - 1e-3 && m.Time > n.Time - 0.1)) continue;
            int a = Rise(audio, (int)take.SampleAt(n.Time), rate), b = Rise(synth, (int)Math.Round((n.Time - take.From) * rate), rate);
            if (a < 0 || b < 0) continue;
            double ra = Rms(audio, a + rate / 100, rate / 20), rb = Rms(synth, b + rate / 100, rate / 20);
            curves.Add(([.. at.Select(t => 20 * Math.Log10(Rms(audio, a + (int)(t * rate), rate / 20) / ra + 1e-9))], [.. at.Select(t => 20 * Math.Log10(Rms(synth, b + (int)(t * rate), rate / 20) / rb + 1e-9))]));
        }
        if (curves.Count > 0)
        {
            double M(IEnumerable<double> v) { var o = v.OrderBy(d => d).ToArray(); return o[o.Length / 2]; }
            Console.WriteLine($"A note dying alone ({curves.Count}), dB against 10 ms, at " + string.Join(" ", at.Select(t => $"{t:0.0}s")));
            Console.WriteLine("  real  " + string.Join(" ", at.Select((_, k) => $"{M(curves.Select(c => c.Real[k])),5:0}")));
            Console.WriteLine("  synth " + string.Join(" ", at.Select((_, k) => $"{M(curves.Select(c => c.Synth[k])),5:0}")));
        }
        double Med(Func<(double Real, double Synth), double> f) { var v = rel.Select(f).OrderBy(d => d).ToArray(); return v[v.Length / 2]; }
        Console.WriteLine($"Before each of {rel.Count} attacks (50 ms ending 8 ms before), dB against the note: real {Med(r => r.Real):0.0}  synth {Med(r => r.Synth):0.0}");
        Console.WriteLine("  its spectrum against the notes', third octaves from 100 Hz (higher: more there between notes than in them)");
        Console.WriteLine("  real  " + string.Join(" ", Enumerable.Range(0, BandCount).Select(i => $"{10 * Math.Log10(realGap[i] / realNote[i]),4:0}")));
        Console.WriteLine("  synth " + string.Join(" ", Enumerable.Range(0, BandCount).Select(i => $"{10 * Math.Log10(synthGap[i] / synthNote[i]),4:0}")));
    }

    private static int Rise(float[] x, int near, int rate)
    {
        var frame = rate / 1000;
        int from = near - rate * 6 / 100, to = near + rate * 6 / 100;
        if (from < rate / 5 || to + rate >= x.Length) return -1;
        double best = 0;
        var at = -1;
        for (var p = from; p < to; p += frame)
        {
            var ratio = Rms(x, p, frame * 4) / (Rms(x, p - frame * 12, frame * 8) + 1e-7);
            if (ratio > best) (best, at) = (ratio, p);
        }
        return at;
    }

    private const int BandCount = 19; // 100 Hz .. 6.3 kHz

    /// <summary>The level's wobble around its own trend: 5 ms rms frames, in dB, a line taken out (sd).</summary>
    private static double Roughness(float[] x, int onset, int rate, double length)
    {
        var v = new List<double>();
        for (var t = 0.05; t + 0.005 <= length; t += 0.005) v.Add(20 * Math.Log10(Rms(x, onset + (int)(t * rate), rate / 200) + 1e-9));
        if (v.Count < 8) return double.NaN;
        double n = v.Count, sx = 0, sy = 0, sxx = 0, sxy = 0;
        for (var i = 0; i < v.Count; i++) { sx += i; sy += v[i]; sxx += i * i; sxy += i * v[i]; }
        var slope = (n * sxy - sx * sy) / (n * sxx - sx * sx);
        var icept = (sy - slope * sx) / n;
        return Math.Sqrt(v.Select((y, i) => Math.Pow(y - icept - slope * i, 2)).Average());
    }

    /// <summary>How alike successive 21 ms spectra are (third-octave dB, Pearson): 1 is a frozen timbre.</summary>
    private static double Steadiness(float[] x, int onset, int rate, double length)
    {
        double[]? previous = null;
        var c = new List<double>();
        for (var t = 0.05; t + 0.043 <= length; t += 0.021)
        {
            var b = Bands(x, onset + (int)(t * rate), rate);
            if (previous is not null) c.Add(Correlation(previous, b));
            previous = b;
        }
        return c.Count == 0 ? double.NaN : c.Average();
    }

    private static double[] Profile(float[] x, int onset, int rate, double length)
    {
        var sum = new double[BandCount];
        var frames = 0;
        for (var t = 0.05; t + 0.043 <= length; t += 0.021, frames++)
        {
            var b = Bands(x, onset + (int)(t * rate), rate);
            for (var i = 0; i < BandCount; i++) sum[i] += Math.Pow(10, b[i] / 10);
        }
        var db = sum.Select(e => 10 * Math.Log10(e / Math.Max(1, frames) + 1e-20)).ToArray();
        var top = db.Max();
        return [.. db.Select(d => d - top)];
    }

    /// <summary>Third-octave band levels (dB) of a 2048-sample Hann frame.</summary>
    private static double[] Bands(float[] x, int start, int rate)
    {
        const int n = 2048;
        var re = new double[n];
        var im = new double[n];
        for (var i = 0; i < n; i++) re[i] = x[start + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
        Fft(re, im);
        var bands = new double[BandCount];
        for (var k = 1; k < n / 2; k++)
        {
            var hz = k * (double)rate / n;
            var band = (int)Math.Floor(3 * Math.Log2(hz / 100) + 0.5);
            if (band >= 0 && band < BandCount) bands[band] += re[k] * re[k] + im[k] * im[k];
        }
        return [.. bands.Select(e => 10 * Math.Log10(e + 1e-20))];
    }

    private static void Fft(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var a = -2 * Math.PI / len;
            for (var i = 0; i < n; i += len)
                for (var k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(a * k), wi = Math.Sin(a * k);
                    double xr = re[i + k + len / 2] * wr - im[i + k + len / 2] * wi, xi = re[i + k + len / 2] * wi + im[i + k + len / 2] * wr;
                    re[i + k + len / 2] = re[i + k] - xr; im[i + k + len / 2] = im[i + k] - xi;
                    re[i + k] += xr; im[i + k] += xi;
                }
        }
    }

    private static double Correlation(double[] a, double[] b)
    {
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (var i = 0; i < a.Length; i++) { ab += (a[i] - ma) * (b[i] - mb); aa += (a[i] - ma) * (a[i] - ma); bb += (b[i] - mb) * (b[i] - mb); }
        return ab / Math.Sqrt(aa * bb + 1e-30);
    }

    private static double Median(List<Features> list, Func<Features, double> get)
    {
        var v = list.Select(get).Where(d => !double.IsNaN(d) && !double.IsInfinity(d)).OrderBy(d => d).ToArray();
        return v.Length == 0 ? double.NaN : v[v.Length / 2];
    }

    private static double Hz(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);
}
