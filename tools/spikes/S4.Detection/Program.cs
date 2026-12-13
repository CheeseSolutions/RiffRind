// S4: score-informed detection feasibility on GuitarSet.
// usage: dotnet run -c Release -- <guitarset root> [max takes]
using System.Collections.Concurrent;
using System.Diagnostics;
using RiffRind.Analysis;
using RiffRind.Analysis.Detection;
using RiffRind.Detection.Benchmark;
using S4.Detection;

const double GroupSpan = 0.06;
const int MinWindow = 1024;
var root = args.Length > 0 ? args[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache/riffrind/datasets/guitarset");
if (args.Contains("--study"))
{
    var rest = args.Where(a => !a.StartsWith("--")).ToArray();
    Study.Run(rest.Length > 0 ? rest[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache/riffrind/datasets/guitarset"), rest.Length > 1 ? int.Parse(rest[1]) : int.MaxValue);
    return;
}
var streaming = args.Contains("--streaming");
args = args.Where(a => a != "--streaming").ToArray();
var max = args.Length > 1 ? int.Parse(args[1]) : int.MaxValue;
var names = GuitarSet.Names(root).Take(max).ToArray();
Console.WriteLine($"{names.Length} takes from {root}");
var sw = Stopwatch.StartNew();
var features = new ConcurrentBag<Feature>();
var profiles = new ConcurrentBag<Profile>();
Parallel.ForEach(names, name =>
{
    var take = GuitarSet.Load(root, name);
    foreach (var f in streaming ? StreamExtract(take) : Extract(take, profiles)) features.Add(f);
});
Console.WriteLine($"{features.Count} checks in {sw.Elapsed.TotalSeconds:0.0} s");
var all = features.ToArray();
var dev = all.Where(f => f.Player is "00" or "01" or "02").ToArray();
var test = all.Where(f => f.Player is not ("00" or "01" or "02")).ToArray();

foreach (var (label, filter) in new (string, Func<Feature, bool>)[] { ("single notes", f => f.GroupSize == 1), ("chords (3+ notes)", f => f.GroupSize >= 3), ("dyads", f => f.GroupSize == 2) })
{
    var best = Tune(dev.Where(filter).ToArray());
    Console.WriteLine($"\n== {label}: thresholds {best} (tuned on players 00-02)");
    Report("dev ", dev.Where(filter).ToArray(), best);
    Report("test", test.Where(filter).ToArray(), best);
    foreach (var style in new[] { "comp", "solo" }) Report($"test {style}", test.Where(f => filter(f) && f.Style == style).ToArray(), best);
}
ChordLevel(test, Tune(dev.Where(f => f.GroupSize >= 3).ToArray()));
if (streaming)
{
    foreach (var (label, from) in new[] { ("all", 0.0), ("after 5 s", 5.0), ("after 10 s", 10.0) })
    {
        var l = LevelStats.Levels.Where(x => x.Time >= from).Select(x => x.Level).ToArray();
        Console.WriteLine($"\n== level gate, {label}: {l.Length} played notes; under 0 dB {100.0 * l.Count(x => x < 0) / l.Length:0.00} %, 3 dB {100.0 * l.Count(x => x < 3) / l.Length:0.00} %, 6 dB {100.0 * l.Count(x => x < 6) / l.Length:0.00} %, 10 dB {100.0 * l.Count(x => x < 10) / l.Length:0.00} %");
    }
}

Console.WriteLine("\n== library presets (RiffRind.Analysis.Detection) on players 03-05");
foreach (var preset in new[] { Strictness.Lenient, Strictness.Normal, Strictness.Strict })
{
    foreach (var (label, filter, size) in new (string, Func<Feature, bool>, int)[] { ("single notes", f => f.GroupSize == 1, 1), ("dyads", f => f.GroupSize == 2, 2), ("chord notes", f => f.GroupSize >= 3, 3) })
        Report($"{preset} {label}", test.Where(filter).ToArray(), FromLibrary(DetectionPreset.Of(preset).For(size)));
}

Diagnose("test comp singles", test.Where(f => f.GroupSize == 1 && f.Style == "comp").ToArray(), Tune(dev.Where(f => f.GroupSize == 1).ToArray()));
Diagnose("test chords", test.Where(f => f.GroupSize >= 3).ToArray(), Tune(dev.Where(f => f.GroupSize >= 3).ToArray()));
MpmSingles(test);
StringId(profiles.ToArray());
foreach (var (label, filter) in new (string, Func<Feature, bool>)[] { ("singles", f => f.GroupSize == 1), ("chord notes", f => f.GroupSize >= 3) })
{
    var pos = test.Where(f => filter(f) && f.Kind == Kind.Positive).ToArray();
    var noOnset = pos.Count(f => !(Math.Abs(f.Onset) <= 0.08 || f.Salience - f.Before >= -0.3));
    var noPeak = pos.Count(f => f.Salience < 0.2);
    var margins = pos.Select(f => f.Salience - f.Neighbor).Order().ToArray();
    Console.WriteLine($"\n== ceiling ({label}, test): no onset within 80 ms and no rise {noOnset / (double)pos.Length:P1}; almost no peaks {noPeak / (double)pos.Length:P1}; " +
        $"margin p2 {margins[margins.Length / 50]:0.00}, p5 {margins[margins.Length / 20]:0.00}, p10 {margins[margins.Length / 10]:0.00}");
}
Console.WriteLine("\n== operating points (thresholds tuned on players 00-02 for a minimum hit rate; reported on 03-05)");
foreach (var (label, filter) in new (string, Func<Feature, bool>)[] { ("single notes", f => f.GroupSize == 1), ("dyads", f => f.GroupSize == 2), ("chord notes", f => f.GroupSize >= 3) })
{
    foreach (var hitFloor in new[] { 0.95, 0.97 })
    {
        var th = Tune(dev.Where(filter).ToArray(), hitFloor);
        Report($"{label} hit≥{hitFloor:P0}", test.Where(filter).ToArray(), th);
        Console.WriteLine($"    {th}");
    }
}

return;

// ---------------- features ----------------

static Thresholds FromLibrary(RiffRind.Analysis.Detection.Thresholds t) => new(t.Early, t.Late, t.Absolute, t.Margin, t.Rise, t.MinRise, t.Strike, t.MinStrike);

/// <summary>The same checks as <see cref="Extract"/>, run through the streaming NoteVerifier (what M9 ships).</summary>
static IEnumerable<Feature> StreamExtract(Take take)
{
    var rate = take.Rate;
    var notes = take.Notes.Where(n => n.Duration >= 0.03).ToArray();
    var groups = new List<Expected[]>();
    for (var i = 0; i < notes.Length;)
    {
        var j = i + 1;
        while (j < notes.Length && notes[j].Time - notes[i].Time < GroupSpan) j++;
        groups.Add(notes[i..j]);
        i = j;
    }
    var starts = groups.Select(g => g[0].Time).ToArray();
    // S4's evaluation judges at the annotated times; TIMING_WINDOW=0.1 checks the game's anchored mode.
    var verifier = new NoteVerifier(rate, historySeconds: 6) { TimingWindow = double.TryParse(Environment.GetEnvironmentVariable("TIMING_WINDOW"), System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 0 };
    // What each queued group is for: (kind, delta, the note it checks, group size).
    var meaning = new Dictionary<long, (Kind Kind, int Delta, int Midi, int Size, double Time)>();
    long id = 0;
    long S(double t) => (long)Math.Round(t * rate);
    for (var g = 0; g < groups.Count; g++)
    {
        var group = groups[g];
        var t = group[0].Time;
        var next = g + 1 < groups.Count ? S(starts[g + 1]) : long.MaxValue;
        var set = group.Select(n => n.Midi).Distinct().ToArray();
        verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, set));
        meaning[id++] = (Kind.Positive, 0, -1, set.Length, t);
        foreach (var m in set)
        {
            foreach (var d in new[] { -2, -1, 1, 2 })
            {
                if (set.Contains(m + d)) continue;
                verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, set.Select(x => x == m ? x + d : x).ToArray()));
                meaning[id++] = (Kind.WrongPitch, d, m + d, set.Length, t);
            }
        }

        var later = t + 0.25;
        if (later + 0.1 < take.Audio.Length / (double)rate && starts.All(x => Math.Abs(x - later) > 0.2))
        {
            verifier.Expect(new ExpectedGroup(id, S(later), S(later), starts.Where(x => x > later).Select(S).DefaultIfEmpty(long.MaxValue).First(), set));
            meaning[id++] = (Kind.NotStruck, 0, -1, set.Length, later);
        }
    }
    var verdicts = new List<Verdict>();
    for (var i = 0; i < take.Audio.Length; i += 512) verifier.Push(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), verdicts);
    verifier.Push(new float[rate / 2], verdicts); // let the last groups complete
    foreach (var v in verdicts)
    {
        var (kind, delta, midi, size, time) = meaning[v.GroupId];
        if (kind == Kind.WrongPitch && v.Midi != midi) continue;   // only the substituted note is the negative
        var f = v.Features;
        if (kind == Kind.Positive) lock (LevelStats.Levels) LevelStats.Levels.Add((time, f.Level));
        yield return new Feature(take.Name, take.Player, take.Style, time, kind, delta, size, v.Midi, -1, f.Onset, f.Salience, f.Neighbor, f.Before, double.NaN, f.Strike);
    }
}

