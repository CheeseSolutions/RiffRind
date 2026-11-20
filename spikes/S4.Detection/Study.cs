using System.Collections.Concurrent;
using Fretbuzz.Analysis.Detection;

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
    public sealed record Row(string Player, string Style, string Kind, int Size, int Midi, NoteFeatures F);

    public static void Run(string root, int max)
    {
        var names = GuitarSet.Names(root).Take(max).ToArray();
        var bag = new ConcurrentBag<Row>();
        Parallel.ForEach(names, name => { foreach (var r in Extract(GuitarSet.Load(root, name))) bag.Add(r); });
        var all = bag.ToArray();
        Console.WriteLine($"{names.Length} takes, {all.Length} checks");
        var test = all.Where(r => r.Player is not ("00" or "01" or "02")).ToArray();
        var dev = all.Where(r => r.Player is "00" or "01" or "02").ToArray();
        string[] kinds = ["pos", "w1", "w2", "other", "over", "notstruck"];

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
            foreach (var (fname, get) in new (string, Func<NoteFeatures, double>)[] { ("Relative", f => f.Relative), ("Sub", f => f.Sub), ("SubRise", f => f.SubRise), ("max(Sub,SubRise)", f => Math.Max(f.Sub, f.SubRise)), ("Margin", f => f.Salience - f.Neighbor), ("Salience", f => f.Salience), ("Rise", f => f.Salience - f.Before), ("Strike", f => f.Strike), ("|Onset|", f => Math.Abs(f.Onset)) })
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
    }

    private static IEnumerable<Row> Extract(Take take)
    {
        var rate = take.Rate;
        var notes = take.Notes.Where(n => n.Duration >= 0.03).ToArray();
        var groups = new List<Expected[]>();
        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time < 0.06) j++;
            groups.Add(notes[i..j]);
            i = j;
        }
        var starts = groups.Select(g => g[0].Time).ToArray();
        var verifier = new NoteVerifier(rate, historySeconds: 6) { TimingWindow = 0.1 };
        var meaning = new Dictionary<long, (string Kind, int Midi, int Size)>();
        long id = 0;
        long S(double t) => (long)Math.Round(t * rate);
        // A pitch counts as sounding when a note of it was annotated shortly before or at the time: no fair negative.
        bool Sounding(int midi, double t) => notes.Any(n => n.Midi == midi && n.Time <= t + 0.1 && n.Time + Math.Max(n.Duration, 1.5) >= t - 0.1);
        int[] others = [-9, -8, -7, -6, -5, -4, -3, 3, 4, 5, 6, 7, 8, 9];
        for (var g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            var t = group[0].Time;
            var next = g + 1 < groups.Count ? S(starts[g + 1]) : long.MaxValue;
            var set = group.Select(n => n.Midi).Distinct().ToArray();
            verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, set));
            meaning[id++] = ("pos", -1, set.Length);
            void Negative(string kind, int m, int d)
            {
                if (set.Contains(m + d) || Sounding(m + d, t)) return;
                verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, [.. set.Select(x => x == m ? x + d : x)]));
                meaning[id++] = (kind, m + d, set.Length);
            }
            var pick = 0;
            foreach (var m in set)
            {
                foreach (var d in new[] { -2, -1, 1, 2 }) Negative(Math.Abs(d) == 1 ? "w1" : "w2", m, d);
                Negative("other", m, others[(g * 5 + pick) % others.Length]);
                Negative("other", m, others[(g * 5 + pick++ + 7) % others.Length]);
                Negative("over", m, 12);
                Negative("over", m, 19);
            }
            var later = t + 0.25;
            if (later + 0.1 < take.Audio.Length / (double)rate && starts.All(x => Math.Abs(x - later) > 0.2))
            {
                verifier.Expect(new ExpectedGroup(id, S(later), S(later), starts.Where(x => x > later).Select(S).DefaultIfEmpty(long.MaxValue).First(), set));
                meaning[id++] = ("notstruck", -1, set.Length);
            }
        }
        var verdicts = new List<Verdict>();
        for (var i = 0; i < take.Audio.Length; i += 512) verifier.Push(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), verdicts);
        verifier.Push(new float[rate / 2], verdicts);
        foreach (var v in verdicts)
        {
            var (kind, midi, size) = meaning[v.GroupId];
            if (midi >= 0 && v.Midi != midi) continue; // only the substituted note is the negative
            yield return new Row(take.Player, take.Style, kind, size, v.Midi, v.Features);
        }
    }
}
