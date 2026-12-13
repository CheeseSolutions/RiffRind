using RiffRind.Dsp.Spectral;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

/// <summary>A charted note within the excerpt: when it starts and stops (seconds from the excerpt's start) and its pitch.</summary>
/// <param name="Stopped">It ends because another note is fretted on its string: from there on the dry string is silent at this pitch.</param>
readonly record struct ScoreNote(double Start, double End, double Hz, bool Stopped = false);

/// <summary>
/// What is measured of a guitar sound, with the chart telling where its notes are. Everything is read at the notes'
/// harmonics only, so other instruments in a mix count less, and everything is relative (no absolute level).
/// </summary>
sealed class Features
{
    public const int Bands = 22;          // third octaves from 80 Hz
    public const int Rates = 20;          // modulation rates, 0.5–14 Hz
    public const int Lags = 97;           // echo lags, 40 ms–1 s in steps of 10 ms
    public static double BandHz(int b) => 80 * Math.Pow(2, b / 3.0);
    public static double RateHz(int j) => 0.5 * Math.Pow(28, j / (Rates - 1.0));
    public static double LagSeconds(int i) => 0.04 + 0.01 * i;

    /// <summary>The level at the notes' harmonics per third octave, dB, its mean removed (NaN: no harmonic fell there).</summary>
    public double[] Envelope = new double[Bands];
    /// <summary>How fast notes fade (dB/s) and get duller (octaves of harmonic centroid per second), and how far the attack stands out (dB): medians over the longer notes.</summary>
    public double LevelSlope, CentroidSlope, Attack;
    /// <summary>
    /// Modulation over held notes per rate: of the whole note's level (dB), of single harmonics' levels (dB) and of the
    /// pitch (cents). NaN where no note is long enough.
    /// </summary>
    public double[] Am = new double[Rates], AmHarmonics = new double[Rates], Fm = new double[Rates];
    /// <summary>
    /// What is left of a note's fundamental this long after the note was stopped (another note fretted on its string),
    /// dB against its level just before, averaged over the stopped notes no other note's harmonic covers by then (NaN:
    /// none). A dry string is gone at once; a reverb or a delay keeps the pitch sounding.
    /// </summary>
    public double[] Echo = new double[Lags];
    /// <summary>
    /// A stopped note's fundamental this long after its attack (from 40 ms after it was stopped), dB against its
    /// level before the stop, averaged like <see cref="Echo"/>. A delay brings the note back at its time: a bump of
    /// tens of dB where a dry string is silent. (Under a note that still rings a repeat adds a fraction of a dB to
    /// the level, which is why only stopped notes are looked at.)
    /// </summary>
    public double[] Repeats = new double[Lags];
    /// <summary>How much new sound each frame brings (the spectrum's rise over 10 ms, compressed, 80 Hz to 5 kHz): peaks at attacks, and at a delay's repeats of them.</summary>
    public double[] Onsets = [];
    public int LongNotes, EchoNotes;

    private const int N = 2048, Hop = 240, Harmonics = 8;
    private const double FrameRate = (double)Render.Rate / Hop;

    public static List<ScoreNote> Score(GuitarPart track, double from, double to)
    {
        var cents = Math.Pow(2, track.CentOffset / 1200);
        var notes = new List<ScoreNote>();
        var all = track.Notes.Where(n => n.Time >= from && n.Time < to && n.String < track.Tuning.Length).OrderBy(n => n.Time).ToList();
        for (var i = 0; i < all.Count; i++)
        {
            var n = all[i];
            if (track.AttackPitch(n) is not { } pitch || n.Has(Technique.PalmMute)) continue;
            if (n.MaxBend > 0.3 || n.SlideTarget >= 0) continue; // their pitch moves: not for measuring a tone
            // It sounds until its sustain is over (without one it rings on, as the synthesized part does), or the next note on its string.
            var end = n.Time + (n.Sustain > 0 ? n.Sustain + 0.05 : n.Has(Technique.Staccato) ? 0.12 : 1.2);
            var next = all.Skip(i + 1).FirstOrDefault(m => m.String == n.String && m.Time > n.Time + 0.01);
            var stopped = next.Time > n.Time && next.Time <= end + 0.05 && track.Pitch(next) != track.Pitch(n);
            if (next.Time > n.Time) end = Math.Min(end, next.Time);
            notes.Add(new ScoreNote(n.Time - from, end - from, 440 * Math.Pow(2, (pitch - 69) / 12.0) * cents, stopped));
        }
        return notes;
    }

