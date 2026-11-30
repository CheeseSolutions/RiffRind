using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Sync;
using System.Numerics.Tensors;

namespace Fretbuzz.Songs.Alignment;

/// <summary>What <see cref="AudioAligner"/> found.</summary>
/// <param name="Map">Chart time → audio time, as a few sync points.</param>
/// <param name="Fit">
/// How much better the chart's notes fit the recording's than they fit silence, over the whole song (0: no better,
/// another song; a real match is around 0.5).
/// </param>
/// <param name="Contrast">
/// How much more the recording's notes start where the map puts the chart's than a little beside it (1: no more,
/// the timing is a guess; a real match is above about 1.5).
/// </param>
/// <param name="Semitones">
/// How far the recording sounds from the chart, in semitones (-1: a semitone lower, as when the band tuned down to
/// E♭ for it). The sync doesn't mind; the player's guitar does.
/// </param>
public sealed record AlignResult(SyncMap Map, double Fit, double Contrast, int Semitones)
{
    /// <summary>Below these the recording doesn't seem to play the chart: the map is a guess.</summary>
    public const double SureFit = 0.25, SureContrast = 1.25;

    public bool Found => Fit >= SureFit && Contrast >= SureContrast;
}

/// <summary>
/// Finds where a recording plays a chart's notes, for music the user adds to a chart that has none (a Guitar Pro tab
/// and the album's track). The recording may start earlier or later and drift in tempo, but has to play the same
/// arrangement in the same order.
/// <list type="number">
/// <item>Roughly: the chart's pitch classes over time against the recording's, by dynamic time warping at about 10
/// frames a second, at the chart's pitch and up to two semitones off it. Good to a tenth of a second or two.</item>
/// <item>Bar by bar: rock repeats every beat or half beat, so that the notes fit almost as well half a beat off.
/// Every bar takes an offset from the rough place within ±<see cref="Reach"/> s; the chain of offsets that hears
/// most of its notes starting without the tempo jumping wins.</item>
/// <item>Exactly: every onset looks for its notes starting within ±<see cref="FineReach"/> s of that.</item>
/// <item>The places become one sync point per bar by a robust local line, and bars that lie on a straight line
/// with their neighbours are dropped.</item>
/// </list>
/// Measured in docs/song-audio.md.
/// </summary>
public static class AudioAligner
{
    /// <summary>How far the rough place may be off (seconds each way).</summary>
    private const double Reach = 0.4;
    /// <summary>Sync points are dropped while the map stays within this many seconds of the per-bar result.</summary>
    private const double Tolerance = 0.008;
    /// <summary>What moving against the bar's offset from one onset to the next costs (squared, per second between them) in <see cref="Exact"/>.</summary>
    private const double Stiffness = 60;
    /// <summary>What a change of tempo from one bar to the next costs (squared, against notes found) in <see cref="ByBar"/>.</summary>
    private const float TempoPrice = 100;
    /// <summary>The rough map is smoothed by a line through this many seconds each way.</summary>
    private const double SmoothSeconds = 5;
    /// <summary>After <see cref="ByBar"/>, every onset looks this far each way.</summary>
    private const double FineReach = 0.08;
    /// <summary>
    /// A note's harmonics keep rising after its attack, and the attack itself is taken off as broadband: the onsets
    /// are heard this much after charts place them (measured, see docs/song-audio.md).
    /// </summary>
    private const double AttackLag = 0.022;

    /// <summary>Notes struck together: their pitch classes (for the rough match) and the semitones their harmonics sound at.</summary>
    private readonly record struct ChartOnset(double Time, float[] Classes, List<(int Note, float Weight)> Partials);

    /// <summary>The first harmonics of a note, as semitones above it, and how much each counts.</summary>
    private static readonly (int Semitones, float Weight)[] Harmonics = [(0, 1f), (12, 1f), (19, 0.7f), (24, 0.6f), (28, 0.4f)];

    public static AlignResult Align(Song song, ReadOnlySpan<float> mono, int sampleRate, Action<float>? progress = null, CancellationToken cancel = default)
    {
        var features = AudioFeatures.Compute(mono, sampleRate, p => progress?.Invoke(0.7f * p), cancel);
        return Align(song, features, p => progress?.Invoke(0.7f + 0.3f * p), cancel);
    }