static IEnumerable<Feature> Extract(Take take, ConcurrentBag<Profile> profiles)
{
    var spectra = new Spectra(take.Audio, take.Rate);
    var onsets = Onsets.Detect(take.Audio, take.Rate).Select(o => o.Time).ToArray();
    var notes = take.Notes.Where(n => n.Duration >= 0.03).ToArray();
    // Groups: notes starting within GroupSpan of the group's first (a strum spreads its strings out).
    var groups = new List<Expected[]>();
    for (var i = 0; i < notes.Length;)
    {
        var j = i + 1;
        while (j < notes.Length && notes[j].Time - notes[i].Time < GroupSpan) j++;
        groups.Add(notes[i..j]);
        i = j;
    }
    var starts = groups.Select(g => g[0].Time).ToArray();
    var pitch = new PitchDetector(window: 2048);
    var result = new List<Feature>();
    for (var g = 0; g < groups.Count; g++)
    {
        var group = groups[g];
        var t = group[0].Time;
        var last = group[^1].Time;   // a strum's last string: the "after" window starts after it
        var next = g + 1 < groups.Count ? starts[g + 1] : double.MaxValue;
        var set = group.Select(n => n.Midi).Distinct().ToArray();
        var size = set.Length;
        var view = Window(spectra, t, last, next);
        var frames = Frames(spectra, t, last);
        foreach (var note in group.DistinctBy(n => n.Midi))
        {
            result.Add(Check(take, view, frames, onsets, t, note.Midi, set, size, Kind.Positive, 0, pitch, note.String));
            if (size == 1) profiles.Add(new Profile(take.Player, take.Name, note.Midi, note.String, PartialProfile(view, note.Midi)));
            foreach (var d in new[] { -2, -1, 1, 2 })
            {
                if (set.Contains(note.Midi + d)) continue;
                var wrong = set.Select(m => m == note.Midi ? m + d : m).ToArray();
                result.Add(Check(take, view, frames, onsets, t, note.Midi + d, wrong, size, Kind.WrongPitch, d, pitch, -1));
            }
        }
        // Not struck again: the same notes 250 ms later, if nothing was annotated near then (they may still ring).
        var later = t + 0.25;
        if (later + 0.1 < take.Audio.Length / (double)take.Rate && starts.All(s => Math.Abs(s - later) > 0.2))
        {
            var laterView = Window(spectra, later, later, starts.FirstOrDefault(s => s > later, double.MaxValue));
            var laterFrames = Frames(spectra, later, later);
            foreach (var m in set) result.Add(Check(take, laterView, laterFrames, onsets, later, m, set, size, Kind.NotStruck, 0, pitch, -1));
        }
    }
    return result;
}

