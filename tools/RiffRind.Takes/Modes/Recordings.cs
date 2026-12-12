using RiffRind.Analysis.Detection;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Formats.Wav;
using RiffRind.Play;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

/// <summary>A plain recording (the record bar's DI is enough), as the modes that replay one read it.</summary>
internal static class Recording
{
    public static float[] ReadMono(string wav, out int rate)
    {
        var (samples, r) = WavFile.ReadMono(wav);
        rate = r;
        return samples;
    }
}

internal static class TranscribeMode
{
    public static readonly Mode Mode = new("--transcribe", """
        --transcribe <wav>
            What sounds after each attack of a plain recording (the chord guesser's notes), to see what was really
            played without a chart.
        """, [new("--transcribe")], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var audio = Recording.ReadMono(command.Positionals[0], out var rate);
        var guesser = new RiffRind.Analysis.ChordGuesser();
        var hop = rate / 100;
        var db = new double[audio.Length / hop];
        for (var i = 0; i < db.Length; i++)
        {
            double sq = 0;
            for (var k = 0; k < hop; k++) sq += audio[i * hop + k] * audio[i * hop + k];
            db[i] = 10 * Math.Log10(sq / hop + 1e-14);
        }
        var last = -100;
        var line = new System.Text.StringBuilder();
        for (var i = 3; i < db.Length; i++)
        {
            if (db[i] - Math.Min(db[i - 1], Math.Min(db[i - 2], db[i - 3])) < 8 || db[i] < -55 || i - last < 8) continue;
            last = i;
            var end = Math.Min(audio.Length, i * hop + hop + RiffRind.Analysis.ChordGuesser.Size);
            if (end < RiffRind.Analysis.ChordGuesser.Size) continue;
            guesser.Guess(audio.AsSpan(0, end), rate);
            line.Append($"{i * hop / (double)rate:0.0}:{string.Join("/", guesser.Notes.Take(3).Select(n => RiffRind.Music.Notes.Name(n)))}  ");
        }
        Console.WriteLine(line);
    }
}

internal static class FollowMode
{
    public static readonly Mode Mode = new("--follow", """
        --follow <DI wav> <song> [part] [--from <s>] [--list]
            Follows the chart through a plain recording without the game's clock: at every attack heard, is it the
            next charted note (or one of the two after it: a note may be skipped)? A take played as charted is followed
            nearly attack by attack; noodling is not. Per strictness. --from: attacks from this second of the recording.
            --list  attack by attack
        """, [new("--follow"), new("--from", 1), new("--list")], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var rest = command.Positionals;
        Run(rest[0], rest[1], rest.Length > 2 ? rest[2] : null, formats, command.Number("--from", 0), command.Has("--list"));
    }