    public static AlignResult Align(Song song, AudioFeatures audio, Action<float>? progress = null, CancellationToken cancel = default)
    {
        var onsets = Onsets(song);
        if (onsets.Count < 8 || audio.Frames < 100) return new AlignResult(SyncMap.Identity, 0, 0, 0);
        var end = Math.Max(song.Length, onsets[^1].Time + 1);

        var (rough, semitones, fit) = Rough(song, audio, end, p => progress?.Invoke(0.8f * p), cancel);
        if (semitones != 0)
            onsets = [.. onsets.Select(o => o with { Partials = [.. o.Partials.Select(p => (p.Note + semitones, p.Weight))] })];
        var bars = ByBar(song, onsets, rough, audio, end, cancel);
        var places = Exact(onsets, bars, audio, FineReach, cancel);
        progress?.Invoke(0.95f);
        var map = Simplify(PerBar(song, onsets, places, end));
        progress?.Invoke(1);
        return new AlignResult(map, fit, Contrast(onsets, map, audio), semitones);
    }

    // ---- The chart's side ----

    /// <summary>Every attack of every part, struck-together notes as one onset with the pitch classes that start there.</summary>
    private static List<ChartOnset> Onsets(Song song)
    {
        var notes = new List<(double Time, int Pitch, float Weight)>();
        foreach (var track in song.Parts.OfType<GuitarPart>())
        {
            // A note tied into (the one before it on its string says LinkNext) has no attack of its own.
            var tied = new bool[track.StringCount];
            foreach (var n in track.Notes)
            {
                if (n.String < 0 || n.String >= track.StringCount) continue;
                var into = tied[n.String];
                tied[n.String] = n.Has(Technique.LinkNext);
                if (into || n.Has(Technique.Mute)) continue;
                notes.Add((n.Time, track.Pitch(n), n.Has(Technique.HammerOn) || n.Has(Technique.PullOff) || n.Has(Technique.Ghost) ? 0.5f : 1));
            }
        }
        notes.Sort((a, b) => a.Time.CompareTo(b.Time));
        var result = new List<ChartOnset>();
        foreach (var (time, pitch, weight) in notes)
        {
            if (result.Count == 0 || time - result[^1].Time > 0.015) result.Add(new ChartOnset(time, new float[12], []));
            Add(result[^1].Classes, pitch, weight);
            foreach (var (above, harmonic) in Harmonics)
            {
                var note = pitch + above;
                var partials = result[^1].Partials;
                var at = partials.FindIndex(p => p.Note == note);
                if (at >= 0) partials[at] = (note, Math.Max(partials[at].Weight, weight * harmonic));
                else partials.Add((note, weight * harmonic));
            }
        }
        foreach (var o in result)
        {
            Normalize(o.Classes);
            // Unit length, so that a full chord doesn't outweigh a single note.
            var sum = 0f;
            foreach (var p in o.Partials) sum += p.Weight * p.Weight;
            var scale = 1 / MathF.Sqrt(Math.Max(sum, 1e-9f));
            for (var i = 0; i < o.Partials.Count; i++) o.Partials[i] = (o.Partials[i].Note, o.Partials[i].Weight * scale);
        }
        return result;
    }

    /// <summary>A note's pitch class, and the classes of its third and fifth harmonics more weakly.</summary>
    private static void Add(float[] classes, int pitch, float weight)
    {
        var c = ((pitch % 12) + 12) % 12;
        classes[c] += weight;
        classes[(c + 7) % 12] += 0.4f * weight;
        classes[(c + 4) % 12] += 0.15f * weight;
    }

    private static void Sharpen(Span<float> v)
    {
        TensorPrimitives.Subtract(v, TensorPrimitives.Average<float>(v), v);
        TensorPrimitives.Max(v, 0f, v);
    }

    private static void Normalize(Span<float> v)
    {
        var norm = TensorPrimitives.Norm<float>(v);
        if (norm < 1e-6f)
        {
            v.Fill(1 / MathF.Sqrt(v.Length)); // silence: equally unlike every chord
            return;
        }
        TensorPrimitives.Divide(v, norm, v);
    }

