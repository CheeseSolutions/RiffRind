using RiffRind.Analysis.Detection;
using RiffRind.Charts;
using RiffRind.Play;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

internal static class ReplayMode
{
    public static readonly Mode Mode = new(null, """
        [takes folder or take.json] [--misses] [--false] [--omitted] [--levels] [--fresh=<dB>]
            Replays takes recorded in the game (the pause menu's detection take: a WAV with a .json beside it;
            default folder ~/Music/RiffRind/Takes) through note detection, as if played live, and reports per
            technique: how many played notes each strictness accepts, and how many wrong pitches it rejects (the
            expected pitch moved ±1/±2 semitones, a bend checked unbent, a slide checked at its start fret, a note
            that only rings on). The positives assume the take was played as charted.
            --misses   lists the played notes the normal rules missed, to check by ear
            --false    lists the wrong pitches the lenient rules accepted
            --omitted  the takes skipped the techniques on purpose (no bends or slides, notes muted early): their holds should fail
            --levels   how loud played notes are over the noise floor and how many had their own detected onset
            --fresh    tries a Fresh threshold on every group size (Thresholds.Fresh) instead of the preset's
        """, [new("--misses"), new("--false"), new("--omitted"), new("--levels"), new("--fresh", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var files = Take.Files(command);
        if (files.Length == 0) return;
        var showMisses = command.Has("--misses");
        var showFalse = command.Has("--false");   // wrong pitches that were accepted
        // The takes skipped the techniques on purpose (no bends or slides, notes muted early): their holds should fail.
        var omitted = command.Has("--omitted");
        var fresh = command.Number("--fresh");
        var all = new Dictionary<Strictness, List<Check>>();
        foreach (var s in Enum.GetValues<Strictness>()) all[s] = [];
        foreach (var file in files)
        {
            var take = Take.Load(file, formats);
            if (take is null) continue;
            Console.WriteLine($"{Path.GetFileName(file)}: {take.Title} / {take.Track.Name}, {take.Audio.Length / (double)take.Rate:0} s, charted {take.From:0.0}-{take.To:0.0} s");
            foreach (var s in Enum.GetValues<Strictness>())
            {
                var checks = Replay(take, s, omitted, fresh);
                all[s].AddRange(checks);
                if (showFalse && s == Strictness.Lenient)
                {
                    foreach (var c in checks.Where(c => !c.Positive && c.Hit).Take(60))
                        Console.WriteLine($"    accepted wrong {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.Negative} {c.What} {c.Midi:0.0}  {c.Features}");
                }

                if (showMisses && s == Strictness.Normal)
                {
                    foreach (var c in checks.Where(c => c.Positive && !c.Hit).Take(60))
                        Console.WriteLine($"    missed {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.What}  {c.Features}");
                }
            }
        }

        // --levels: how loud played notes are over the noise floor and how many had their own detected onset (what the
        // practice mode's "wait for the right note" asks of the note that releases the song).
        if (command.Has("--levels"))
        {
            var played = all[Strictness.Lenient].Where(c => c.Positive && !c.Category.StartsWith("hold") && double.IsFinite(c.Level)).ToArray();
            foreach (var category in played.Select(c => c.Category).Distinct().Order())
            {
                var levels = played.Where(c => c.Category == category).Select(c => c.Level).Order().ToArray();
                double P(double q) => levels[(int)Math.Clamp(q * (levels.Length - 1), 0, levels.Length - 1)];
                var onsets = played.Count(c => c.Category == category && Math.Abs(c.Onset) <= 0.1);
                Console.WriteLine($"  {category,-12} {levels.Length,5} notes, dB over noise: 1 % {P(0.01):0.0}  5 % {P(0.05):0.0}  10 % {P(0.1):0.0}  50 % {P(0.5):0.0} | own onset within 100 ms {Percent(onsets, levels.Length)}");
            }
        }

        foreach (var (s, checks) in all)
        {
            Console.WriteLine($"\n== {s}");
            foreach (var category in checks.Select(c => c.Category).Distinct().Order())
            {
                var c = checks.Where(x => x.Category == category).ToArray();
                var pos = c.Where(x => x.Positive).ToArray();
                var line = $"  {category,-14} played {pos.Length,5}: accepted {Percent(pos.Count(x => x.Hit), pos.Length)}";
                foreach (var neg in c.Where(x => !x.Positive).GroupBy(x => x.Negative).OrderBy(g => g.Key))
                    line += $" | rejects {neg.Key} {Percent(neg.Count(x => !x.Hit), neg.Count())} of {neg.Count()}";
                Console.WriteLine(line);
            }
        }
    }

    // --fresh=dB: tries a Fresh threshold on every group size (Thresholds.Fresh) instead of the preset's.
    private static DetectionPreset Tried(DetectionPreset p, double? fresh) =>
        fresh is { } x
            ? p with { Single = p.Single with { Fresh = x }, Dyad = p.Dyad with { Fresh = x }, Chord = p.Chord with { Fresh = x } }
            : p;

    private static string Percent(int n, int of) => of == 0 ? "  -  " : $"{100.0 * n / of,5:0.0} %";

    private static List<Check> Replay(Take take, Strictness strictness, bool omitted, double? fresh)
    {
        var chart = take.Chart;
        var rate = take.Rate;
        var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = Tried(DetectionPreset.Of(strictness), fresh), KnownNoiseFloor = take.NoiseRms };
        var meaning = new Dictionary<long, Check>();
        var holdMeaning = new Dictionary<long, Check>();
        long id = 0;
        var cents = chart.Part.CentOffset + take.TuningOffset;
        bool Inside(double t) => t >= take.From + 0.2 && t <= take.To;

        for (var g = 0; g < chart.Groups.Length; g++)
        {
            var group = chart.Groups[g];
            if (!Inside(group.Time)) continue;
            var start = take.SampleAt(group.Time);
            var next = g + 1 < chart.Groups.Length ? take.SampleAt(chart.Groups[g + 1].Time) : long.MaxValue;
            var size = group.Unpitched ? "dead notes" : group.Midis.Length switch { 1 => "single", 2 => "dyad", _ => "chord" };
            var harmonic = Enumerable.Range(group.First, group.Count).Any(i => chart.GroupOfNote[i] == g && chart.Notes[i].Has(Technique.Harmonic));
            var category = harmonic ? "harmonic" : size;
            verifier.Expect(AudioNoteJudge.Expected(chart, g, start, next, cents));
            foreach (var m in group.Midis) meaning[Key(g, m)] = new Check(group.Time, category, true, "", $"{RiffRind.Music.Notes.Name(m)}");
            if (group.Unpitched) { meaning[Key(g, -1)] = new Check(group.Time, category, true, "", "dead"); continue; }
            // A note that still rings from just before, asked for while another string is plucked: the player skipped it.
            if (group.Midis.Length == 1)
            {
                for (var p = g - 1; p >= 0 && chart.Groups[p].Time > group.Time - 0.65; p--)
                {
                    var prior = chart.Groups[p];
                    if (prior.Unpitched || prior.Midis.Length != 1 || group.Midis.Contains(prior.Midis[0])) continue;
                    var gid = 1_000_000 + id++;
                    verifier.Expect(new ExpectedGroup(gid, start, start, next, prior.Midis, cents));
                    meaning[Key(gid, prior.Midis[0])] = new Check(group.Time, category, false, "rings", "");
                    break;
                }
            }
            // Wrong pitches: one note of the group moved. Ids above the real groups'.
            foreach (var m in group.Midis)
            {
                foreach (var d in new[] { -2, -1, 1, 2 })
                {
                    if (group.Midis.Contains(m + d)) continue;
                    var gid = 1_000_000 + id++;
                    verifier.Expect(new ExpectedGroup(gid, start, start, next, [.. group.Midis.Select(x => x == m ? x + d : x)], cents));
                    meaning[Key(gid, m + d)] = new Check(group.Time, category, false, Math.Abs(d) == 1 ? "±1" : "±2", "");
                }
            }
        }

        for (var h = 0; h < chart.Holds.Length; h++)
        {
            var hold = chart.Holds[h];
            if (!Inside(hold.Time)) continue;
            var at = take.SampleAt(hold.Time);
            var note = chart.Notes[hold.Note];
            var category = $"hold {hold.Kind.ToString().ToLowerInvariant()}";
            var what = $"string {note.String} fret {note.Fret}";
            void Add(double midi, bool positive, string negative)
            {
                var hid = id++;
                verifier.Expect(new ExpectedHold(hid, hold.Group, at, midi, hold.Others, cents));
                holdMeaning[hid] = new Check(hold.Time, category, positive, negative, what) { Midi = midi };
            }
            if (omitted && hold.Kind != HoldKind.Tie) { Add(hold.Midi, false, "omitted"); continue; }
            Add(hold.Midi, true, "");
            foreach (var d in new[] { -2, -1, 1, 2 })
                if (!hold.Others.Contains((int)Math.Round(hold.Midi + d))) Add(hold.Midi + d, false, Math.Abs(d) == 1 ? "±1" : "±2");
            var played = chart.Part.Pitch(note);
            if (hold.Kind is HoldKind.Bend or HoldKind.Slide or HoldKind.Bar && Math.Abs(played - hold.Midi) >= 0.75)
                Add(played, false, hold.Kind switch { HoldKind.Bend => "unbent", HoldKind.Bar => "not with the bar", _ => "not slid" });
        }

        var verdicts = new List<Verdict>();
        var audio = take.Audio;
        for (var i = 0; i < audio.Length; i += 512) verifier.Push(audio.AsSpan(i, Math.Min(512, audio.Length - i)), verdicts);
        verifier.Push(new float[rate], verdicts);
        var checks = new List<Check>();
        foreach (var v in verdicts)
        {
            var found = v.Kind == VerdictKind.Hold ? holdMeaning.TryGetValue(v.GroupId, out var c) : meaning.TryGetValue(Key(v.GroupId, v.Midi), out c);
            if (found) checks.Add(c! with { Hit = v.Hit, Features = v.Features.ToString(), Level = v.Features.Level, Onset = v.Features.Onset, Strike = v.Features.Strike });
        }
        return checks;
    }

    private static long Key(long group, int midi) => group * 256 + midi + 1;

    private sealed record Check(double Time, string Category, bool Positive, string Negative, string What)
    {
        public double Midi { get; init; }
        public bool Hit { get; init; }
        public string Features { get; init; } = "";
        public double Level { get; init; }
        public double Onset { get; init; } = double.MaxValue;
        public double Strike { get; init; }
    }
}
