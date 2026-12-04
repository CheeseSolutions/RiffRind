using System.Globalization;
using Fretbuzz.Songs.Library;
using Fretbuzz.Charts;
using Fretbuzz.Charts.Keyboard.Hands;

using Fretbuzz.Music;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;

/// <summary>
/// <c>--keys ... --fingering</c>: the keyboard's fingering plan listed and measured (docs/keyboard-hands.md): a
/// song's part, a list of songs, or the PIG dataset's files.
/// </summary>
internal static class KeysFingering
{
    private static HandSize? Size(CommandLine command) => command.Value("--hand") is { } hand ? Enum.Parse<HandSize>(hand, ignoreCase: true) : null;
    private static string Percent(int same, int of) => of == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{100.0 * same / of:0.0} % of {of}");

    public static void Run(CommandLine command, Song song, string? partName)
    {
        // (Any part: a guitar's is played on the keys by its pitches.)
        var part = song.Parts.FirstOrDefault(p => p.Name == partName) ?? song.Parts.OfType<KeyboardPart>().FirstOrDefault() ?? song.Parts[0];
        var chart = ChartFactory.Make(song, part);
        var plan = KeyFingering.Plan(chart, Size(command));
        var sounds = chart.Sounds;
        var keyboard = part as KeyboardPart;
        var (hands, written) = keyboard is null ? (new KeyHand[sounds.Length], new byte[sounds.Length]) : KeyFingeringReport.Written(keyboard);
        Console.WriteLine($"{song.Info.Title} / {part.Name}: {sounds.Length} notes, {hands.Count(h => h != KeyHand.None)} with a hand written, {written.Count(f => f > 0)} with a finger written, pedal down {keyboard?.Pedal.Count ?? 0} times");
        foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
            Console.WriteLine($"  {hand}: {plan.Hands.Count(h => h == hand)} notes, fingers 1-5: {string.Join(" ", Enumerable.Range(1, 5).Select(f => Enumerable.Range(0, sounds.Length).Count(i => plan.Hands[i] == hand && plan.Fingers[i] == f)))}");
        if (command.Has("--list"))
        {
            var blind = written.Any(f => f > 0) ? KeyFingering.Plan(chart, Size(command), useWritten: false) : null;
            double from = command.Number("--from", 0), to = command.Number("--to", 1e9);
            foreach (var line in KeyFingeringReport.Listing(sounds, plan, blind, from, to)) Console.WriteLine(line);
        }
        // --motion t1,t2,...: where the plan has each hand at those moments (presence, home, and per finger its key,
        // how far down it has it, and the note's written end).
        if (command.Value("--motion") is { } moments)
        {
            var motion = new KeyHandMotion(sounds, plan);
            var pose = new KeyHandPose();
            foreach (var time in moments.Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture)))
                foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
                {
                    motion.At(time, hand, ref pose);
                    var line = string.Create(CultureInfo.InvariantCulture, $"  {time,8:0.000} {hand,-5} presence {pose.Presence:0.00} home {pose.Home / Fretbuzz.Music.Keyboard.KeyLayout.WhiteMm:0.0}");
                    for (var d = 0; d < 5; d++) line += string.Create(CultureInfo.InvariantCulture, $" | {d + 1}: {(pose[d].Key >= 0 ? Notes.Name(pose[d].Key) : "-")} press {pose[d].Press:0.0} lift {pose[d].Lift:0}");
                    Console.WriteLine(line);
                }
            foreach (var i in Enumerable.Range(0, sounds.Length).Where(i => sounds[i].End > sounds[i].Time + 2).Take(8))
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  long: {sounds[i].Time:0.00} {sounds[i].Length:0.00} s"));
        }
        if (command.Has("--score")) Print(KeyFingeringReport.Score(sounds, hands, written, keyboard?.Pedal, Size(command)));
        if (command.Has("--lint")) Print(KeyFingeringReport.Lint(sounds, plan), sounds.Length, command.Has("--list"));
    }

    private static void Print(KeyFingeringReport.Agreement score) =>
        Console.WriteLine($"  planned without the written fingers, the plan gives the written one for {Percent(score.Same, score.Notes)} notes (left {Percent(score.LeftSame, score.LeftNotes)}, right {Percent(score.RightSame, score.RightNotes)})");

    private static void Print(Dictionary<string, List<double>> lint, int notes, bool list)
    {
        foreach (var (kind, times) in lint)
            Console.WriteLine($"  lint: {times.Count,5} {kind}{(list && times.Count > 0 ? ": " + string.Join(" ", times.Take(40).Select(t => t.ToString("0.00", CultureInfo.InvariantCulture))) : "")}");
    }

    public static void Sample(CommandLine command, string[] files, Fretbuzz.Songs.Library.ISongFormat[] formats)
    {
        var total = new KeyFingeringReport.Agreement();
        var lint = new Dictionary<string, List<double>>();
        var notes = 0;
        foreach (var path in files)
        {
            if (!File.Exists(path)) { Console.WriteLine($"  missing: {path}"); continue; }
            var song = formats.OpenAsPlayed(path);
            foreach (var part in song.Parts.OfType<KeyboardPart>())
            {
                var chart = ChartFactory.Make(song, part);
                var (hands, written) = KeyFingeringReport.Written(part);
                var score = KeyFingeringReport.Score(chart.Sounds, hands, written, part.Pedal, Size(command));
                total += score;
                notes += chart.Sounds.Length;
                var found = KeyFingeringReport.Lint(chart.Sounds, KeyFingering.Plan(chart, Size(command), useWritten: false));
                foreach (var (kind, times) in found) (lint.TryGetValue(kind, out var all) ? all : lint[kind] = []).AddRange(times);
                Console.WriteLine($"{song.Info.Title} / {part.Name}: {chart.Sounds.Length} notes, written fingers matched {Percent(score.Same, score.Notes)}, lint {found.Sum(f => f.Value.Count)}");
            }
        }
        Console.WriteLine($"in all: {notes} notes");
        Print(total);
        Print(lint, notes, false);
    }

    /// <summary>
    /// The PIG dataset's fingering files (<c>NNN-K_fingering.txt</c>, piece NNN fingered by pianist K; one note a line:
    /// id, onset, offset, spelled pitch, velocities, channel (0 right hand, 1 left), finger (negative: left hand;
    /// <c>a_b</c>: changed on the held key, the first counts)). Per piece the plan's match with each pianist: the
    /// mean (the paper's M_gen) and the best (M_high).
    /// </summary>
    public static void Pig(CommandLine command, string folder)
    {
        var pieces = Directory.GetFiles(folder, "*_fingering.txt").GroupBy(f => Path.GetFileName(f).Split('-')[0]).OrderBy(g => g.Key);
        double general = 0, high = 0;
        var count = 0;
        foreach (var piece in pieces)
        {
            var shares = new List<double>();
            foreach (var file in piece)
            {
                var rows = File.ReadLines(file).Where(l => l.Length > 0 && !l.StartsWith("//")).Select(l => l.Split('\t')).Where(c => c.Length >= 8)
                    .Select(c => (On: double.Parse(c[1], CultureInfo.InvariantCulture), Off: double.Parse(c[2], CultureInfo.InvariantCulture), Pitch: Pitch(c[3]),
                        Hand: c[6] == "0" ? KeyHand.Right : KeyHand.Left, Finger: (byte)Math.Abs(int.Parse(c[7].Split('_')[0], CultureInfo.InvariantCulture))))
                    .OrderBy(r => r.On).ThenBy(r => r.Pitch).ToArray();
                PartNote[] sounds = [.. rows.Select(r => new PartNote(r.On, Math.Max(0.02, r.Off - r.On)) { Pitch = r.Pitch, Attack = r.Pitch })];
                shares.Add(KeyFingeringReport.Score(sounds, [.. rows.Select(r => r.Hand)], [.. rows.Select(r => r.Finger)], null, Size(command)).Share);
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{piece.Key}: {shares.Count} fingerings, mean {100 * shares.Average():0.0} %, best {100 * shares.Max():0.0} %"));
            (general, high, count) = (general + shares.Average(), high + shares.Max(), count + 1);
        }
        if (count > 0) Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{count} pieces: M_gen {100 * general / count:0.0} %, M_high {100 * high / count:0.0} % (the paper: pianists 71.4 / 79.1, its best model 64.5 / 71.0, a rule-based search 56.7 / 62.4)"));
    }

    /// <summary>A spelled pitch (C4, Bb3, F#5) as a MIDI number, middle C being C4.</summary>
    private static int Pitch(string name)
    {
        var at = 1;
        var pitch = "C D EF G A B".IndexOf(char.ToUpperInvariant(name[0]));
        for (; at < name.Length && name[at] is '#' or 'b'; at++) pitch += name[at] == '#' ? 1 : -1;
        return pitch + 12 * (int.Parse(name[at..], CultureInfo.InvariantCulture) + 1);
    }
}