    // ---- Roughly: dynamic time warping over chroma ----

    /// <summary>Chart time → audio time, to within a few tenths of a second: the function's samples every <c>step</c> chart seconds.</summary>
    private sealed record RoughMap(double Step, double[] Audio)
    {
        /// <summary>Sample i is the middle of chart frame i.</summary>
        public double At(double chart)
        {
            var x = chart / Step - 0.5;
            var i = Math.Clamp((int)Math.Floor(x), 0, Audio.Length - 2);
            return Audio[i] + (x - i) * (Audio[i + 1] - Audio[i]); // beyond the ends: straight on
        }
    }

    /// <summary>The semitones a recording is tried at against the chart, the likeliest first.</summary>
    private static readonly int[] Transpositions = [0, -1, 1, -2, 2];

    private static (RoughMap Map, int Semitones, double Fit) Rough(Song song, AudioFeatures audio, double end, Action<float> progress, CancellationToken cancel)
    {
        // Frames long enough that the table stays small: 0.1 s for a five minute song, longer for long ones.
        var step = 0.1;
        while (end / step * (audio.Duration / step) * 1.8 > 24e6) step *= 1.5;
        var n = Math.Max(2, (int)Math.Ceiling(end / step));
        var chart = ChartChroma(song, n, step);

        // The recording, with quiet added before and after: a chart that starts before the music or outlasts it
        // (a count-in, a fade-out) matches quiet instead of being squeezed.
        var pad = (int)(0.4 * n);
        var per = step / AudioFeatures.Hop;
        var body = Math.Max(1, (int)(audio.Frames / per));
        var m = body + 2 * pad;
        var sound = new float[m * 12];
        for (var j = 0; j < m; j++)
        {
            var frame = sound.AsSpan(j * 12, 12);
            var k = j - pad;
            if (k >= 0 && k < body)
            {
                int from = (int)(k * per), to = Math.Min(audio.Frames, (int)((k + 1) * per));
                for (var f = from; f < to; f++)
                    for (var c = 0; c < 12; c++) frame[c] += audio.Chroma[f * 12 + c];
                // Chroma is a compressed level: a near-silent frame has a small sum.
                var sum = TensorPrimitives.Sum<float>(frame);
                if (sum < 0.5f * 12 * (to - from) * 0.1f) frame.Clear();
                // Drums and noise raise every class alike: only what stands out of the frame's average is pitch.
                else Sharpen(frame);
            }
            Normalize(frame);
        }

        // The recording may be a semitone or two off the chart (tuned down, a tape played faster): the pitch that
        // matches best wins, and another one than the chart's has to be clearly better.
        var total = new float[n * m];
        var came = new byte[n * m];
        double[]? at = null;
        var semitones = 0;
        var least = double.PositiveInfinity;
        // What matching nothing costs: every chart frame against quiet. A real match is well below it, and ends the search.
        double nothing = 0;
        for (var i = 0; i < n; i++)
        {
            var sum = 0f;
            for (var c = 0; c < 12; c++) sum += chart[i * 12 + c];
            nothing += 1 - sum / MathF.Sqrt(12);
        }
        nothing /= n;
        for (var t = 0; t < Transpositions.Length && least > 0.75 * nothing; t++)
        {
            var (cost, path) = Warp(chart, n, sound, m, Transpositions[t], total, came, cancel);
            progress((t + 1f) / Transpositions.Length);
            if (cost >= least * (t == 0 ? 1 : 0.93)) continue;
            least = cost;
            at = path;
            semitones = Transpositions[t];
        }
        // Tempo is smooth; the path's steps aren't. A line through the path's five seconds each way, at every frame.
        var smooth = new double[n];
        var half = (int)Math.Round(SmoothSeconds / step);
        for (var i = 0; i < n; i++)
        {
            int from = Math.Max(0, i - half), to = Math.Min(n - 1, i + half);
            double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (var k = from; k <= to; k++)
            {
                var u = Math.Abs(k - i) / (half + 1.0);
                var w = (1 - u * u * u) * (1 - u * u * u) * (1 - u * u * u);
                double x = k - i, y = at![k] - k;
                sw += w; sx += w * x; sy += w * y; sxx += w * x * x; sxy += w * x * y;
            }
            var det = sw * sxx - sx * sx;
            var offset = Math.Abs(det) < 1e-9 ? sy / sw : (sy - (sw * sxy - sx * sy) / det * sx) / sw;
            smooth[i] = (i + offset - pad + 0.5) * step;
        }
        return (new RoughMap(step, smooth), semitones, nothing > 1e-9 ? Math.Max(0, 1 - least / nothing) : 0);
    }

