using System.Globalization;
using RiffRind.Charts;
using RiffRind.Charts.Keyboard.Hands;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;
using RiffRind.Songs.Library;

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
            {
                foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
                {
                    motion.At(time, hand, ref pose);
                    var line = string.Create(CultureInfo.InvariantCulture, $"  {time,8:0.000} {hand,-5} presence {pose.Presence:0.00} home {pose.Home / RiffRind.Music.Keyboard.KeyLayout.WhiteMm:0.0}");
                    for (var d = 0; d < 5; d++) line += string.Create(CultureInfo.InvariantCulture, $" | {d + 1}: {(pose[d].Key >= 0 ? Notes.Name(pose[d].Key) : "-")} press {pose[d].Press:0.0} lift {pose[d].Lift:0}");
                    Console.WriteLine(line);
                }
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

    public static void Sample(CommandLine command, string[] files, RiffRind.Songs.Library.ISongFormat[] formats)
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
}
