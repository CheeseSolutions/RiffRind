using RiffRind.Analysis.Detection;

namespace RiffRind.Detection.Benchmark;

/// <summary>One judged note of the benchmark: what was asked (<see cref="Kind"/>) and what the verifier measured.</summary>
/// <param name="Kind">
/// "pos" the note as played (should be accepted); the rest should be rejected: "w1"/"w2" the pitch a semitone or two
/// off (a wrong fret), "other" 3 to 9 semitones off (playing something else), "over" an octave or twelfth above (a
/// ringing low string has these as partials), "notstruck" the same notes 250 ms later with nothing played near,
/// "rings" a note of the groups just before (still ringing, not played again) at the next group's attack: a note the
/// player skipped in an arpeggio.
/// </param>
/// <param name="Gap">Seconds to the nearest other group: how quick the passage is.</param>
public sealed record Row(string Player, string Style, string Kind, int Size, int Midi, NoteFeatures F, double Gap = 99, bool Repeat = false);

/// <summary>
/// Turns an annotated take into checks and runs them through the game's verifier as the game does (streaming,
/// anchored on the player's onset within 100 ms, told which chart notes rang just before). The accuracy tests and
/// `tools/spikes/S4.Detection --study` share it, so a number in the baseline means the same in both.
/// </summary>
public static class Checks
{
    /// <summary>
    /// How far back the chart's notes are passed as still ringing (<see cref="ExpectedGroup.Ringing"/>), in seconds.
    /// 0: not at all, which is what the game does. Measured on 2026-11-20 (every fourth GuitarSet take, lenient,
    /// single notes): 1 s accepts 1.2 points more true notes (2.5 in quick passages) but rejects 5 points fewer other
    /// notes and 6 fewer overtones, so it was not adopted.
    /// </summary>
    public const double DefaultRing = 0;

    public static readonly string[] Kinds = ["pos", "w1", "w2", "other", "over", "notstruck", "rings"];
    public static readonly (string Name, Func<Row, bool> Is)[] Sizes = [("single", r => r.Size == 1), ("dyad", r => r.Size == 2), ("chord", r => r.Size >= 3)];

    /// <summary>
    /// Percent of right decisions per "strictness/size/kind" (accepted for "pos", rejected for the rest), plus
    /// "strictness/size/pos-quick": true notes less than 0.18 s from their neighbour. Kinds without checks are left out.
    /// </summary>
    public static SortedDictionary<string, double> Rates(IReadOnlyCollection<Row> rows)
    {
        var rates = new SortedDictionary<string, double>(StringComparer.Ordinal);
        // "Wait": practice waiting for the note (ExpectedGroup.Deliberate), which also needs an attack of its own.
        var presets = Enum.GetValues<Strictness>().Select(s => (s.ToString(), DetectionPreset.Of(s), false)).Append(("Wait", DetectionPreset.Normal.Deliberate, true));
        foreach (var (name, preset, struck) in presets)
        {
            foreach (var (size, isSize) in Sizes)
            {
                var th = preset.For(size == "single" ? 1 : size == "dyad" ? 2 : 3);
                var ofSize = rows.Where(isSize).ToArray();
                bool Accepted(Row r) => th.Accept(r.F) && (!struck || Math.Abs(r.F.Onset) <= 0.1);
                void Add(string kind, Row[] of, bool accept)
                {
                    if (of.Length >= 20) rates[$"{name}/{size}/{kind}"] = Math.Round(100.0 * of.Count(r => Accepted(r) == accept) / of.Length, 1);
                }
                foreach (var kind in Kinds) Add(kind, [.. ofSize.Where(r => r.Kind == kind)], kind == "pos");
                Add("pos-quick", [.. ofSize.Where(r => r.Kind == "pos" && r.Gap < 0.18)], true);
            }
        }

        return rates;
    }

    public static IEnumerable<Row> Extract(Take take, double ring = DefaultRing)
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
        var meaning = new Dictionary<long, (string Kind, int Midi, int Size, double Gap)>();
        var groupTimes = new List<double>();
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
            // The shorter of the gaps to the groups before and after: how quick the passage is.
            var gap = Math.Min(g > 0 ? t - starts[g - 1] : 99, g + 1 < groups.Count ? starts[g + 1] - t : 99);
            // What a chart would tell the game: the notes of the groups just before.
            int[] ringing = [.. groups.Take(g).Where(x => x[0].Time > t - ring).SelectMany(x => x).Select(n => n.Midi).Distinct().Where(m => !set.Contains(m))];
            verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, set) { Ringing = ringing });
            while (groupTimes.Count <= id) groupTimes.Add(t);
            meaning[id++] = ("pos", -1, set.Length, gap);
            void Negative(string kind, int m, int d)
            {
                if (set.Contains(m + d) || Sounding(m + d, t)) return;
                verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, [.. set.Select(x => x == m ? x + d : x)]) { Ringing = [.. ringing.Where(x => x != m + d)] });
                meaning[id++] = (kind, m + d, set.Length, gap);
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
            // A note from the 0.65 s before that isn't struck again near now: it may ring, but it wasn't played now.
            var skipped = groups.Take(g).Where(x => x[0].Time > t - 0.65).SelectMany(x => x).Select(n => n.Midi).Distinct()
                .Where(m => !set.Contains(m) && !notes.Any(n => n.Midi == m && Math.Abs(n.Time - t) < 0.15)).ToArray();
            if (skipped.Length > 0)
            {
                var m = skipped[g % skipped.Length];
                var swap = set[g % set.Length];
                verifier.Expect(new ExpectedGroup(id, S(t), S(group[^1].Time), next, [.. set.Select(x => x == swap ? m : x)]) { Ringing = [.. ringing.Where(x => x != m)] });
                meaning[id++] = ("rings", m, set.Length, gap);
            }
            var later = t + 0.25;
            if (later + 0.1 < take.Audio.Length / (double)rate && starts.All(x => Math.Abs(x - later) > 0.2))
            {
                verifier.Expect(new ExpectedGroup(id, S(later), S(later), starts.Where(x => x > later).Select(S).DefaultIfEmpty(long.MaxValue).First(), set));
                meaning[id++] = ("notstruck", -1, set.Length, 99);
            }
        }
        var verdicts = new List<Verdict>();
        for (var i = 0; i < take.Audio.Length; i += 512) verifier.Push(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), verdicts);
        verifier.Push(new float[rate / 2], verdicts);
        foreach (var v in verdicts)
        {
            var (kind, midi, size, gap) = meaning[v.GroupId];
            if (midi >= 0 && v.Midi != midi) continue; // only the substituted note is the negative
            var t = v.GroupId < groupTimes.Count ? groupTimes[(int)v.GroupId] : 0;
            var repeat = notes.Any(n => n.Midi == v.Midi && n.Time < t - 0.03 && n.Time > t - 0.65);
            yield return new Row(take.Player, take.Style, kind, size, v.Midi, v.Features, gap, repeat);
        }
    }
}