    /// <summary>
    /// The cheapest way through the table of chart frames against recording frames, the recording
    /// <paramref name="semitones"/> higher than the chart: its cost per chart frame, and the recording frame of
    /// every chart frame. Steps (1,1), (2,1), (1,2): the tempo stays between half and double.
    /// </summary>
    private static (double Cost, double[] Path) Warp(float[] chart, int n, float[] sound, int m, int semitones, float[] total, byte[] came, CancellationToken cancel)
    {
        var turn = ((semitones % 12) + 12) % 12;
        float Cost(int i, int j)
        {
            var dot = 0f;
            for (var c = 0; c < 12; c++) dot += chart[i * 12 + c] * sound[j * 12 + (c + turn) % 12];
            return 1 - dot;
        }
        for (var i = 0; i < n; i++)
        {
            if ((i & 63) == 0) cancel.ThrowIfCancellationRequested();
            for (var j = 0; j < m; j++)
            {
                var cost = Cost(i, j);
                if (i == 0) { total[j] = cost; came[j] = 0; continue; } // the chart may start anywhere in the recording
                float best = float.PositiveInfinity;
                byte step = 0;
                if (j >= 1 && total[(i - 1) * m + j - 1] < best) { best = total[(i - 1) * m + j - 1]; step = 1; }
                if (j >= 1 && i >= 2)
                {
                    var via = total[(i - 2) * m + j - 1] + Cost(i - 1, j);
                    if (via < best) { best = via; step = 2; }
                }
                if (j >= 2)
                {
                    var via = total[(i - 1) * m + j - 2] + Cost(i, j - 1);
                    if (via < best) { best = via; step = 3; }
                }
                total[i * m + j] = cost + best;
                came[i * m + j] = step;
            }
        }
        var last = 0;
        for (var j = 1; j < m; j++)
            if (total[(n - 1) * m + j] < total[(n - 1) * m + last]) last = j;

        var at = new double[n];
        for (int i = n - 1, j = last; i >= 0;)
        {
            at[i] = j;
            switch (came[i * m + j])
            {
                case 1: i--; j--; break;
                case 2: at[i - 1] = j - 0.5; i -= 2; j--; break;
                case 3: i--; j -= 2; break;
                default: // the first row, or a dead end: straight back
                    for (var k = i - 1; k >= 0; k--) at[k] = at[k + 1] - 1;
                    i = -1;
                    break;
            }
        }
        return (total[(n - 1) * m + last] / n, at);
    }

    /// <summary>The chart's pitch classes per frame: each note rings for its sustain, or dies away over a second.</summary>
    private static float[] ChartChroma(Song song, int frames, double step)
    {
        var chroma = new float[frames * 12];
        var one = new float[12];
        foreach (var track in song.Parts.OfType<GuitarPart>())
            foreach (var n in track.Notes)
            {
                if (n.Has(Technique.Mute) || n.String < 0 || n.String >= track.StringCount) continue;
                Array.Clear(one);
                Add(one, track.Pitch(n), 1);
                var rings = Math.Max(n.Sustain, 0.3);
                int from = Math.Max(0, (int)(n.Time / step)), to = Math.Min(frames - 1, (int)((n.Time + rings) / step));
                for (var f = from; f <= to; f++)
                {
                    var decay = (float)Math.Exp(-(f * step - n.Time) / 1.5);
                    for (var c = 0; c < 12; c++) chroma[f * 12 + c] += one[c] * Math.Min(1, decay);
                }
            }
        for (var f = 0; f < frames; f++) Normalize(chroma.AsSpan(f * 12, 12));
        return chroma;
    }