    /// <summary>
    /// Of a stereo signal: each side measured by itself and the two averaged. Not of their sum: a rotary speaker's or a
    /// chorus's two sides move against each other, and summed their modulation cancels.
    /// </summary>
    public static Features Of((float[] L, float[]? R) signal, IReadOnlyList<ScoreNote> notes)
    {
        var left = Of(signal.L, notes);
        if (signal.R is null) return left;
        var right = Of(signal.R, notes);
        static double Mean(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : 0.5 * (a + b);
        static double[] Means(double[] a, double[] b) => [.. a.Select((v, i) => Mean(v, b[i]))];
        return new Features
        {
            Envelope = Means(left.Envelope, right.Envelope),
            LevelSlope = Mean(left.LevelSlope, right.LevelSlope),
            CentroidSlope = Mean(left.CentroidSlope, right.CentroidSlope),
            Attack = Mean(left.Attack, right.Attack),
            Am = Means(left.Am, right.Am),
            AmHarmonics = Means(left.AmHarmonics, right.AmHarmonics),
            Fm = Means(left.Fm, right.Fm),
            Echo = Means(left.Echo, right.Echo),
            Repeats = Means(left.Repeats, right.Repeats),
            Onsets = Means(left.Onsets, right.Onsets),
            LongNotes = left.LongNotes,
            EchoNotes = left.EchoNotes,
        };
    }

    public static Features Of(float[] x, IReadOnlyList<ScoreNote> notes)
    {
        var f = new Features();
        var frames = Math.Max(0, (x.Length - N) / Hop + 1);
        // The spectrogram, complex: magnitudes for the levels, phases for the pitch.
        var re = new float[frames][];
        var im = new float[frames][];
        var window = new float[N];
        for (var i = 0; i < N; i++) window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / N);
        Parallel.For(0, frames, () => (new float[N], new float[N], new Fft<float>(N)), (t, _, buffers) =>
        {
            var (a, b, fft) = buffers;
            for (var i = 0; i < N; i++) { a[i] = x[t * Hop + i] * window[i]; b[i] = 0; }
            fft.Forward(a, b);
            re[t] = a[..(N / 2)];
            im[t] = b[..(N / 2)];
            return buffers;
        }, _ => { });
        const double binHz = (double)Render.Rate / N;
        f.Onsets = new double[frames];
        if (frames > 2)
        {
            int low = (int)(80 / binHz), high = (int)(5000 / binHz);
            var magnitude = new float[frames][];
            double typical = 0;
            for (var t = 0; t < frames; t++)
            {
                magnitude[t] = new float[high];
                for (var k = low; k < high; k++) typical += magnitude[t][k] = MathF.Sqrt(re[t][k] * re[t][k] + im[t][k] * im[t][k]);
            }
            typical = Math.Max(typical / (frames * (high - low)), 1e-12);
            for (var t = 2; t < frames; t++)
            {
                for (var k = low; k < high; k++)
                    f.Onsets[t] += Math.Max(0, Math.Log(1 + 10 * magnitude[t][k] / typical) - Math.Log(1 + 10 * magnitude[t - 2][k] / typical));
            }
        }
        // Frame t is centred at (t·Hop + N/2) samples.
        int FrameAt(double seconds) => (int)Math.Round((seconds * Render.Rate - N / 2) / Hop);

        var bandPower = new double[Bands];
        var levelSlopes = new List<double>();
        var centroidSlopes = new List<double>();
        var attacks = new List<double>();
        var am = new (double Sum, double Weight)[Rates];
        var amH = new (double Sum, double Weight)[Rates];
        var fm = new (double Sum, double Weight)[Rates];
        var echo = new (double Sum, int Count)[Lags];
        var repeats = new (double Sum, int Count)[Lags];
        var power = new double[Harmonics];

        foreach (var note in notes)
        {
            var harmonics = Math.Min(Harmonics, (int)(9000 / note.Hz));
            if (harmonics < 1 || note.Hz < 60) continue;
            int first = Math.Max(0, FrameAt(note.Start)), last = Math.Min(frames - 1, FrameAt(Math.Max(note.Start, note.End) + 1.05));
            var count = last - first + 1;
            if (count < 4) continue;
            // Each harmonic's level over time (the strongest bin within 40 cents), and its phase at the nearest bin.
            var level = new double[harmonics, count];
            var total = new double[count];
            var centroid = new double[count];
            for (var t = 0; t < count; t++)
            {
                double sum = 0, weighted = 0;
                for (var h = 0; h < harmonics; h++)
                {
                    var bin = (h + 1) * note.Hz / binHz;
                    int lo = Math.Max(1, (int)Math.Floor(bin * 0.977)), hi = Math.Min(N / 2 - 1, (int)Math.Ceiling(bin * 1.0234));
                    lo = Math.Min(lo, (int)Math.Round(bin) - 1);
                    hi = Math.Max(hi, (int)Math.Round(bin) + 1);
                    double best = 0;
                    for (var k = Math.Max(1, lo); k <= Math.Min(N / 2 - 1, hi); k++)
                    {
                        var p = (double)re[first + t][k] * re[first + t][k] + (double)im[first + t][k] * im[first + t][k];
                        if (p > best) best = p;
                    }
                    level[h, t] = best;
                    sum += best;
                    weighted += best * Math.Log2(h + 1);
                }
                total[t] = sum;
                centroid[t] = sum > 0 ? weighted / sum : 0;
            }
            var sounding = Math.Min(count, Math.Max(1, FrameAt(note.End) - first + 1));

            // 1. The envelope: every harmonic's power while the note sounds, into its band.
            for (var h = 0; h < harmonics; h++)
            {
                var band = (int)Math.Round(3 * Math.Log2((h + 1) * note.Hz / 80));
                if (band < 0 || band >= Bands) continue;
                double sum = 0;
                for (var t = Math.Min(4, sounding - 1); t < sounding; t++) sum += level[h, t];
                bandPower[band] += sum;
            }

            var seconds = note.End - note.Start;
            // 2. How the note fades and dulls: straight-line fits from 40 ms after the attack, over at most 0.8 s.
            if (seconds >= 0.3)
            {
                int a = (int)(0.04 * FrameRate) + (int)(N / 2.0 / Hop), b = Math.Min(sounding, a + (int)(0.8 * FrameRate));
                if (b - a >= 20)
                {
                    var db = new double[b - a];
                    var cen = new double[b - a];
                    for (var t = a; t < b; t++) { db[t - a] = Db(total[t]); cen[t - a] = centroid[t]; }
                    levelSlopes.Add(Slope(db) * FrameRate);
                    centroidSlopes.Add(Slope(cen) * FrameRate);
                    var peak = 0.0;
                    for (var t = 0; t < a; t++) peak = Math.Max(peak, total[t]);
                    attacks.Add(Db(peak) - Db(total[Math.Min(b - 1, a + (int)(0.1 * FrameRate))]));
                }
            }

            // 3. Modulation, on notes held for 0.6 s or more (up to 2.5 s of each).
            if (seconds >= 0.6)
            {
                int a = (int)(0.06 * FrameRate) + (int)(N / 2.0 / Hop), b = Math.Min(sounding, a + (int)(2.5 * FrameRate));
                var n = b - a;
                if (n >= (int)(0.5 * FrameRate))
                {
                    f.LongNotes++;
                    var series = new double[n];
                    for (var t = 0; t < n; t++) series[t] = Db(total[a + t]);
                    Accumulate(am, series, n / FrameRate);
                    for (var h = 0; h < Math.Min(harmonics, 5); h++)
                    {
                        for (var t = 0; t < n; t++) series[t] = Db(level[h, a + t]);
                        Accumulate(amH, series, n / FrameRate);
                    }
                    // Pitch: the phase advance of the first harmonics from frame to frame, against what their bins expect.
                    var pitch = new double[n];
                    double weightSum = 0;
                    for (var h = 0; h < Math.Min(harmonics, 4); h++)
                    {
                        var k = (int)Math.Round((h + 1) * note.Hz / binHz);
                        if (k < 1 || k >= N / 2) continue;
                        double w = 0;
                        for (var t = 0; t < n; t++) w += level[h, a + t];
                        var expected = 2 * Math.PI * k * Hop / N;
                        for (var t = 0; t < n; t++)
                        {
                            int now = first + a + t, before = now - 1;
                            var delta = Math.Atan2(im[now][k], re[now][k]) - Math.Atan2(im[before][k], re[before][k]) - expected;
                            delta -= 2 * Math.PI * Math.Round(delta / (2 * Math.PI));
                            var hz = (k + delta * N / (2 * Math.PI * Hop)) * binHz;
                            pitch[t] += w * 1200 * Math.Log2(Math.Max(hz, 1) / ((h + 1) * note.Hz));
                        }
                        weightSum += w;
                    }
                    if (weightSum > 0)
                    {
                        for (var t = 0; t < n; t++) pitch[t] /= weightSum;
                        Accumulate(fm, pitch, n / FrameRate);
                    }
                }
            }

            // 4. What is left of a stopped note: by the time since it stopped (reverb) and since its attack (a delay's repeats).
            if (note.Stopped)
            {
                // Narrow enough to tell the note from one a semitone away (34 periods long), which the spectrogram isn't.
                var length = (int)(34 * Render.Rate / note.Hz);
                var before = Narrow(x, note.Hz, (int)((note.End - 0.01) * Render.Rate) - length, length);
                if (before > 0)
                {
                    var counted = false;
                    for (var i = 0; i < Lags; i++)
                    {
                        var lag = LagSeconds(i);
                        if (lag * Render.Rate < length / 2 + 0.01 * Render.Rate) continue; // the window still sees the note itself
                        if (Covered(notes, note, lag)) break;
                        var now = Narrow(x, note.Hz, (int)((note.End + lag) * Render.Rate) - length / 2, length);
                        if (now < 0) break;
                        echo[i].Sum += Db(now) - Db(before);
                        echo[i].Count++;
                        counted = true;
                        // The same moment, by the time since the attack.
                        var since = (int)Math.Round((note.End + lag - note.Start - 0.04) / 0.01);
                        if (since < 0 || since >= Lags) continue;
                        repeats[since].Sum += Db(now) - Db(before);
                        repeats[since].Count++;
                    }
                    if (counted) f.EchoNotes++;
                }
            }
        }

        var totalPower = bandPower.Sum();
        double mean = 0;
        var used = 0;
        for (var b = 0; b < Bands; b++)
        {
            f.Envelope[b] = bandPower[b] > totalPower * 1e-7 ? Db(bandPower[b]) : double.NaN;
            if (!double.IsNaN(f.Envelope[b])) { mean += f.Envelope[b]; used++; }
        }
        for (var b = 0; b < Bands; b++) f.Envelope[b] -= mean / Math.Max(1, used);
        f.LevelSlope = Median(levelSlopes);
        f.CentroidSlope = Median(centroidSlopes);
        f.Attack = Median(attacks);
        for (var j = 0; j < Rates; j++)
        {
            f.Am[j] = am[j].Weight > 0 ? am[j].Sum / am[j].Weight : double.NaN;
            f.AmHarmonics[j] = amH[j].Weight > 0 ? amH[j].Sum / amH[j].Weight : double.NaN;
            f.Fm[j] = fm[j].Weight > 0 ? fm[j].Sum / fm[j].Weight : double.NaN;
        }
        for (var i = 0; i < Lags; i++)
        {
            f.Echo[i] = echo[i].Count >= 3 ? echo[i].Sum / echo[i].Count : double.NaN;
            // Every stopped note has its own length, so each lag has few: pooled with the lags 10 ms either side.
            double sum = 0;
            var n = 0;
            for (var k = Math.Max(0, i - 1); k <= Math.Min(Lags - 1, i + 1); k++) { sum += repeats[k].Sum; n += repeats[k].Count; }
            f.Repeats[i] = n >= 2 ? sum / n : double.NaN;
        }
        return f;
    }

