namespace Fretbuzz.Analysis.Technique;

/// <summary>What a played note should show, for <see cref="TechniqueMeter"/>.</summary>
public enum Metered
{
    /// <summary>A plain note, picked and left to ring: the reference a palm mute is compared with.</summary>
    Open,
    PalmMute,
    /// <summary>Bent up to <see cref="MeteredNote.Target"/> and held there.</summary>
    Bend,
    Vibrato,
    /// <summary>Picked over and over through its length.</summary>
    Tremolo,
    PinchHarmonic,
}

/// <summary>
/// A note of a take to measure: where it is in the recording (seconds, from its attack to its end), the pitch it is
/// fretted at and the pitch it should reach (MIDI; a bend's top, else the same).
/// </summary>
public readonly record struct MeteredNote(Metered Kind, double Start, double End, double Fretted, double Target);

/// <summary>Where a pitch is against its target.</summary>
public enum PitchVerdict { Flat, Right, Sharp }

/// <summary>How a vibrato went.</summary>
public enum VibratoVerdict { Even, Uneven, Narrow }

/// <summary>
/// The limits a measurement is judged by: first guesses until real takes are measured, as detection's were. The
/// after-try feedback and the live bend meter both use them.
/// </summary>
public static class TechniqueLimits
{
    /// <summary>A bend is on pitch within this, cents.</summary>
    public const double BendCents = 20;
    /// <summary>Tremolo gaps are even within this spread, milliseconds.</summary>
    public const double TremoloMs = 12;
    /// <summary>A palm mute is muted under this share of an open note's ring.</summary>
    public const double MuteDecay = 0.6;
    /// <summary>A vibrato is uneven above this unevenness, narrow under this width (cents).</summary>
    public const double VibratoUneven = 0.35, VibratoNarrow = 10;

    public static PitchVerdict Bend(double cents) => cents < -BendCents ? PitchVerdict.Flat : cents > BendCents ? PitchVerdict.Sharp : PitchVerdict.Right;
}

public sealed record BendMeasure(int Count, double MeanCents, double WorstCents)
{
    public PitchVerdict Verdict => TechniqueLimits.Bend(MeanCents);
}

public sealed record VibratoMeasure(int Count, double RateHz, double WidthCents, double Unevenness)
{
    public VibratoVerdict Verdict => WidthCents < TechniqueLimits.VibratoNarrow ? VibratoVerdict.Narrow : Unevenness > TechniqueLimits.VibratoUneven ? VibratoVerdict.Uneven : VibratoVerdict.Even;
}

public sealed record TremoloMeasure(int Count, double PicksPerSecond, double SpreadMs)
{
    public bool Even => SpreadMs <= TechniqueLimits.TremoloMs;
}

public sealed record MuteMeasure(int Count, double Decay, double Brightness)
{
    public bool Muted => Decay < TechniqueLimits.MuteDecay;
}
public sealed record PinchMeasure(int Count, int Squealed);

/// <summary>How a take's techniques went (null: nothing of that kind to measure).</summary>
public sealed record TechniqueReport(BendMeasure? Bends, VibratoMeasure? Vibrato, TremoloMeasure? Tremolo, MuteMeasure? PalmMute, PinchMeasure? Pinch)
{
    public bool Any => Bends is not null || Vibrato is not null || Tremolo is not null || PalmMute is not null || Pinch is not null;
}

/// <summary>
/// Measures techniques in a recorded take (docs/learn.md §6): how far bends reach against their target, vibrato's
/// rate, width and evenness, how even tremolo picking is, how a palm mute's decay and brightness compare with the
/// same take's open notes, and whether a pinch harmonic's partial rose above its note. Offline, after a try; these
/// are descriptions ("a bit flat"), not verdicts, until they are measured on real takes as detection was.
/// </summary>
public static class TechniqueMeter
{
    /// <summary>Pitch frames: every 10 ms over a 2048-sample window (low E's period fits four times at 48 kHz).</summary>
    private const double Hop = 0.01;