    // ---- Bar by bar: which beat is which ----

    /// <summary>
    /// The rough map corrected bar by bar. Rock repeats itself every beat or half beat, so notes start where the
    /// chart says almost as well half a beat off: what tells the right place is that the tempo doesn't jump. Every
    /// bar takes one offset from the rough map within ±<see cref="Reach"/>; a chain of offsets scores what its bars'
    /// onsets hear, less the square of every change of tempo from bar to bar.
    /// </summary>
    private static Func<double, double> ByBar(Song song, List<ChartOnset> onsets, RoughMap rough, AudioFeatures audio, double end, CancellationToken cancel)
    {
        // Cells: the bars between the first and the last onset, long ones halved until none is over two seconds.
        var edges = new List<double> { onsets[0].Time - 0.01 };
        foreach (var b in song.Beats)
            if (b.IsDownbeat && b.Time > edges[^1] + 0.2 && b.Time < onsets[^1].Time) edges.Add(b.Time);
        edges.Add(onsets[^1].Time + 0.01);
        for (var i = 0; i + 1 < edges.Count; i++)
            while (edges[i + 1] - edges[i] > 2) edges.Insert(i + 1, (edges[i] + edges[i + 1]) / 2);
        var cells = edges.Count - 1;
        if (cells < 3) return rough.At;

        var reach = (int)Math.Round(Reach / AudioFeatures.Hop);
        var states = 2 * reach + 1;
        // What every cell hears at every offset.
        var heard = new float[cells * states];
        var cell = 0;
        foreach (var o in onsets)
        {
            while (cell + 1 < cells && o.Time >= edges[cell + 1]) cell++;
            var frame = (int)Math.Round(rough.At(o.Time) / AudioFeatures.Hop);
            for (var st = 0; st < states; st++)
            {
                var f = frame + st - reach;
                if (f >= 0 && f < audio.Frames) heard[cell * states + st] += Rise(audio, o, f);
            }
        }

        // score[previous offset, offset] of the best chain ending in them.
        var score = new float[states * states];
        var next = new float[states * states];
        var came = new byte[cells * states * states];
        const float price = TempoPrice;
        for (var a = 0; a < states; a++)
            for (var b = 0; b < states; b++) score[a * states + b] = heard[a] + heard[states + b];
        for (var k = 2; k < cells; k++)
        {
            cancel.ThrowIfCancellationRequested();
            // Offsets in frames; tempo against the rough map's = change of offset over the distance between cell middles.
            double before = (edges[k] - edges[k - 2]) / 2 / AudioFeatures.Hop, now = (edges[k + 1] - edges[k - 1]) / 2 / AudioFeatures.Hop;
            // The tempo stays within a fifth of the rough map's.
            int widestBefore = Math.Max(1, (int)(0.2 * before)), widest = Math.Max(1, (int)(0.2 * now));
            for (var b = 0; b < states; b++)
                for (var c = Math.Max(0, b - widest); c <= Math.Min(states - 1, b + widest); c++)
                {
                    var best = float.NegativeInfinity;
                    var from = 0;
                    var tempo = (c - b) / now;
                    for (var a = Math.Max(0, b - widestBefore); a <= Math.Min(states - 1, b + widestBefore); a++)
                    {
                        var change = tempo - (b - a) / before;
                        var value = score[a * states + b] - price * (float)(change * change);
                        if (value > best) { best = value; from = a; }
                    }
                    next[b * states + c] = best + heard[k * states + c];
                    came[(k * states + b) * states + c] = (byte)from;
                }
            // Pairs out of reach stay impossible.
            for (var b = 0; b < states; b++)
                for (var c = 0; c < states; c++)
                    if (Math.Abs(c - b) > widest) next[b * states + c] = float.NegativeInfinity;
            (score, next) = (next, score);
        }
        int lastB = reach, lastC = reach;
        for (var b = 0; b < states; b++)
            for (var c = 0; c < states; c++)
                if (score[b * states + c] > score[lastB * states + lastC]) (lastB, lastC) = (b, c);
        var offsets = new double[cells];
        for (var k = cells - 1; k >= 0; k--)
        {
            offsets[k] = (lastC - reach) * AudioFeatures.Hop;
            if (k < 2) { if (k == 1) { lastC = lastB; } continue; }
            var a = came[(k * states + lastB) * states + lastC];
            (lastB, lastC) = (a, lastB);
        }
        var middles = new double[cells];
        for (var k = 0; k < cells; k++) middles[k] = (edges[k] + edges[k + 1]) / 2;
        return chart =>
        {
            // Between cell middles the offset changes evenly; outside them it stays.
            var k = 0;
            while (k + 2 < cells && middles[k + 1] <= chart) k++;
            var t = Math.Clamp((chart - middles[k]) / (middles[k + 1] - middles[k]), 0, 1);
            return rough.At(chart) + offsets[k] + t * (offsets[k + 1] - offsets[k]);
        };
    }