/// <summary>The spectra a check looks at: after the attack (until the next expected onset), and just before the onset.</summary>
static View Window(Spectra spectra, double t, double last, double next)
{
    var rate = spectra.Rate;
    var start = (int)((last + 0.015) * rate);
    var end = (int)(Math.Min(last + 0.015 + Spectra.Window / (double)rate, next - 0.005) * rate);
    var length = Math.Max(MinWindow, end - start);
    var after = spectra.At(start, length);
    // "Before" uses the same window length, so the two saliences compare.
    var before = spectra.At((int)((t - 0.005) * rate) - length, length);
    return new View(after, spectra.Floor(after), before, spectra.Floor(after), spectra, start, length);
}

/// <summary>Short spectra (1024 samples, ~3 ms apart) from 50 ms before the onset to 50 ms after the last string.</summary>
static (double[] M, double Floor)[] Frames(Spectra spectra, double t, double last)
{
    var rate = spectra.Rate;
    var list = new List<(double[], double)>();
    for (var x = t - 0.05; x <= last + 0.05; x += 128.0 / rate)
    {
        var m = spectra.At((int)(x * rate) - 512, 1024);
        list.Add((m, spectra.Floor(m)));
    }
    return [.. list];
}

/// <summary>The biggest jump of the note's partial energy over the previous ~12 ms (a strike, even of a ringing note).</summary>
static double Strike(Spectra s, (double[] M, double Floor)[] frames, int midi, int[] expected)
{
    var e = new double[frames.Length];
    var floor = frames.Length > 0 ? frames.Select(f => f.Floor).Max() : 1;
    for (var i = 0; i < frames.Length; i++) e[i] = s.Energy(frames[i].M, midi, floor, expected);
    double best = 0;
    for (var i = 4; i < e.Length; i++)
    {
        var before = Math.Min(Math.Min(e[i - 4], e[i - 3]), e[i - 2]);
        best = Math.Max(best, e[i] - before);
    }
    return best;
}