    public static TechniqueReport Measure(ReadOnlySpan<float> take, int rate, IReadOnlyList<MeteredNote> notes)
    {
        var detector = new PitchDetector(2048, 60, 1500) { MinClarity = 0.7, SilenceRms = 0.0005 };
        var bends = new List<double>();
        var vibratos = new List<(double Rate, double Width, double Unevenness)>();
        var tremolos = new List<(double Rate, double Spread)>();
        var muted = new List<(double Decay, double Bright)>();
        var open = new List<(double Decay, double Bright)>();
        int pinches = 0, squeals = 0;
        foreach (var note in notes)
        {
            var a = Math.Clamp((int)(note.Start * rate), 0, take.Length);
            var b = Math.Clamp((int)(note.End * rate), a, take.Length);
            if (b - a < rate / 20) continue;
            var span = take[a..b];
            switch (note.Kind)
            {
                case Metered.Bend:
                    if (Bend(span, rate, detector, note) is { } cents) bends.Add(cents);
                    break;
                case Metered.Vibrato:
                    if (Vibrato(span, rate, detector, note) is { } v) vibratos.Add(v);
                    break;
                case Metered.Tremolo:
                    if (Tremolo(span, rate) is { } t) tremolos.Add(t);
                    break;
                case Metered.PalmMute:
                    if (Decay(span, rate) is { } m) muted.Add(m);
                    break;
                case Metered.Open:
                    if (Decay(span, rate) is { } o) open.Add(o);
                    break;
                case Metered.PinchHarmonic:
                    pinches++;
                    if (Squeals(span, rate, note.Fretted)) squeals++;
                    break;
            }
        }
        return new TechniqueReport(
            bends.Count == 0 ? null : new BendMeasure(bends.Count, bends.Average(), bends.MaxBy(Math.Abs)),
            vibratos.Count == 0 ? null : new VibratoMeasure(vibratos.Count, vibratos.Average(v => v.Rate), vibratos.Average(v => v.Width), vibratos.Average(v => v.Unevenness)),
            tremolos.Count == 0 ? null : new TremoloMeasure(tremolos.Count, tremolos.Average(t => t.Rate), tremolos.Average(t => t.Spread)),
            muted.Count == 0 || open.Count == 0 ? null
                : new MuteMeasure(muted.Count, muted.Average(m => m.Decay) / Math.Max(1e-6, open.Average(o => o.Decay)), muted.Average(m => m.Bright) / Math.Max(1e-6, open.Average(o => o.Bright))),
            pinches == 0 ? null : new PinchMeasure(pinches, squeals));
    }

    /// <summary>
    /// The note's pitch every <see cref="Hop"/> from 50 ms after its attack, in semitones (MIDI), kept only within
    /// [<paramref name="low"/>, <paramref name="high"/>] (octave errors and silence dropped: NaN).
    /// </summary>
    public static double[] Track(ReadOnlySpan<float> span, int rate, PitchDetector detector, double low, double high, double skip = 0.05)
    {
        var hop = (int)(Hop * rate);
        var window = detector.Window;
        var list = new List<double>();
        for (var at = (int)(skip * rate); at + window <= span.Length; at += hop)
        {
            var p = detector.Detect(span.Slice(at, window), rate);
            var midi = p.IsValid ? 69 + 12 * Math.Log2(p.Frequency / 440) : double.NaN;
            list.Add(midi >= low && midi <= high ? midi : double.NaN);
        }
        return [.. list];
    }

    /// <summary>How far the bend's top is from its target, in cents (negative: flat): the 90th percentile of the held pitch.</summary>
    private static double? Bend(ReadOnlySpan<float> span, int rate, PitchDetector detector, MeteredNote note)
    {
        var pitches = Track(span, rate, detector, note.Fretted - 1, note.Target + 1.5).Where(double.IsFinite).Order().ToArray();
        if (pitches.Length < 5) return null;
        var top = pitches[(int)(pitches.Length * 0.9)];
        return (top - note.Target) * 100;
    }

    /// <summary>Rate (Hz), width (cents, half of peak to peak) and unevenness (spread of the swings against their mean).</summary>
    private static (double, double, double)? Vibrato(ReadOnlySpan<float> span, int rate, PitchDetector detector, MeteredNote note)
    {
        var pitches = Track(span, rate, detector, note.Fretted - 1.5, note.Target + 1.5, skip: 0.15);
        var good = pitches.Where(double.IsFinite).ToArray();
        if (good.Length < 40) return null;
        // Around a moving centre (0.3 s), so a drifting or slowly bent note still shows its wobble.
        var cents = new double[good.Length];
        const int half = 15;
        for (var i = 0; i < good.Length; i++)
        {
            int from = Math.Max(0, i - half), to = Math.Min(good.Length, i + half + 1);
            double sum = 0;
            for (var k = from; k < to; k++) sum += good[k];
            cents[i] = (good[i] - sum / (to - from)) * 100;
        }
        // Swings: the largest deviation between zero crossings.
        var swings = new List<double>();
        int crossings = 0, last = -1;
        double peak = 0;
        for (var i = 1; i < cents.Length; i++)
        {
            peak = Math.Max(peak, Math.Abs(cents[i]));
            if (Math.Sign(cents[i]) != Math.Sign(cents[i - 1]) && cents[i] != 0)
            {
                crossings++;
                if (last >= 0) swings.Add(peak);
                last = i;
                peak = 0;
            }
        }
        if (swings.Count < 3) return (0, swings.Count == 0 ? 0 : swings.Average(), 0);
        var duration = good.Length * Hop;
        var mean = swings.Average();
        var spread = Math.Sqrt(swings.Average(s => (s - mean) * (s - mean)));
        return (crossings / 2.0 / duration, mean, mean > 0 ? spread / mean : 0);
    }