    // ---- Exactly: every onset finds its notes starting ----

    /// <summary>The audio time of every onset.</summary>
    private static double[] Exact(List<ChartOnset> onsets, Func<double, double> rough, AudioFeatures audio, double within, CancellationToken cancel)
    {
        var reach = (int)Math.Round(within / AudioFeatures.Hop);
        var states = 2 * reach + 1;
        var count = onsets.Count;
        var score = new float[count * states];
        var came = new short[count * states];
        var expected = new double[count];

        float Heard(in ChartOnset onset, double time)
        {
            var f = (int)Math.Round(time / AudioFeatures.Hop);
            if (f < 0 || f >= audio.Frames) return 0;
            return Rise(audio, onset, f);
        }

        for (var i = 0; i < count; i++)
        {
            if ((i & 255) == 0) cancel.ThrowIfCancellationRequested();
            expected[i] = rough(onsets[i].Time);
            var gap = i == 0 ? 1 : Math.Max(onsets[i].Time - onsets[i - 1].Time, 0.02);
            // Between two onsets the offset may change by a tenth of the time between them, and pays for it squared.
            var widest = Math.Min(reach, (int)Math.Ceiling(0.1 * gap / AudioFeatures.Hop) + 1);
            var price = (float)(Stiffness * AudioFeatures.Hop * AudioFeatures.Hop / gap);
            for (var s = 0; s < states; s++)
            {
                var best = 0f;
                short from = -1;
                if (i > 0)
                {
                    best = float.NegativeInfinity;
                    for (var p = Math.Max(0, s - widest); p <= Math.Min(states - 1, s + widest); p++)
                    {
                        var value = score[(i - 1) * states + p] - price * (s - p) * (s - p);
                        if (value > best) { best = value; from = (short)p; }
                    }
                }
                score[i * states + s] = best + Heard(onsets[i], expected[i] + (s - reach) * AudioFeatures.Hop);
                came[i * states + s] = from;
            }
        }
        var state = 0;
        for (var s = 1; s < states; s++)
            if (score[(count - 1) * states + s] > score[(count - 1) * states + state]) state = s;
        var places = new double[count];
        for (var i = count - 1; i >= 0; i--)
        {
            places[i] = expected[i] + (state - reach) * AudioFeatures.Hop - AttackLag;
            if (i > 0) state = came[i * states + state];
        }
        return places;
    }

    /// <summary>How much the onset's harmonics rise in frame <paramref name="f"/>.</summary>
    private static float Rise(AudioFeatures audio, in ChartOnset onset, int f)
    {
        var sum = 0f;
        foreach (var (note, weight) in onset.Partials)
            if (note is >= AudioFeatures.LowNote and <= AudioFeatures.HighNote)
                sum += weight * audio.Onsets[f * AudioFeatures.Notes + note - AudioFeatures.LowNote];
        return sum;
    }

    // ---- One point per bar, then as few as needed ----