static Feature Check(Take take, View v, (double[] M, double Floor)[] frames, double[] onsets, double t, int midi, int[] expected, int size, Kind kind, int delta, PitchDetector pitch, int stringIndex)
{
    var s = v.Spectra;
    var sal = s.Salience(v.After, midi, v.Floor, others: expected);
    double neighbor = 0;
    foreach (var d in new[] { -2, -1, 1, 2 })
        if (!expected.Contains(midi + d)) neighbor = Math.Max(neighbor, s.Salience(v.After, midi + d, v.Floor, others: expected));
    // Before: against the after-window's floor, so a quiet "before" isn't inflated by its own low floor.
    var before = s.Salience(v.Before, midi, v.Floor, others: expected);
    // The nearest detected onset to t, signed.
    var onset = double.MaxValue;
    foreach (var o in onsets) if (Math.Abs(o - t) < Math.Abs(onset)) onset = o - t;
    var cents = double.NaN;
    if (size == 1)
    {
        var p = v.Start + pitch.Window <= s.Samples.Length ? pitch.Detect(s.Samples.AsSpan(v.Start, pitch.Window), s.Rate) : default;
        if (p.IsValid)
        {
            cents = 1200 * Math.Log2(p.Frequency / Spectra.Hz(midi));
            // Octave errors of the pitch tracker are folded (a different note is never an exact octave of the target here).
            if (Math.Abs(Math.Abs(cents) - 1200) < 60) cents -= Math.Sign(cents) * 1200;
        }
    }
    var strike = Strike(s, frames, midi, expected);
    return new Feature(take.Name, take.Player, take.Style, t, kind, delta, size, midi, stringIndex, onset, sal, neighbor, before, cents, strike);
}

// ---------------- decisions and metrics ----------------

static bool Accept(Feature f, Thresholds th) =>
    (f.Onset >= -th.Early && f.Onset <= th.Late || f.Salience - f.Before >= th.Rise || f.Strike >= th.Strike)
    && f.Strike >= th.MinStrike
    && f.Salience - f.Before >= th.MinRise && f.Salience >= th.Absolute && f.Salience - f.Neighbor >= th.Margin;