    private static double Low3(double[,] level, int harmonics, int t)
    {
        double sum = 0;
        for (var h = 0; h < Math.Min(3, harmonics); h++) sum += level[h, t];
        return sum;
    }

    /// <summary>The power of the component at <paramref name="hz"/> in a Hann-windowed stretch (−1 when it isn't all inside the signal).</summary>
    private static double Narrow(float[] x, double hz, int start, int length)
    {
        if (start < 0 || start + length > x.Length) return -1;
        double c = 0, s = 0, w = 0;
        var step = 2 * Math.PI * hz / Render.Rate;
        var decimate = Math.Max(1, (int)(Render.Rate / (hz * 8))); // 8 samples per period are plenty
        for (var i = 0; i < length; i += decimate)
        {
            var hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / length);
            c += hann * x[start + i] * Math.Cos(step * i);
            s += hann * x[start + i] * Math.Sin(step * i);
            w += hann;
        }
        return (c * c + s * s) / (w * w);
    }

    /// <summary>Whether another note sounding within <paramref name="lag"/> after <paramref name="note"/>'s end has a harmonic within a semitone of its fundamental.</summary>
    private static bool Covered(IReadOnlyList<ScoreNote> notes, ScoreNote note, double lag)
    {
        foreach (var other in notes)
        {
            if (other.Start > note.End + lag + 0.1 || other.End + 0.6 < note.End || other.Equals(note)) continue;
            for (var j = 1; j <= 8; j++)
                if (Math.Abs(1200 * Math.Log2(j * other.Hz / note.Hz)) < 90) return true;
        }
        return false;
    }

    /// <summary>
    /// Adds a series' modulation depth per rate (the amplitude of a sinusoid of that rate, after removing the
    /// straight-line trend), weighted by its length; only rates the series holds 1.5 periods of.
    /// </summary>
    private static void Accumulate((double Sum, double Weight)[] into, double[] series, double seconds)
    {
        var n = series.Length;
        var slope = Slope(series);
        var mean = series.Average();
        for (var j = 0; j < Rates; j++)
        {
            var hz = RateHz(j);
            if (seconds * hz < 1.5) continue;
            double c = 0, s = 0, w = 0;
            for (var t = 0; t < n; t++)
            {
                var hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (t + 0.5) / n);
                var v = (series[t] - mean - slope * (t - (n - 1) / 2.0)) * hann;
                var phase = 2 * Math.PI * hz * t / FrameRate;
                c += v * Math.Cos(phase);
                s += v * Math.Sin(phase);
                w += hann;
            }
            into[j].Sum += seconds * 2 * Math.Sqrt(c * c + s * s) / w;
            into[j].Weight += seconds;
        }
    }

    private static double Db(double power) => 10 * Math.Log10(power + 1e-12);

    private static double Slope(double[] y)
    {
        var n = y.Length;
        double mx = (n - 1) / 2.0, my = y.Average(), sxy = 0, sxx = 0;
        for (var i = 0; i < n; i++) { sxy += (i - mx) * (y[i] - my); sxx += (i - mx) * (i - mx); }
        return sxx > 0 ? sxy / sxx : 0;
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return double.NaN;
        values.Sort();
        return values[values.Count / 2];
    }

    /// <summary>Root mean square difference of two curves where both have values; NaN when nowhere.</summary>
    /// <summary>
    /// How much of what the target's onsets have over the chain's is the chain's own onsets again, later: per lag, the
    /// correlation of (target − its best fit by the chain) with the chain delayed. A delay the chain lacks is a peak at
    /// its time; the song's rhythm is in both and mostly cancels.
    /// </summary>
    public static double[] EchoCorrelation(double[] target, double[] chain)
    {
        var n = Math.Min(target.Length, chain.Length);
        var result = new double[Lags];
        if (n < 400) return result;
        double mt = target.Take(n).Average(), mc = chain.Take(n).Average(), tc = 0, cc = 0;
        for (var i = 0; i < n; i++) { tc += (target[i] - mt) * (chain[i] - mc); cc += (chain[i] - mc) * (chain[i] - mc); }
        if (cc <= 0) return result;
        var fit = tc / cc;
        var rest = new double[n];
        double rr = 0;
        for (var i = 0; i < n; i++) { rest[i] = target[i] - mt - fit * (chain[i] - mc); rr += rest[i] * rest[i]; }
        for (var l = 0; l < Lags; l++)
        {
            var shift = (int)Math.Round(LagSeconds(l) * Render.Rate / Hop);
            double sum = 0;
            for (var i = shift; i < n; i++) sum += rest[i] * (chain[i - shift] - mc);
            result[l] = sum / Math.Sqrt(rr * cc + 1e-30);
        }
        return result;
    }

    public static double Distance(double[] a, double[] b, bool removeMean = false)
    {
        double sum = 0, mean = 0;
        var n = 0;
        for (var i = 0; i < a.Length; i++)
            if (!double.IsNaN(a[i]) && !double.IsNaN(b[i])) { mean += a[i] - b[i]; n++; }
        if (n == 0) return double.NaN;
        mean = removeMean ? mean / n : 0;
        for (var i = 0; i < a.Length; i++)
            if (!double.IsNaN(a[i]) && !double.IsNaN(b[i])) sum += (a[i] - b[i] - mean) * (a[i] - b[i] - mean);
        return Math.Sqrt(sum / n);
    }
}

