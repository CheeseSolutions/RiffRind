using System.Collections.Concurrent;
using Fretbuzz.Analysis.Detection;

using Fretbuzz.Detection.Benchmark;

namespace S4.Detection;

/// <summary>
/// What the game's verifier (streaming, anchored on the player's onset) makes of GuitarSet when the expected note is
/// not the one played: a semitone or two off (a wrong fret), any other note (playing something else), an overtone of
/// the played note (a ringing low string "has" its octave and twelfth), and the note 250 ms later (not struck again).
/// Prints how each strictness and each candidate rule does, and where the features of true and wrong notes lie.
/// usage: dotnet run -c Release -- [root] [max takes] --study
/// </summary>
public static class Study
{
    /// <summary>RING=seconds: how far back the chart's notes count as still ringing (0 turns it off).</summary>
    private static readonly double Ring = double.TryParse(Environment.GetEnvironmentVariable("RING"), System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : Checks.DefaultRing;

    public static void Run(string root, int max)
    {
        // EVERY=n: every n-th take, for a quick comparison.
        var every = int.TryParse(Environment.GetEnvironmentVariable("EVERY"), out var e) ? e : 1;
        var names = GuitarSet.Names(root).Where((_, i) => i % every == 0).Take(max).ToArray();
        var bag = new ConcurrentBag<Row>();
        Parallel.ForEach(names, name => { foreach (var r in Checks.Extract(GuitarSet.Load(root, name), Ring)) bag.Add(r); });
        var all = bag.ToArray();
        Console.WriteLine($"{names.Length} takes, {all.Length} checks");
        var test = all.Where(r => r.Player is not ("00" or "01" or "02")).ToArray();
        var dev = all.Where(r => r.Player is "00" or "01" or "02").ToArray();
        var kinds = Checks.Kinds;

        foreach (var (label, filter) in new (string, Func<Row, bool>)[] { ("single", r => r.Size == 1), ("dyad", r => r.Size == 2), ("chord", r => r.Size >= 3) })
        {
            Console.WriteLine($"\n==== {label} (players 03-05; dev 00-02 in brackets)");
            var rows = test.Where(filter).ToArray();
            var devRows = dev.Where(filter).ToArray();
            Console.WriteLine("  " + "rule".PadRight(34) + string.Join("", kinds.Select(k => k.PadLeft(18))));
            Console.WriteLine("  " + "count".PadRight(34) + string.Join("", kinds.Select(k => rows.Count(r => r.Kind == k).ToString().PadLeft(18))));
            var size = label == "single" ? 1 : label == "dyad" ? 2 : 3;
            foreach (var (name, rule) in Rules(size))
            {
                var line = "  " + name.PadRight(34);
                foreach (var k in kinds)
                {
                    double Rate(Row[] rs) { var of = rs.Where(r => r.Kind == k).ToArray(); return of.Length == 0 ? double.NaN : 100.0 * of.Count(r => rule(r.F) == (k == "pos")) / of.Length; }
                    line += $"{Rate(rows),9:0.0} [{Rate(devRows),5:0.0}]".PadLeft(18);
                }
                Console.WriteLine(line);
            }
            // Quick passages: by the gap to the nearest other group, and what a refused true note failed.
            var th = DetectionPreset.Lenient.For(size);
            foreach (var (from, to) in new[] { (0.0, 0.12), (0.12, 0.18), (0.18, 0.25), (0.25, 0.4), (0.4, 99.0) })
            {
                var pos = rows.Where(r => r.Kind == "pos" && r.Gap >= from && r.Gap < to).ToArray();
                if (pos.Length == 0) continue;
                var missed = pos.Where(r => !th.Accept(r.F)).Select(r => r.F).ToArray();
                double Share(Func<NoteFeatures, bool> why) => missed.Length == 0 ? 0 : 100.0 * missed.Count(why) / missed.Length;
                double Reject(string kind) { var of = rows.Where(r => r.Kind == kind && r.Gap >= from && r.Gap < to).ToArray(); return of.Length == 0 ? double.NaN : 100.0 * of.Count(r => !th.Accept(r.F)) / of.Length; }
                Console.WriteLine($"  gap {from:0.00}-{to:0.00} s: {pos.Length,6} notes, lenient hit {100.0 * (pos.Length - missed.Length) / pos.Length:0.0} %, rejects other {Reject("other"):0.0} over {Reject("over"):0.0} | missed for: " +
                    $"attack {Share(f => !(f.Onset >= -th.Early && f.Onset <= th.Late || f.Salience - f.Before >= th.Rise || f.Strike >= th.Strike)):0} %, absolute {Share(f => f.Salience < th.Absolute):0} %, margin {Share(f => f.Salience - f.Neighbor < th.Margin):0} %, " +
                    $"relative {Share(f => f.Relative < th.Relative):0} %, sub {Share(f => !(f.Sub >= th.Sub || f.SubRise >= th.SubRise)):0} %, only sub {Share(f => (th with { Sub = -99 }).Accept(f)):0} %, only relative {Share(f => (th with { Relative = -99 }).Accept(f)):0} %, only attack {Share(f => (th with { Rise = -99 }).Accept(f)):0} %");
            }
            foreach (var rep in new[] { false, true })
            {
                var v = rows.Where(r => r.Kind == "pos" && r.Repeat == rep).Select(r => Math.Clamp(r.F.Fresh, -99, 99)).Order().ToArray();
                if (v.Length > 0) Console.WriteLine($"  pos repeat={rep} n={v.Length} Fresh:" + string.Join("", new[] { 0.01, 0.05, 0.1, 0.25, 0.5, 0.75 }.Select(q => $"{v[(int)(q * (v.Length - 1))],8:0.00}")));
                var w = rows.Where(r => r.Kind == "pos" && r.Repeat == rep).ToArray();
                if (w.Length > 0) Console.WriteLine($"     lenient accepts {100.0 * w.Count(r => DetectionPreset.Lenient.For(size).Accept(r.F)) / w.Length:0.0} %, quick share {100.0 * w.Count(r => r.Gap < 0.18) / w.Length:0} %");
            }
            foreach (var (fname, get) in new (string, Func<NoteFeatures, double>)[] { ("Relative", f => f.Relative), ("Sub", f => f.Sub), ("SubRise", f => f.SubRise), ("max(Sub,SubRise)", f => Math.Max(f.Sub, f.SubRise)), ("Margin", f => f.Salience - f.Neighbor), ("Salience", f => f.Salience), ("Rise", f => f.Salience - f.Before), ("Strike", f => f.Strike), ("Fresh", f => f.Fresh), ("|Onset|", f => Math.Abs(f.Onset)) })
            {
                Console.WriteLine($"  {fname}: percentiles 1 5 10 25 50 75 90 95 99");
                foreach (var k in kinds)
                {
                    var v = rows.Where(r => r.Kind == k).Select(r => get(r.F)).Where(x => !double.IsNaN(x)).Select(x => Math.Clamp(x, -99, 99)).Order().ToArray();
                    if (v.Length == 0) continue;
                    Console.WriteLine($"    {k,-10}" + string.Join("", new[] { 0.01, 0.05, 0.1, 0.25, 0.5, 0.75, 0.9, 0.95, 0.99 }.Select(q => $"{v[(int)(q * (v.Length - 1))],8:0.00}")));
                }
            }
        }
    }

    /// <summary>The rules compared: the library's presets; candidates are added here while tuning.</summary>
    private static IEnumerable<(string, Func<NoteFeatures, bool>)> Rules(int size)
    {
        foreach (var s in Enum.GetValues<Strictness>())
        {
            var t = DetectionPreset.Of(s).For(size);
            yield return (s.ToString(), f => t.Accept(f));
        }
        var l = DetectionPreset.Lenient.For(size);
        foreach (var x in (Environment.GetEnvironmentVariable("FRESH_AT") ?? "-10,-5,-2,0").Split(',').Select(double.Parse))
            yield return ($"Lenient, Fresh >= {x}", f => (l with { Fresh = x }).Accept(f));
    }
}