static Thresholds Tune(Feature[] fs, double hitFloor = 0)
{
    double Score(Thresholds th) => hitFloor <= 0 ? Balanced(fs, th) : HitRate(fs, th) >= hitFloor ? Balanced(fs, th) : HitRate(fs, th) - 1;
    // Alternate: pitch thresholds with the onset rules fixed, then the onset rules with the pitch thresholds fixed.
    var best = new Thresholds(0.06, 0.09, 0, -1.6, -0.2, -99);
    var bestScore = Score(best);
    void Consider(Thresholds th)
    {
        var score = Score(th);
        if (score > bestScore) { bestScore = score; best = th; }
    }
    for (var round = 0; round < 2; round++)
    {
        var start = best;
        foreach (var a in Steps(0.0, 2.0, 0.2))
        {
            foreach (var m in Steps(-1.6, 1.0, 0.1))
                Consider(start with { Absolute = a, Margin = m });
        }

        start = best;
        foreach (var e in new[] { 0.02, 0.03, 0.04, 0.06 })
        {
            foreach (var l in new[] { 0.02, 0.04, 0.06, 0.09 })
            {
                foreach (var r in Steps(-0.3, 0.8, 0.05).Append(99))
                {
                    foreach (var mr in Steps(-0.4, 0.3, 0.1).Append(-99))
                        Consider(start with { Early = e, Late = l, Rise = r, MinRise = mr });
                }
            }
        }

        start = best;
        foreach (var st in Steps(0.5, 6, 0.25).Append(99))
        {
            foreach (var ms in Steps(0, 3, 0.25).Prepend(-99))
                Consider(start with { Strike = st, MinStrike = ms });
        }
    }
    var coarse = best;
    foreach (var a in Steps(coarse.Absolute - 0.2, coarse.Absolute + 0.2, 0.05))
    {
        foreach (var m in Steps(coarse.Margin - 0.1, coarse.Margin + 0.1, 0.025))
            Consider(coarse with { Absolute = a, Margin = m });
    }

    return best;
}

static IEnumerable<double> Steps(double from, double to, double step)
{
    for (var x = from; x <= to + 1e-9; x += step) yield return Math.Round(x, 3);
}

static double HitRate(Feature[] fs, Thresholds th)
{
    int pos = 0, ok = 0;
    foreach (var f in fs) if (f.Kind == Kind.Positive) { pos++; if (Accept(f, th)) ok++; }
    return pos == 0 ? 0 : (double)ok / pos;
}

/// <summary>The mean of four rates, weighted equally: true notes accepted, ±1 and ±2 wrong pitches rejected, not-struck rejected.</summary>
static double Balanced(Feature[] fs, Thresholds th)
{
    int pos = 0, posOk = 0, w1 = 0, w1Ok = 0, w2 = 0, w2Ok = 0, ns = 0, nsOk = 0;
    foreach (var f in fs)
    {
        var ok = Accept(f, th);
        switch (f.Kind)
        {
            case Kind.Positive: pos++; if (ok) posOk++; break;
            case Kind.WrongPitch when Math.Abs(f.Delta) == 1: w1++; if (!ok) w1Ok++; break;
            case Kind.WrongPitch: w2++; if (!ok) w2Ok++; break;
            case Kind.NotStruck: ns++; if (!ok) nsOk++; break;
        }
    }
    if (pos == 0) return 0;
    double sum = (double)posOk / pos, n = 1;
    if (w1 > 0) { sum += (double)w1Ok / w1; n++; }
    if (w2 > 0) { sum += (double)w2Ok / w2; n++; }
    if (ns > 0) { sum += (double)nsOk / ns; n++; }
    return sum / n;
}