    private static List<SyncPoint> PerBar(Song song, List<ChartOnset> onsets, double[] places, double end)
    {
        // Bars from the beat grid; a chart without one gets a point every two seconds.
        var bars = song.Beats.Where(b => b.IsDownbeat).Select(b => b.Time).ToList();
        if (bars.Count < 2)
        {
            bars.Clear();
            for (var t = 0.0; t <= end; t += 2) bars.Add(t);
        }
        var points = new List<SyncPoint>();
        for (var k = 0; k < bars.Count; k++)
        {
            var bar = bars[k];
            var length = k + 1 < bars.Count ? bars[k + 1] - bar : k > 0 ? bar - bars[k - 1] : 2;
            var width = Math.Max(2 * length, 3);
            if (LocalLine(onsets, places, bar, width) is { } audio) points.Add(new SyncPoint(bar, audio));
        }
        return points;
    }

    /// <summary>
    /// The audio time at chart time <paramref name="at"/> from a line through the onsets within <paramref name="width"/>
    /// seconds, nearer ones counting more and stray ones less (two rounds of reweighting). Null without enough onsets
    /// on both sides.
    /// </summary>
    private static double? LocalLine(List<ChartOnset> onsets, double[] places, double at, double width)
    {
        int lo = 0, hi = onsets.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (onsets[mid].Time < at - width) lo = mid + 1; else hi = mid;
        }
        var first = lo;
        var last = first;
        while (last < onsets.Count && onsets[last].Time <= at + width) last++;
        if (last - first < 6) return null;
        if (onsets[first].Time > at + 0.25 * width || onsets[last - 1].Time < at - 0.25 * width) return null; // all on one side: a guess

        Span<double> robust = last - first <= 512 ? stackalloc double[last - first] : new double[last - first];
        robust.Fill(1);
        double a = 0, b = 1;
        for (var round = 0; round < 3; round++)
        {
            double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (var i = first; i < last; i++)
            {
                var x = onsets[i].Time - at;
                var u = Math.Abs(x) / width;
                var w = (1 - u * u * u) * (1 - u * u * u) * (1 - u * u * u) * robust[i - first];
                var y = places[i] - onsets[i].Time;
                sw += w; sx += w * x; sy += w * y; sxx += w * x * x; sxy += w * x * y;
            }
            var det = sw * sxx - sx * sx;
            if (sw < 1e-9 || Math.Abs(det) < 1e-12) return null;
            b = (sw * sxy - sx * sy) / det;
            a = (sy - b * sx) / sw;
            for (var i = first; i < last; i++)
            {
                var r = Math.Abs(places[i] - onsets[i].Time - (a + b * (onsets[i].Time - at))) / 0.04;
                robust[i - first] = r >= 1 ? 0 : (1 - r * r) * (1 - r * r);
            }
        }
        return at + a;
    }

    /// <summary>Drops points until none can go without moving the map by more than <see cref="Tolerance"/> (Douglas–Peucker).</summary>
    private static SyncMap Simplify(List<SyncPoint> points)
    {
        if (points.Count <= 2) return new SyncMap(points);
        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            var (a, b) = (points[from], points[to]);
            var worst = -1;
            var error = Tolerance;
            for (var i = from + 1; i < to; i++)
            {
                var line = a.Audio + (points[i].Chart - a.Chart) * (b.Audio - a.Audio) / (b.Chart - a.Chart);
                var e = Math.Abs(points[i].Audio - line);
                if (e > error) { error = e; worst = i; }
            }
            if (worst < 0) continue;
            keep[worst] = true;
            stack.Push((from, worst));
            stack.Push((worst, to));
        }
        return new SyncMap(points.Where((_, i) => keep[i]));
    }

    /// <summary>Notes starting where the map puts the onsets, against the same a little off (the average of four shifts).</summary>
    private static double Contrast(List<ChartOnset> onsets, SyncMap map, AudioFeatures audio)
    {
        double Sum(double shift)
        {
            double sum = 0;
            foreach (var o in onsets)
            {
                var f = (int)Math.Round((map.Map(o.Time) + AttackLag + shift) / AudioFeatures.Hop);
                if (f >= 0 && f < audio.Frames) sum += Rise(audio, o, f);
            }
            return sum;
        }
        var off = (Sum(-0.17) + Sum(-0.11) + Sum(0.11) + Sum(0.17)) / 4;
        return off > 1e-9 ? Sum(0) / off : 0;
    }
}