    private static void Run(string wav, string songPath, string? trackName, IReadOnlyList<ISongFormat> formats, double from, bool list)
    {
        var song = SongArgument.Open(formats, songPath);
        var track = song.GuitarParts().FirstOrDefault(t => t.Name == trackName) ?? song.GuitarParts()[0];
        var chart = RiffRind.Charts.ChartFactory.Make(song, track);
        var audio = Recording.ReadMono(wav, out var rate);
        var groups = chart.Groups;
        // Attacks: the level jumping by 8 dB within 30 ms, at least 80 ms apart.
        var hop = rate / 100;
        var attacks = new List<long>();
        var db = new double[audio.Length / hop];
        for (var i = 0; i < db.Length; i++)
        {
            double sq = 0;
            for (var k = 0; k < hop; k++) sq += audio[i * hop + k] * audio[i * hop + k];
            db[i] = 10 * Math.Log10(sq / hop + 1e-14);
        }
        for (var i = 3; i < db.Length; i++)
        {
            if (db[i] - Math.Min(db[i - 1], Math.Min(db[i - 2], db[i - 3])) >= 8 && db[i] > -55 && (attacks.Count == 0 || i * hop - attacks[^1] > 0.08 * rate) && i * hop >= from * rate)
                attacks.Add((long)i * hop);
        }

        Console.WriteLine($"{Path.GetFileName(wav)}: {audio.Length / (double)rate:0.0} s, {attacks.Count} attacks; {song.Info.Title} / {track.Name}");
        string Name(NoteGroup g) => g.Unpitched ? "dead" : string.Join("+", g.Midis.Select(m => RiffRind.Music.Notes.Name(m)));
        foreach (var strictness in Enum.GetValues<Strictness>())
        {
            // Every attack against every candidate group, judged in one pass; then the walk through the chart.
            var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = DetectionPreset.Of(strictness) };
            const int ahead = 3, span = 200;
            for (var a = 0; a < attacks.Count; a++)
            {
                for (var g = 0; g < Math.Min(groups.Length, span); g++)
                    verifier.Expect(new ExpectedGroup((long)a * span + g, attacks[a], attacks[a], a + 1 < attacks.Count ? attacks[a + 1] : long.MaxValue, groups[g].Midis, track.CentOffset, groups[g].Unpitched ? GroupKind.Onset : GroupKind.Pitch));
            }

            var verdicts = new List<Verdict>();
            for (var i = 0; i < audio.Length; i += 512) verifier.Push(audio.AsSpan(i, Math.Min(512, audio.Length - i)), verdicts);
            verifier.Push(new float[rate], verdicts);
            var seen = new Dictionary<long, (int Seen, int Hits)>();
            foreach (var v in verdicts)
            {
                var (s0, h0) = seen.GetValueOrDefault(v.GroupId);
                seen[v.GroupId] = (s0 + 1, h0 + (v.Hit ? 1 : 0));
            }
            bool Played(int a, int g)
            {
                var (s0, h0) = seen.GetValueOrDefault((long)a * span + g);
                return s0 > 0 && NoteVerifier.Enough(h0, s0);
            }
            int at = 0, matched = 0, skipped = 0, extra = 0;
            var line = new System.Text.StringBuilder();
            for (var a = 0; a < attacks.Count && at < Math.Min(groups.Length, span); a++)
            {
                var found = -1;
                for (var g = at; g < Math.Min(at + ahead, Math.Min(groups.Length, span)) && found < 0; g++)
                    if (Played(a, g)) found = g;
                if (found < 0) { extra++; if (list) line.Append($"{attacks[a] / (double)rate:0.0}:-  "); continue; }
                skipped += found - at;
                matched++;
                if (list) line.Append($"{attacks[a] / (double)rate:0.0}:#{found} {Name(groups[found])}  ");
                at = found + 1;
            }
            Console.WriteLine($"  {strictness,-8} {matched} of {attacks.Count} attacks were the next charted note ({100.0 * matched / Math.Max(1, attacks.Count):0} %); reached note {at}, skipping {skipped}; {extra} attacks were something else");
            if (list) Console.WriteLine("    " + line);
        }
    }
}