static void Report(string label, Feature[] fs, Thresholds th)
{
    var pos = fs.Where(f => f.Kind == Kind.Positive).ToArray();
    if (pos.Length == 0) return;
    double Rate(IEnumerable<Feature> xs, bool accept) { var a = xs.ToArray(); return a.Length == 0 ? double.NaN : a.Count(f => Accept(f, th) == accept) / (double)a.Length; }
    var hit = Rate(pos, true);
    var wrong1 = Rate(fs.Where(f => f.Kind == Kind.WrongPitch && Math.Abs(f.Delta) == 1), false);
    var wrong2 = Rate(fs.Where(f => f.Kind == Kind.WrongPitch && Math.Abs(f.Delta) == 2), false);
    var notStruck = Rate(fs.Where(f => f.Kind == Kind.NotStruck), false);
    var onsetMiss = pos.Count(f => f.Onset < -th.Early || f.Onset > th.Late) / (double)pos.Length;
    Console.WriteLine($"  {label,-10} notes {pos.Length,6}: hit {hit:P1} (onset missing {onsetMiss:P1}) | rejects wrong ±1 {wrong1:P1}, ±2 {wrong2:P1}, not struck {notStruck:P1} | balanced {Balanced(fs, th):P1}");
}

static void ChordLevel(Feature[] test, Thresholds th)
{
    // A chord is verified when all (or all but one) of its notes are.
    var groups = test.Where(f => f.GroupSize >= 3 && f.Kind == Kind.Positive).GroupBy(f => (f.Take, f.Time)).ToArray();
    var all = groups.Count(g => g.All(f => Accept(f, th)));
    var allButOne = groups.Count(g => g.Count(f => !Accept(f, th)) <= 1);
    Console.WriteLine($"\n== chord level (test): {groups.Length} chords, all notes verified {all / (double)groups.Length:P1}, all but one {allButOne / (double)groups.Length:P1}");
}

static void Diagnose(string label, Feature[] fs, Thresholds th)
{
    var pos = fs.Where(f => f.Kind == Kind.Positive).ToArray();
    var missed = pos.Where(f => !Accept(f, th)).ToArray();
    double Share(Func<Feature, bool> p) => missed.Length == 0 ? 0 : missed.Count(p) / (double)missed.Length;
    Console.WriteLine($"\n== {label}: {missed.Length} of {pos.Length} true notes rejected. Of those: " +
        $"no onset and no rise {Share(f => !(f.Onset >= -th.Early && f.Onset <= th.Late || f.Salience - f.Before >= th.Rise)):P0}, " +
        $"salience < {th.Absolute} {Share(f => f.Salience < th.Absolute):P0}, neighbor too strong {Share(f => f.Salience - f.Neighbor < th.Margin):P0}");
    var offsets = pos.Where(f => Math.Abs(f.Onset) < 0.1).Select(f => f.Onset * 1000).Order().ToArray();
    if (offsets.Length > 0)
        Console.WriteLine($"   detected − annotated onset (ms): p10 {offsets[offsets.Length / 10]:0}, median {offsets[offsets.Length / 2]:0}, p90 {offsets[offsets.Length * 9 / 10]:0}");
    // Salience by string count of the chord and by pitch.
    foreach (var g in pos.GroupBy(f => f.GroupSize).OrderBy(g => g.Key))
        Console.WriteLine($"   {g.Key} notes: salience median {g.Select(f => f.Salience).Order().ElementAt(g.Count() / 2):0.00}, hit {g.Count(f => Accept(f, th)) / (double)g.Count():P0} ({g.Count()})");
    foreach (var g in pos.GroupBy(f => f.Midi / 12).OrderBy(g => g.Key))
        Console.WriteLine($"   midi {g.Key * 12}-{g.Key * 12 + 11}: salience median {g.Select(f => f.Salience).Order().ElementAt(g.Count() / 2):0.00}, hit {g.Count(f => Accept(f, th)) / (double)g.Count():P0} ({g.Count()})");
}