    /// <summary>Picks a second and the spread of the gaps between them (ms).</summary>
    private static (double, double)? Tremolo(ReadOnlySpan<float> span, int rate)
    {
        var picks = Picks(span, rate);
        if (picks.Count < 4) return null;
        var gaps = picks.Zip(picks.Skip(1), (x, y) => (y - x) * 1000.0 / rate).ToArray();
        var mean = gaps.Average();
        var spread = Math.Sqrt(gaps.Average(g => (g - mean) * (g - mean)));
        var seconds = (picks[^1] - picks[0]) / (double)rate;
        return (seconds > 0 ? (picks.Count - 1) / seconds : 0, spread);
    }

    /// <summary>
    /// Where a string is picked again while it rings: rises of the 5 ms energy envelope well above the usual rise,
    /// at least 40 ms apart (a fast tremolo is 15 picks a second), each at the start of its rise.
    /// </summary>
    public static List<int> Picks(ReadOnlySpan<float> span, int rate)
    {
        var frame = Math.Max(1, rate / 200);
        var count = span.Length / frame;
        var env = new double[count];
        for (var k = 0; k < count; k++)
        {
            double sum = 0;
            for (var i = 0; i < frame; i++) { var v = span[k * frame + i]; sum += v * v; }
            env[k] = Math.Sqrt(sum / frame);
        }
        var rise = new double[count];
        for (var k = 1; k < count; k++) rise[k] = Math.Max(0, env[k] - env[k - 1]);
        var sorted = rise.Where(r => r > 0).Order().ToArray();
        if (sorted.Length == 0) return [];
        var threshold = Math.Max(sorted[(int)(sorted.Length * 0.75)] * 2, sorted[^1] * 0.15);
        var picks = new List<int>();
        var gap = (int)(0.04 * rate / frame);
        for (var k = 1; k + 1 < count; k++)
        {
            if (rise[k] < threshold || rise[k] < rise[k - 1] || rise[k] < rise[k + 1]) continue;
            if (picks.Count > 0 && k - picks[^1] / frame < gap) continue;
            picks.Add(k * frame);
        }
        return picks;
    }

    /// <summary>
    /// How much is left 0.15–0.35 s after the attack against its first 80 ms, and how bright the attack is (the
    /// slope's level against the level: high partials weigh more in a difference).
    /// </summary>
    private static (double, double)? Decay(ReadOnlySpan<float> span, int rate)
    {
        var head = (int)(0.08 * rate);
        int tailFrom = (int)(0.15 * rate), tailTo = (int)(0.35 * rate);
        if (span.Length < tailTo) return null;
        double Rms(ReadOnlySpan<float> x) { double s = 0; foreach (var v in x) s += v * v; return Math.Sqrt(s / Math.Max(1, x.Length)); }
        var attack = Rms(span[..head]);
        if (attack < 1e-4) return null;
        double diff = 0;
        for (var i = 1; i < head; i++) diff += (span[i] - span[i - 1]) * (double)(span[i] - span[i - 1]);
        return (Rms(span[tailFrom..tailTo]) / attack, Math.Sqrt(diff / head) / attack);
    }

    /// <summary>A pinch harmonic's partial (3rd, 4th or 5th of the fretted note) louder than the note itself, in its first 0.3 s.</summary>
    private static bool Squeals(ReadOnlySpan<float> span, int rate, double fretted)
    {
        var n = Math.Min(span.Length - (int)(0.03 * rate), (int)(0.3 * rate));
        if (n < rate / 20) return false;
        var x = span.Slice((int)(0.03 * rate), n);
        var f0 = 440 * Math.Pow(2, (fretted - 69) / 12);
        var fundamental = Goertzel(x, rate, f0);
        var partial = Math.Max(Goertzel(x, rate, 3 * f0), Math.Max(Goertzel(x, rate, 4 * f0), Goertzel(x, rate, 5 * f0)));
        return partial > 1.5 * fundamental;
    }

    /// <summary>The magnitude at <paramref name="hz"/> (Hann window).</summary>
    public static double Goertzel(ReadOnlySpan<float> x, int rate, double hz)
    {
        var w = 2 * Math.PI * hz / rate;
        var c = 2 * Math.Cos(w);
        double s1 = 0, s2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var v = x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / x.Length));
            var s0 = v + c * s1 - s2;
            (s2, s1) = (s1, s0);
        }
        return Math.Sqrt(Math.Max(0, s1 * s1 + s2 * s2 - c * s1 * s2));
    }
}