internal static class WaitMode
{
    public static readonly Mode Mode = new("--wait", """
        --wait <DI wav> <song> [part] [--speed <x>] [--from <s>] [--list] [--strictness=lenient|normal|strict]
            Plays a plain recording through the practice mode's "wait for the right note" as the game does it (every
            attack judged against the next note to play), starting stopped at the first note from --from (chart
            seconds): how far it got, wrong attacks, where the song waited. Default: speed 1, lenient.
            --list  attack by attack
        """, [new("--wait"), new("--speed", 1), new("--from", 1), new("--list"), new("--strictness", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var rest = command.Positionals;
        Run(rest[0], rest[1], rest.Length > 2 ? rest[2] : null, formats, command.Number("--speed", 1),
            command.Number("--from", 0), command.Has("--list"), Enum.Parse<Strictness>(command.Value("--strictness") ?? "Lenient", true));
    }

    private static void Run(string wav, string songPath, string? trackName, IReadOnlyList<ISongFormat> formats, double speed, double from, bool list, Strictness strictness)
    {
        var song = SongArgument.Open(formats, songPath);
        var track = song.GuitarParts().FirstOrDefault(t => t.Name == trackName) ?? song.GuitarParts()[0];
        var chart = RiffRind.Charts.ChartFactory.Make(song, track);
        var audio = Recording.ReadMono(wav, out var rate);
        Console.WriteLine($"{Path.GetFileName(wav)}: {audio.Length / (double)rate:0.0} s; {song.Info.Title} / {track.Name} ({string.Join(", ", song.GuitarParts().Select(t => t.Name))}), {strictness}, speed {speed}, from {from:0.00} s");
        var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = DetectionPreset.Of(strictness) };
        var groups = chart.Groups;
        var notes = AudioNoteJudge.FollowNotes(chart);
        var first = 0;
        while (first < groups.Length && groups[first].Time < from - 0.01) first++;
        // As the game: every attack judged against the next note to play; the song (simulated from the recording's
        // clock) plays on up to that note and waits there, starting stopped at the first one.
        verifier.Follow(notes, first, groups.Length, track.CentOffset);
        int next = first, stops = 1, wrong = 0;
        var waiting = true;
        long resumeSample = 0, heldSince = 0, attackKey = -1, attackGroup = -1;
        int seen = 0, hits = 0;
        double resumeChart = groups[first].Time, waitedSeconds = 0;
        var verdicts = new List<Verdict>();
        string Name(int k) => groups[k].Unpitched ? "dead" : string.Join("+", groups[k].Midis.Select(m => RiffRind.Music.Notes.Name(m)));
        for (var pos = 0; pos < audio.Length; pos += 512)
        {
            verdicts.Clear();
            verifier.Push(audio.AsSpan(pos, Math.Min(512, audio.Length - pos)), verdicts);
            foreach (var v in verdicts)
            {
                if (v.Attack < 0 || v.Kind != VerdictKind.Attack) continue;
                if (v.Attack != attackKey || v.GroupId != attackGroup) { (attackKey, attackGroup, seen, hits) = (v.Attack, v.GroupId, 0, 0); }
                seen++;
                if (v.Hit) hits++;
                if (seen < (v.Midi < 0 ? 1 : Math.Max(1, v.GroupSize))) continue;
                var played = v.Midi < 0 ? hits > 0 : NoteVerifier.Enough(hits, seen);
                var at = v.Attack / (double)rate;
                if (!played)
                {
                    wrong++;
                    if (list) Console.WriteLine($"  {at,6:0.00} s  wrong attack for #{v.GroupId} {Name((int)v.GroupId)} ({hits}/{seen})  {v.Features}");
                    continue;
                }
                if (list) Console.WriteLine($"  {at,6:0.00} s  played #{v.GroupId} {Name((int)v.GroupId)} (chart {groups[v.GroupId].Time:0.00}){(waiting ? $", the song waited {(pos - heldSince) / (double)rate:0.0} s" : "")}");
                next = (int)v.GroupId + 1;
                if (waiting)
                {
                    waitedSeconds += (pos - heldSince) / (double)rate;
                    waiting = false;
                    resumeSample = pos;
                    resumeChart = groups[(int)v.GroupId].Time;
                }
            }
            if (!waiting && next < groups.Length)
            {
                var chartTime = resumeChart + (pos - resumeSample) / (double)rate * speed;
                if (chartTime >= groups[next].Time + PlayDetection.WaitGrace * speed)
                {
                    waiting = true;
                    stops++;
                    heldSince = pos;
                    if (list) Console.WriteLine($"  {pos / (double)rate,6:0.00} s  waits at #{next} {Name(next)} (chart {groups[next].Time:0.00})");
                }
            }
        }
        Console.WriteLine($"  reached note {next} of {groups.Length} (chart {groups[Math.Min(next, groups.Length - 1)].Time:0.0} s): {next - first} played, {wrong} wrong attacks, {stops} stops, {waitedSeconds:0.0} s waiting; noise floor {verifier.NoiseFloor:0.00000}");
    }
}