/// <summary>Partial amplitudes 1..10 in dB relative to the strongest (the timbre that differs between strings).</summary>
static double[] PartialProfile(View v, int midi)
{
    var p = new double[10];
    var f0 = Spectra.Hz(midi);
    for (var h = 1; h <= p.Length; h++)
    {
        var c = h * f0 * Math.Sqrt(1 + 0.0001 * h * h) / v.Spectra.BinHz;
        var peak = 1e-9;
        for (var k = (int)(c * 0.985) - 1; k <= (int)(c * 1.015) + 1 && k < v.After.Length; k++) if (k > 0) peak = Math.Max(peak, v.After[k]);
        p[h - 1] = 20 * Math.Log10(peak);
    }
    var max = p.Max();
    for (var i = 0; i < p.Length; i++) p[i] = Math.Max(p[i] - max, -60);
    return p;
}

/// <summary>
/// Which string (informational): per player, a note's string is guessed from the same player's other takes (the
/// in-game calibration would record these), by nearest partial profiles among the strings that can play the pitch.
/// </summary>
static void StringId(Profile[] all)
{
    int cases = 0, knn = 0, majority = 0, lowestFret = 0;
    foreach (var n in all)
    {
        var candidates = Enumerable.Range(0, 6).Where(s => n.Midi - GuitarSet.Tuning[s] is >= 0 and <= 19).ToArray();
        if (candidates.Length < 2) continue;
        var calibration = all.Where(c => c.Player == n.Player && c.Take != n.Take && candidates.Contains(c.String) && Math.Abs(c.Midi - n.Midi) <= 1).ToArray();
        if (calibration.Length < 3) continue;
        cases++;
        var votes = calibration.OrderBy(c => c.Partials.Zip(n.Partials, (a, b) => (a - b) * (a - b)).Sum() + (c.Midi == n.Midi ? 0 : 50))
            .Take(5).GroupBy(c => c.String).OrderByDescending(g => g.Count()).First().Key;
        if (votes == n.String) knn++;
        var common = calibration.Where(c => c.Midi == n.Midi).DefaultIfEmpty(calibration[0]).GroupBy(c => c.String).OrderByDescending(g => g.Count()).First().Key;
        if (common == n.String) majority++;
        if (candidates.OrderBy(s => n.Midi - GuitarSet.Tuning[s]).First() == n.String) lowestFret++;
    }
    Console.WriteLine($"\n== string ID (single notes playable on 2+ strings, {cases} notes): per-player profile kNN {knn / (double)cases:P1}, " +
        $"most common string for the pitch {majority / (double)cases:P1}, lowest fret {lowestFret / (double)cases:P1}");
}

static void MpmSingles(Feature[] test)
{
    var singles = test.Where(f => f.GroupSize == 1).ToArray();
    bool Ok(Feature f) => f.Onset is >= -0.04 and <= 0.06 && !double.IsNaN(f.Cents) && Math.Abs(f.Cents) < 50;
    var pos = singles.Where(f => f.Kind == Kind.Positive).ToArray();
    var neg = singles.Where(f => f.Kind == Kind.WrongPitch).ToArray();
    Console.WriteLine($"\n== single notes with MPM pitch instead (test): hit {pos.Count(Ok) / (double)pos.Length:P1}, rejects wrong pitch {neg.Count(f => !Ok(f)) / (double)neg.Length:P1}, no pitch {pos.Count(f => double.IsNaN(f.Cents)) / (double)pos.Length:P1}");
}

public enum Kind { Positive, WrongPitch, NotStruck }

public sealed record Profile(string Player, string Take, int Midi, int String, double[] Partials);

public sealed record Feature(string Take, string Player, string Style, double Time, Kind Kind, int Delta, int GroupSize, int Midi, int String,
    double Onset, double Salience, double Neighbor, double Before, double Cents, double Strike);

/// <summary>Accept: (an onset near the expected time, or the pitch's salience rose by Rise) and it rose at least MinRise, and
/// salience ≥ Absolute, and ≥ the strongest unexpected neighbor + Margin.</summary>
public sealed record Thresholds(double Early, double Late, double Absolute, double Margin, double Rise, double MinRise, double Strike = 99, double MinStrike = -99);

public sealed record View(double[] After, double Floor, double[] Before, double BeforeFloor, Spectra Spectra, int Start, int Length);

static class LevelStats
{
    public static readonly List<(double Time, double Level)> Levels = [];
}