/// <summary>How far a candidate's sound is from the target's, by group of features (all roughly in dB).</summary>
readonly record struct Loss(double Envelope, double Dynamics, double Modulation, double Echo, double Repeats)
{
    public double Total => Envelope + 1.5 * Dynamics + 2 * Modulation + 0.4 * Echo + 0.4 * Repeats;

    public static Loss Between(Features target, Features candidate)
    {
        static double Z(double v) => double.IsNaN(v) ? 0 : v;
        var dynamics = Z(Math.Abs(target.LevelSlope - candidate.LevelSlope) / 6) + Z(Math.Abs(target.CentroidSlope - candidate.CentroidSlope) / 0.4)
                       + Z(Math.Abs(target.Attack - candidate.Attack) / 4);
        var modulation = Z(Features.Distance(target.Am, candidate.Am)) + Z(Features.Distance(target.AmHarmonics, candidate.AmHarmonics))
                         + Z(Features.Distance(target.Fm, candidate.Fm)) / 4;
        return new Loss(Z(Features.Distance(target.Envelope, candidate.Envelope, removeMean: true)), dynamics, modulation, Z(Features.Distance(target.Echo, candidate.Echo)), Z(Features.Distance(target.Repeats, candidate.Repeats)));
    }

    public override string ToString() => $"{Total,5:0.00} (spectrum {Envelope:0.00} dB, dynamics {Dynamics:0.00}, modulation {Modulation:0.00}, tail {Echo:0.00} dB, repeats {Repeats:0.00} dB)";
}
