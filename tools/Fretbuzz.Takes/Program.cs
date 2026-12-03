// Replays takes recorded in the Play tab ("record take") through note detection, as if played live, and reports
// per technique: how many played notes each strictness accepts, and how many wrong pitches it rejects (the expected
// pitch moved ±1/±2 semitones, a bend checked unbent, a slide checked at its start fret).
// The positives assume the take was played as charted; the misses are listed so you can check them by ear.
// usage: dotnet run -c Release --project tools/Fretbuzz.Takes -- [takes folder or .json] [--misses] [--false] [--omitted]
using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Play.Takes;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Formats.All;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Music;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

var target = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Takes");
var showMisses = args.Contains("--misses");
var showFalse = args.Contains("--false");   // wrong pitches that were accepted
// The takes skipped the techniques on purpose (no bends or slides, notes muted early): their holds should fail.
var omitted = args.Contains("--omitted");
var files = File.Exists(target) ? [target] : Directory.Exists(target) ? Directory.GetFiles(target, "*.json").Order().ToArray() : [];
if (args.Contains("--dump"))
{
    var formatsForDump = StandardFormats.Songs(RocksmithKeys.DefaultPath);
    Dump.Run(args.SkipWhile(a => a != "--dump").Skip(1).TakeWhile(a => !a.StartsWith("--")), f => formatsForDump.OpenAsPlayed(f), Console.Out);
    return;
}
if (files.Length == 0 && !args.Contains("--fingering") && !args.Contains("--keys")) { Console.WriteLine($"No takes in {target}"); return; }
var formats = StandardFormats.Songs(RocksmithKeys.DefaultPath);

// --open-strings: what the open string detector (guitar navigation, ADR 0013) makes of the takes: how many charted
// single open-string notes it names, and how often other playing presses a "button".
if (args.Contains("--open-strings"))
{
    foreach (var file in files)
        if (Take.Load(file, formats) is { } t) OpenStrings(t, Path.GetFileName(file), args.Contains("--list"));
    return;
}

// --index <folder> [count]: builds the Learn index's facts (docs/learn.md §7) for the songs in a folder, timing the
// import and the facts apart, and prints what each part's sections hold in short.
if (args.Contains("--index"))
{
    var rest = args.SkipWhile(a => a != "--index").Skip(1).ToArray();
    var folder = rest[0];
    var limit = rest.Length > 1 && int.TryParse(rest[1], out var l) ? l : int.MaxValue;
    var songFiles = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => formats.Any(x => x.Accepts(f))).OrderBy(f => f).Take(limit).ToArray();
    var import = new System.Diagnostics.Stopwatch();
    var facts = new System.Diagnostics.Stopwatch();
    var failed = 0;
    var verbose = limit <= 10;
    foreach (var file in songFiles)
    {
        try
        {
            import.Start();
            var songs = formats.Import(file, []);
            import.Stop();
            foreach (var song in songs)
            {
                facts.Start();
                var f = Fretbuzz.Learn.Index.SongFacts.Of(song);
                facts.Stop();
                if (!verbose) continue;
                Console.WriteLine($"{song.Info.Artist} – {song.Info.Title} ({f.Bpm:0} bpm)");
                foreach (var part in f.Parts)
                {
                    Console.WriteLine($"  {part.Name} [{string.Join(' ', part.Tuning)}]");
                    foreach (var s in part.Sections)
                        Console.WriteLine($"    {s.Name,-12} {s.Key,-10} {s.NotesPerSecond,4:0.0}/s frets {s.LowFret}-{s.HighFret} chords {string.Join(' ', s.ChordNames)} | {s.Progression} | " +
                            string.Join(", ", s.Counts.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}")) +
                            (s.Scales.Count > 0 ? " | " + string.Join(", ", s.Scales.Select(x => $"{x.Name} {x.Seconds:0}s")) : ""));
                }
            }
        }
        catch (Exception e)
        {
            import.Stop();
            facts.Stop();
            failed++;
            if (verbose) Console.WriteLine($"{Path.GetFileName(file)}: {e.Message}");
        }
    }
    Console.WriteLine($"{songFiles.Length} files ({failed} failed): import {import.Elapsed.TotalSeconds:0.0} s, facts {facts.Elapsed.TotalSeconds:0.0} s");
    return;
}

// --theory <song file> [--progressions]: the key the game finds for the song and each section, every part's chord
// changes with their names and degrees as the views show them, and the scales of its single-note passages (~) (docs/theory-labels.md).
if (args.Contains("--theory"))
{
    var file = args.SkipWhile(a => a != "--theory").Skip(1).First();
    var song = formats.OpenAsPlayed(file);
    foreach (var track in song.GuitarParts())
    {
        var chart = new GuitarChart(song, track);
        Console.WriteLine($"{song.Info.Title} / {track.Name}: {chart.Theory.Key?.Name() ?? "no key"}");
        var section = -2;
        string? last = null;
        var line = new System.Text.StringBuilder();
        void Flush() { if (line.Length > 0) Console.WriteLine("      " + line); line.Clear(); }
        for (var c = 0; c < chart.Chords.Length; c++)
        {
            var at = chart.SectionAt(chart.Chords[c].Time);
            if (at != section)
            {
                Flush();
                section = at;
                last = null;
                Console.WriteLine($"  {(at >= 0 ? chart.Theory.SectionTitles[at] : "(before the first section)")}");
            }
            var label = chart.Theory.ChordNames[c] is { Length: > 0 } n ? chart.Theory.ChordNumerals[c] is { Length: > 0 } r ? $"{n} {r}" : n : "?";
            if (label == last) continue;
            last = label;
            if (line.Length > 90) Flush();
            line.Append(label).Append(" | ");
        }
        Flush();
        if (args.Contains("--progressions"))
            for (var i = 0; i < chart.Sections.Length; i++)
                if (chart.Theory.Progressions[i].Length > 0) Console.WriteLine($"  = {chart.Sections[i].Name}: {chart.Theory.Progressions[i]}");
        static string Range(PhraseRange r, PhraseNeck n)
        {
            string Note(int midi) => Notes.Name(midi, r.Flats, signs: true);
            var range = r.Last < r.First ? $"{Note(r.First)} down to {Note(r.Last)}" : r.Last > r.First ? $"{Note(r.First)} up to {Note(r.Last)}" : $"{Note(r.Low)} to {Note(r.High)}";
            return !n.HandStays ? range : n.LowFret == n.HighFret ? $"{range} · fret {n.LowFret}" : $"{range} · frets {n.LowFret}–{n.HighFret}";
        }
        foreach (var (phrase, k) in chart.Theory.Phrases.Select((p, k) => (p, k)))
            Console.WriteLine($"  ~ {phrase.Start,7:0.00}-{phrase.End,7:0.00} {(phrase.Repeats ? "(again) " : "")}{phrase.Name} · {Range(phrase.Range, chart.Theory.Necks[k])}");
    }
    return;
}

// --fingering <song file> [track] [--from seconds] [--to seconds]: the fingering the ghost hands play (docs/ghost-hands.md):
// per note the string, fret, finger and the pick's stroke (v down, ^ up; * = the chart's own), and the hand's shifts.
// --fingering <song file> --check: every part, start to end, for what a hand can't do (see below).
// --fingering <song file> --score: every part fingered without the chart's fingers and hand positions, against them:
// how often the planner agrees with the chart (the measure of the planner).
// --reach small|medium|large: the hand the plan is made for (Music.Guitar.HandReach; default medium).
// --scale <mm>: the neck it is made for (default: 648 on a guitar, 864 on a bass).
// --fingering <song file> [track] --load [--sum]: the forces on the fretting hand, bend by bend (see below).
// --strings <set>: the string set on it (Music.Guitar.StringSet: 10-46, 9-42, 11-49, ...; default: the instrument's usual).
// --style rock|classical: the school it fingers by (Music.Guitar.FingeringStyle; default rock).
// --fingers: the parts are played with the fingers, as chosen per part in the game (default: a pick).
if (args.Contains("--fingering"))
{
    HandSize? hand = Array.IndexOf(args, "--reach") is var ri and >= 0 ? Enum.Parse<HandSize>(args[ri + 1], ignoreCase: true) : null;
    var style = FingeringStyle.Find(Array.IndexOf(args, "--style") is var sti and >= 0 ? args[sti + 1] : null);
    var plucking = args.Contains("--fingers") ? Fretbuzz.Charts.Guitar.Hands.PluckChoice.Fingers : Fretbuzz.Charts.Guitar.Hands.PluckChoice.Pick;
    // --scale <mm>: the neck's scale length the plan is made for (default: the usual one of the part's instrument).
    double? scale = Array.IndexOf(args, "--scale") is var sci and >= 0 ? double.Parse(args[sci + 1], System.Globalization.CultureInfo.InvariantCulture) : null;
    var stringSet = Array.IndexOf(args, "--strings") is var ssi and >= 0 ? args[ssi + 1] : null;
    HandReach ReachOf(GuitarPart t) => HandReach.Of(scale ?? HandReach.UsualScale(t.Instrument), hand);
    // --explain <from> <to> [--ways]: what the planner weighed for the events between two times (the cheapest holds
    // of each; --ways: with the move from each of the cheapest holds before).
    if (Array.IndexOf(args, "--explain") is var xi and >= 0)
        Fretbuzz.Charts.Guitar.Hands.FingeringPlanner.Explain(double.Parse(args[xi + 1], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[xi + 2], System.Globalization.CultureInfo.InvariantCulture), Console.WriteLine, args.Contains("--ways"));
    var rest = args.SkipWhile(a => a != "--fingering").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    double Arg(string name, double fallback) => Array.IndexOf(args, name) is var i and >= 0 ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : fallback;
    // --score: every part planned blind (no chart fingers, hand positions or shapes), measured (Fretbuzz.Charts.Guitar.Hands.FingeringReport).
    // --fingering --sample <list file> --score: the same over every song of a list (file names in the songs folder,
    // one a line; tools/fingering-sample.txt), each part in a line and the sum at the end.
    Fretbuzz.Charts.Guitar.Hands.FingeringReport Score(Song scored, bool lines)
    {
        var sum = new Fretbuzz.Charts.Guitar.Hands.FingeringReport();
        foreach (var t in scored.GuitarParts())
        {
            var c = new GuitarChart(scored, t, hand, style, plucking, scale, stringSet);
            var blind = Fretbuzz.Charts.Guitar.Hands.FingeringPlanner.Plan(c.Notes, c.Strings, c.HandPositions, c.NextOnString, c.Forces, useChart: false,
                arpeggios: args.Contains("--no-arpeggios") ? null : Arpeggios.Find(c.Notes, t.Tuning, t.Shapes, [], useChart: false, look: t.Instrument != Instrument.Bass, chords: t.Chords),
                reach: ReachOf(t), style: style);
            if (args.Contains("--list"))
                for (var i = 0; i < c.Notes.Length; i++)
                    if (c.Notes[i] is { Fret: > 0, Finger: >= 1 } n && !n.Has(Fretbuzz.Songs.Guitar.Technique.Tap) && blind.Fingers[i] != n.Finger)
                        Console.WriteLine($"    {n.Time,8:0.000} s{n.String} f{n.Fret}: chart {n.Finger}, planner {blind.Fingers[i]}");
            var anchors = c.HandPositions;
            var report = Fretbuzz.Charts.Guitar.Hands.FingeringReport.Of(c.Notes, blind, ReachOf(t).ScaleLength,
                anchors.Length == 0 ? null : time => Chart.LowerBound(anchors, time + 1e-6, static h => h.Time) - 1 is >= 0 and var at ? anchors[at].Fret : null);
            if (lines) Console.WriteLine($"{scored.Info.Title} / {t.Name}: {report.Describe()}");
            else Console.WriteLine($"{scored.Info.Title} / {t.Name}: fingers {(report.Charted.Sum() > 0 ? $"{report.Agreement:0.0} % of {report.Charted.Sum()}" : "-")}, violations {report.Violations}");
            sum = sum.Add(report);
        }
        return sum;
    }
    // --fingering <song> --plucking (or --sample <list> --plucking): how the picking hand is planned to play each
    // part: the share of attacks with a pick, with the fingers and hybrid, where the mode changes, down and up
    // strokes, and quick strokes repeated in one direction (a pick going the same way twice within 0.2 s on single
    // notes, unless it sweeps on to the next string in its direction; --list: where).
    void Plucked(Song played)
    {
        foreach (var t in played.GuitarParts())
        {
            var c = new GuitarChart(played, t, hand, style, plucking, scale, stringSet);
            var attacks = c.Plucking.Attacks;
            int pick = 0, fingers = 0, down = 0, up = 0, same = 0, thumb = 0;
            for (var i = 0; i < attacks.Length; i++)
            {
                var a = attacks[i];
                if (a.With == Fretbuzz.Charts.Guitar.Hands.PluckWith.Pick)
                {
                    pick++;
                    if (a.Up) up++; else down++;
                    if (i > 0 && attacks[i - 1] is { With: Fretbuzz.Charts.Guitar.Hands.PluckWith.Pick } b && b.Up == a.Up && a.Time - b.Time < 0.2 && a.LowString == a.HighString && b.LowString == b.HighString && (a.Up ? a.LowString >= b.LowString : a.LowString <= b.LowString)) { same++; if (args.Contains("--list")) Console.WriteLine($"  {b.Time:0.00} then {a.Time:0.00}: {(a.Up ? "up" : "down")} twice, strings {b.LowString} and {a.LowString}{(a.PalmMute ? ", muted" : "")}"); }
                }
                else if (a.With != Fretbuzz.Charts.Guitar.Hands.PluckWith.None) { fingers++; if (a.With == Fretbuzz.Charts.Guitar.Hands.PluckWith.Thumb) thumb++; }
            }
            var modes = string.Join(", ", c.Plucking.Modes.Take(8).Select(m => $"{m.Mode.ToString().ToLowerInvariant()} from {m.From:0}"));
            if (c.Plucking.Modes.Length > 8) modes += $", ... ({c.Plucking.Modes.Length} spans)";
            Console.WriteLine($"{played.Info.Artist} - {played.Info.Title} / {t.Name} ({t.Kind.ToString().ToLowerInvariant()}): pick {pick} (down {down}, up {up}, quick repeats {same}), fingers {fingers} (thumb {thumb}); {modes}");
        }
    }
    // --fingering <song> --lint (or --sample <list> --lint): what is plainly odd in each part's fingering as the game
    // shows it (FingeringLint), counted by kind; --list: where.
    var odd = new int[Enum.GetValues<Fretbuzz.Charts.Guitar.Hands.Oddity>().Length];
    var linted = 0;
    void Lint(Song played)
    {
        foreach (var t in played.GuitarParts())
        {
            var c = new GuitarChart(played, t, hand, style, plucking, scale, stringSet);
            var found = Fretbuzz.Charts.Guitar.Hands.FingeringLint.Find(c.Notes, c.Fingering, c.NextOnString);
            linted += c.Notes.Length;
            foreach (var f in found) odd[(int)f.Kind]++;
            Console.WriteLine($"{played.Info.Artist} - {played.Info.Title} / {t.Name}: {c.Notes.Length} notes, " + string.Join(", ", found.GroupBy(f => f.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key.ToString().ToLowerInvariant()} {g.Count()}")));
            if (args.Contains("--list"))
                foreach (var f in found)
                    Console.WriteLine($"    {f.Time,8:0.000} {f.Kind.ToString().ToLowerInvariant(),-9}" + (f.Note >= 0 ? $" s{c.Notes[f.Note].String} f{c.Notes[f.Note].Fret} finger {c.Fingering.Fingers[f.Note]}{(c.Fingering.FromChart[f.Note] ? "*" : "")} hand at {c.Fingering.PositionAt(f.Time)}" : "")
                        + (f.Other >= 0 ? $"  after s{c.Notes[f.Other].String} f{c.Notes[f.Other].Fret} finger {c.Fingering.Fingers[f.Other]}{(c.Fingering.FromChart[f.Other] ? "*" : "")}" : ""));
        }
    }
    if (args.Contains("--lint"))
    {
        if (Array.IndexOf(args, "--sample") is var li and >= 0)
        {
            var songs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Songs");
            foreach (var name in File.ReadLines(args[li + 1]).Where(l => l.Trim().Length > 0)) Lint(formats.OpenAsPlayed(Path.Combine(songs, name.Trim())));
        }
        else Lint(OpenForFingering(rest[0]));
        Console.WriteLine($"in all: {linted} notes, " + string.Join(", ", Enum.GetValues<Fretbuzz.Charts.Guitar.Hands.Oddity>().Select(k => $"{k.ToString().ToLowerInvariant()} {odd[(int)k]}")));
        return;
    }
    if (args.Contains("--plucking"))
    {
        if (Array.IndexOf(args, "--sample") is var pi and >= 0)
        {
            var songs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Songs");
            foreach (var name in File.ReadLines(args[pi + 1]).Where(l => l.Trim().Length > 0)) Plucked(formats.OpenAsPlayed(Path.Combine(songs, name.Trim())));
        }
        else Plucked(OpenForFingering(rest[0]));
        return;
    }
    if (Array.IndexOf(args, "--sample") is var si and >= 0)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Songs");
        var whole = new Fretbuzz.Charts.Guitar.Hands.FingeringReport();
        foreach (var name in File.ReadLines(args[si + 1]).Where(l => l.Trim().Length > 0))
            whole = whole.Add(Score(formats.OpenAsPlayed(Path.Combine(folder, name.Trim())), lines: false));
        Console.WriteLine($"the sample: {whole.Describe()}");
        return;
    }
    var song = OpenForFingering(rest[0]);
    if (args.Contains("--score"))
    {
        Score(song, lines: true);
        return;
    }
    if (args.Contains("--check"))
    {
        // --check: every part of the song, from start to end, for what a hand can't do or wouldn't: fingers jumping
        // or crossing (as --motion), a hand spanning more than five frets, a finger lying across a string that
        // sounds lower than its fret (it would stop it), barres by other fingers than the index (listed, not wrong),
        // fretted notes without a finger.
        foreach (var t in song.GuitarParts())
        {
            var c = new GuitarChart(song, t, hand, style, plucking, scale, stringSet);
            if (c.Notes.Length == 0) continue;
            var faults = new SortedDictionary<string, List<double>>();
            void Fault(string what, double at) { if (!faults.TryGetValue(what, out var l)) faults[what] = l = []; if (l.Count == 0 || at - l[^1] > 0.5) l.Add(at); }
            for (var i = 0; i < c.Notes.Length; i++)
                if (c.Notes[i].Fret > 0 && !c.Fingering.Tapped[i] && c.Fingering.Fingers[i] is < 0 or > 4) Fault("fretted note without a finger", c.Notes[i].Time);
            var pose = new Fretbuzz.Charts.Guitar.Hands.HandPose();
            var before = pose;
            var sounding = 0;
            // (A finger laid across strings pushes a bend on any of them.)
            // (And the fingers stay down together after it until one is needed: as long as a finger stays planted.)
            const double StayDown = 0.7;
            bool Bending(float str, float across, float fret, double time)
            {
                for (var i = sounding; i < c.Notes.Length && c.Notes[i].Time <= time + 0.3; i++)
                    if (c.Notes[i].MaxBend > 0 && c.Notes[i].String >= (int)str && c.Notes[i].String <= (int)MathF.Round(str + across) && c.Notes[i].Fret == (int)fret && time <= c.Notes[i].Time + Math.Max(c.Notes[i].Sustain, 0.15) + StayDown) return true;
                return false;
            }
            for (var time = 0.0; time < song.Length; time += 0.005)
            {
                c.Hands.At(time, ref pose);
                while (sounding < c.Notes.Length && c.Notes[sounding].Time + Math.Max(c.Notes[sounding].Sustain, 0.15) < time - 8) sounding++;
                float low = 99, high = 0;
                for (var f = 0; f < 4; f++)
                {
                    if (pose[f].Placed >= 1 && before[f].Placed >= 1 && (Math.Abs(pose[f].Fret - before[f].Fret) > 0.75 || Math.Abs(pose[f].String - before[f].String) > 1))
                        Fault($"finger {f + 1} jumps", time);
                    if (pose[f].Press <= 0.9) continue;
                    low = Math.Min(low, pose[f].Fret); high = Math.Max(high, pose[f].Fret);
                    for (var g = f + 1; g < 4; g++)
                    {
                        if (pose[g].Press <= 0.9) continue;
                        if (pose[g].Fret < pose[f].Fret - 0.5) Fault($"finger {g + 1} on a lower fret than finger {f + 1}", time);
                        // (Helpers pushing a bend share the bending finger's fret where it has room: not a fault.)
                        if (Math.Abs(pose[g].Fret - pose[f].Fret) < 0.5 && Math.Abs(pose[g].String - pose[f].String) < 0.5 && !Bending(MathF.Round(pose[g].String), pose[g].Barre, MathF.Round(pose[g].Fret), time))
                            Fault($"fingers {f + 1} and {g + 1} on one note", time);
                    }
                    if (pose[f].Barre < 0.5) continue;
                    if (f > 0) Fault($"barre by finger {f + 1} (listed only)", time);
                    for (var i = sounding; i < c.Notes.Length && c.Notes[i].Time <= time; i++)
                    {
                        ref readonly var n = ref c.Notes[i];
                        // (Only what the string plays now: a newer note on it has ended the one before.)
                        if (n.Time + Math.Max(n.Sustain, 0.15) < time || c.Fingering.Tapped[i] || c.Fingering.Fingers[i] == f + 1 || (c.NextOnString[i] >= 0 && c.Notes[c.NextOnString[i]].Time <= time + 0.06)) continue; // (a finger comes down a moment early)
                        // (The finger takes a moment to let go when the lower note is struck.)
                        if (time - n.Time > 0.06 && n.String > pose[f].String + 0.5 && n.String < pose[f].String + pose[f].Barre + 0.5 && n.Fret < pose[f].Fret - 0.5)
                            Fault($"finger {f + 1} lies across a string sounding lower", time);
                    }
                }
                if (high - low > 4.5 && low < 12) Fault("hand spans more than five frets", time);
                before = pose;
            }
            Console.WriteLine($"{song.Info.Title} / {t.Name}: {(faults.Count == 0 ? "nothing found" : "")}");
            foreach (var (what, at) in faults)
                Console.WriteLine($"  {what}: {at.Count}x  {string.Join(" ", at.Take(12).Select(x => x.ToString("0.0")))}{(at.Count > 12 ? " ..." : "")}");
        }
        return;
    }
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == (rest.Length > 1 ? rest[1] : null)) ?? song.GuitarParts()[0];
    var chart = new GuitarChart(song, track, hand, style, plucking, scale, stringSet);
    Console.WriteLine($"{song.Info.Title} / {track.Name} ({string.Join(", ", song.GuitarParts().Select(t => t.Name))})");
    double from = Arg("--from", 0), to = Arg("--to", from + 30);
    // --load [--from --to]: what the strings ask of the fretting hand (docs/string-forces.md): the set and its
    // tensions, then every bent or shaken note with the force of its string (newtons), the finger, the fingers behind
    // it, how far the thumb hooks over and the effort left; at the end how often each happens in the part.
    if (args.Contains("--load"))
    {
        var load = chart.Fingering.Load;
        if (Array.IndexOf(args, "--to") < 0) to = song.Length;
        Console.WriteLine($"strings {chart.Forces.Set.Id} on {chart.ScaleLength:0} mm: {string.Join(" ", Enumerable.Range(0, chart.Strings).Select(s => $"{chart.Forces.Tension(s):0}"))} N, {chart.Forces.TotalTension:0} N in all");
        int bends = 0, hooked = 0, hard = 0; var helpers = new int[4]; double most = 0;
        for (var i = 0; i < chart.Notes.Length; i++)
        {
            var n = chart.Notes[i];
            if (load.Peak(i) <= 0 || n.Time < from || n.Time > to) continue;
            var effort = load.Peak(i) / load.Strength.BendCapacity(Math.Max(1, (int)chart.Fingering.Fingers[i]), load.Helpers(i), load.Hook(i));
            bends++; helpers[load.Helpers(i)]++; most = Math.Max(most, effort);
            if (load.Hook(i) > 0.5) hooked++;
            if (effort > HandStrength.Easy) hard++;
            if (!args.Contains("--sum"))
                Console.WriteLine($"{n.Time,8:0.00}  string {n.String} fret {n.Fret,2}  {(n.MaxBend > 0 ? $"+{n.MaxBend:0.##}" : "~"),-5} {load.Peak(i),5:0.0} N  finger {chart.Fingering.Fingers[i]}  behind it {load.Helpers(i)} (wants {load.HelpersWanted(i)})  hook {load.Hook(i):0.00}  effort {effort:0.00}");
        }
        Console.WriteLine($"{bends} bent or shaken notes: {string.Join(", ", helpers.Select((c, k) => $"{c} with {k} behind"))}; thumb more than half over for {hooked}; {hard} harder than easy, the hardest {most:0.00}");
        return;
    }
    // --blind: the fingering worked out without the chart's own fingers and hand positions.
    var fg = args.Contains("--blind") ? Fretbuzz.Charts.Guitar.Hands.FingeringPlanner.Plan(chart.Notes, chart.Strings, chart.HandPositions, chart.NextOnString, chart.Forces, useChart: false,
        arpeggios: Arpeggios.Find(chart.Notes, track.Tuning, track.Shapes, [], useChart: false, look: track.Instrument != Instrument.Bass, chords: track.Chords), reach: ReachOf(track)) : chart.Fingering;
    // The arpeggios held (the chart's and those found), as the listing prints them between the notes.
    var heldAt = 0;
    if (args.Contains("--grips"))
    {
        // --grips: what the fingers hold together at each change of the plan's holds, and what a hand's model misses
        // of it (GripReach, millimetres); those above --over (default 1.5) are listed.
        var asked = fg.Intent.Holds;
        var model = new Fretbuzz.Charts.Guitar.Hands.GripReach(Fretbuzz.Music.Guitar.HandReach.Of(chart.ScaleLength), chart.Strings);
        var over = Arg("--over", 1.5);
        var (grips, missed, said) = (0, 0, new HashSet<string>());
        foreach (var at in asked.SelectMany(h => h).Select(h => h.Start).Where(t => t >= from && t <= to).Distinct().Order())
        {
            var grip = new List<Fretbuzz.Charts.Guitar.Hands.GripTip>();
            for (var f = 0; f < asked.Length; f++)
                foreach (var h in asked[f])
                    if (h.Start <= at + 0.02 && Math.Min(h.End, h.Cut) > at + 0.02 && h.Light == 0) { grip.Add(new(f, h.String, h.Fret)); break; }
            if (grip.Count < 2) continue;
            grips++;
            var miss = model.Miss(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(grip), out var worst);
            if (miss <= over) continue;
            missed++;
            var text = string.Join("  ", grip.Select(g => $"{g.Finger + 1}:s{g.String:0}f{g.Fret:0}"));
            if (said.Add(text) || args.Contains("--list")) Console.WriteLine($"  {at,8:0.000}  {text}   finger {worst + 1} misses by {miss:0.0} mm");
        }
        Console.WriteLine($"{grips} grips of two fingers or more, {missed} a hand's model can't hold within {over} mm ({said.Count} different)");
        return;
    }
    if (args.Contains("--holds"))
    {
        // --holds: what the plan asks of each finger (HandIntent.Holds) between --from and --to.
        var asked = chart.Fingering.Intent.Holds;
        for (var f = 0; f < asked.Length; f++)
            foreach (var h in asked[f].Where(h => h.Start <= to && Math.Min(h.End, h.Cut) >= from))
                Console.WriteLine($"  finger {f + 1}  {h.Start,8:0.000} to {Math.Min(h.End, h.Cut),8:0.000}  s{h.String:0} f{h.Fret}{(h.EndFret != h.Fret ? $" to {h.EndFret}" : "")}{(h.Across > 0 ? $" across {h.Across:0}" : "")}{(h.Supports ? " behind a bend" : "")}{(h.Guide ? " guide" : "")}{(h.Hammered ? " hammered" : "")}{(h.PullsOff ? " pulls off" : "")}{(h.Leave != double.MinValue ? $" leaves {h.Leave:0.000}" : "")}  note {h.Note}");
        return;
    }
    if (args.Contains("--poses"))
    {
        // --poses: the ghost hand's pose every 50 ms (per finger: fret, string, press, placed, barre).
        var at = new Fretbuzz.Charts.Guitar.Hands.HandPose();
        for (var t = from; t < to; t += 0.05)
        {
            chart.Hands.At(t, ref at);
            Console.Write($"  {t,8:0.00}  pos {at.Position,5:0.0}");
            for (var f = 0; f < 4; f++) Console.Write($"  | f{at[f].Fret,5:0.0} s{at[f].String,4:0.0} p{at[f].Press,4:0.0} w{at[f].Placed,4:0.0} b{at[f].Barre,3:0.0}");
            Console.Write($"  | tap f{at.Tap.Fret,5:0.0} s{at.Tap.String,4:0.0} p{at.Tap.Press,4:0.0} w{at.Tap.Placed,4:0.00}");
            Console.WriteLine();
        }
        return;
    }
    if (args.Contains("--motion"))
    {
        // --motion: the moments a finger of the ghost hand moves faster than a hand does (more than three
        // quarters of a fret or a string in 5 ms; the fastest shifts a chart asks for peak at 0.6-0.7: Hurricane's solo
        // goes 12 frets in 0.16 s), and pressing fingers that cross (a higher finger on a lower fret).
        var pose = new Fretbuzz.Charts.Guitar.Hands.HandPose();
        var before = pose;
        chart.Hands.At(from, ref before);
        // --motion --trace: the pose itself, a line a sixtieth of a second (the hand's position, then fret, string,
        // placed and press per finger).
        if (args.Contains("--trace"))
        {
            for (var t = from; t < Math.Min(to, song.Length); t += 1 / 60.0)
            {
                chart.Hands.At(t, ref pose);
                Console.WriteLine($"  {t,8:0.000}  at {pose.Position,5:0.00}  " + string.Join("  ", Enumerable.Range(0, 4).Select(f => $"{pose[f].Fret,5:0.00} s{pose[f].String,4:0.0} {pose[f].Placed:0.00}/{pose[f].Press:0.00}{(pose[f].Barre > 0.01f ? $" x{pose[f].Barre:0.0}" : "")}")));
            }
            return;
        }
        int fast = 0, crossed = 0;
        double lastFast = -1, lastCross = -1;
        for (var t = from + 0.005; t < Math.Min(to, song.Length); t += 0.005)
        {
            chart.Hands.At(t, ref pose);
            for (var f = 0; f < 4; f++)
            {
                if (pose[f].Placed >= 1 && before[f].Placed >= 1 && (Math.Abs(pose[f].Fret - before[f].Fret) > 0.75 || Math.Abs(pose[f].String - before[f].String) > 1) && t - lastFast > 0.05)
                {
                    fast++; lastFast = t;
                    Console.WriteLine($"  {t,8:0.000}  finger {f + 1} jumps: fret {before[f].Fret:0.0} -> {pose[f].Fret:0.0}, string {before[f].String:0.0} -> {pose[f].String:0.0}");
                }
                for (var g = f + 1; g < 4; g++)
                    if (pose[f].Press > 0.9 && pose[g].Press > 0.9 && pose[g].Fret < pose[f].Fret - 0.5 && t - lastCross > 0.25)
                    {
                        crossed++; lastCross = t;
                        Console.WriteLine($"  {t,8:0.000}  finger {g + 1} at fret {pose[g].Fret:0.0} below finger {f + 1} at {pose[f].Fret:0.0}");
                    }
            }
            before = pose;
        }
        Console.WriteLine($"{fast} jumps, {crossed} crossings");
        // (Moves made late although there was time: Hurry.)
        if (Array.IndexOf(args, "--to") < 0) to = song.Length;
        Hurry.Report(chart, from, to, args.Contains("--list"));
        // What the plan asked of the hand (HandIntent).
        var intent = chart.Fingering.Intent;
        var held = intent.Holds.SelectMany(h => h).ToArray();
        Console.WriteLine($"{held.Length} holds: {held.Count(h => h.Guide)} guide a shift ({chart.Fingering.Positions.Length - 1} shifts), {held.Count(h => h.Supports)} stand behind a bend, "
            + $"{held.Count(h => h.Early > 0)} land ahead of their chord, {held.Count(h => h.Note >= 0 && h.Start < chart.Notes[h.Note].Time - 1e-9)} are down before their note");
        Console.WriteLine("grips: " + string.Join(", ", Enum.GetValues<Fretbuzz.Charts.Guitar.Hands.Grip>().Skip(1).Select(g => $"{g} {intent.Grips.Count(s => s.Grip == g)}x {intent.Grips.Where(s => s.Grip == g).Sum(s => s.To - s.From):0} s")));
        return;
    }
    var shift = 0;
    int span = 0, anchor = 0;
    for (var i = 0; i < chart.Notes.Length; i++)
    {
        var n = chart.Notes[i];
        if (n.Time < from || n.Time > to) continue;
        var shifts = fg.Positions;
        // The chart's own held shapes and hand positions (Rocksmith handshapes and anchors), where it has them.
        for (; span < track.ShapeSpans.Count && track.ShapeSpans[span].Start <= n.Time + 1e-6; span++)
            if (track.ShapeSpans[span] is { } held && held.End >= from && held.Shape >= 0 && held.Shape < track.Shapes.Count)
                Console.WriteLine($"  {held.Start,8:0.000}  chart shape until {held.End:0.000}{(held.IsArpeggio ? " (arpeggio)" : "")}: {track.Shapes[held.Shape].Name} frets {string.Join(" ", track.Shapes[held.Shape].Frets.Select(f => f < 0 ? "x" : f.ToString()))} fingers {string.Join(" ", track.Shapes[held.Shape].Fingers.Select(f => f < 0 ? "-" : f.ToString()))}");
        for (; anchor < chart.HandPositions.Length && chart.HandPositions[anchor].Time <= n.Time + 1e-6; anchor++)
            if (chart.HandPositions[anchor].Time >= from) Console.WriteLine($"  {chart.HandPositions[anchor].Time,8:0.000}  chart anchor {chart.HandPositions[anchor].Fret} wide {chart.HandPositions[anchor].Width}");
        for (; heldAt < chart.Theory.Arpeggios.Length && chart.Theory.Arpeggios[heldAt].Start <= n.Time + 1e-6; heldAt++)
            if (chart.Theory.Arpeggios[heldAt] is { } a && a.End >= from)
                Console.WriteLine($"  {a.Start,8:0.000}  {(a.FromChart ? "chart" : "found")} arpeggio until {a.End:0.000}: {chart.Theory.ArpeggioNames[heldAt]} frets {string.Join(" ", a.Shape.Frets.Select(f => f < 0 ? "x" : f.ToString()))} fingers {string.Join(" ", a.Shape.Fingers.Select(f => f < 0 ? "-" : f.ToString()))}");
        while (shift < shifts.Length && shifts[shift].Time <= n.Time + 1e-6)
        {
            if (shifts[shift].Time >= from) Console.WriteLine($"  {shifts[shift].Time,8:0.000}  hand at fret {shifts[shift].Fret}");
            shift++;
        }
        var finger = fg.Tapped[i] ? "tap" : fg.Fingers[i] switch { < 0 => "-", 0 => "T", var f => f.ToString() };
        // The picking hand's stroke at the note: v down, ^ up (* = the chart's own), ~ tremolo, m palm muted; nothing: not picked.
        var stroke = "";
        foreach (var e in chart.Plucking.Attacks)
            if (Math.Abs(e.Time - n.Time) < 0.003 && n.String >= e.LowString && n.String <= e.HighString)
                stroke = $"{(e.Up ? "^" : "v")}{(e.FromChart ? "*" : "")}{(e.Tremolo ? "~" : "")}{(e.PalmMute ? "m" : "")}";
        Console.WriteLine($"  {n.Time,8:0.000}  s{n.String} f{n.Fret,-2} {finger + (fg.FromChart[i] ? "*" : ""),-4} {stroke,-4}{(n.Techniques != 0 ? "  " + n.Techniques : "")}{(n.MaxBend > 0 ? $"  bend {n.MaxBend:0.#}" : "")}{(n.SlideTarget > 0 ? $"  slide to {n.SlideTarget}" : "")}{(n.Sustain > 0 ? $"  for {n.Sustain:0.00}" : "")}{(fg.HeldUntil[i] > n.Time + Math.Max(n.Sustain, 0.01) ? $"  held until {fg.HeldUntil[i]:0.000}" : "")}{(fg.HeldFrom[i] < n.Time - 0.01 ? $"  down from {fg.HeldFrom[i]:0.000}" : "")}");
    }
    return;
}

// A song file, or lesson:<id>[:<step>]: a lesson's exercise (its first Watch step, or step number <step>, counted
// from 0), as a standard-tuned guitar plays it. Or run:<notes>: notes a quarter of a second apart on a standard-tuned
// guitar from 1 s, each string/fret (strings from 0, the lowest), struck together with +, e.g. run:0/3,0/5,1/2+2/2.
Song OpenForFingering(string what)
{
    if (what.StartsWith("run:"))
    {
        var run = what[4..].Split(',').SelectMany((group, i) => group.Split('+').Select(n => new Fretbuzz.Songs.Guitar.GuitarNote(1 + i * 0.25, int.Parse(n.Split('/')[0]), int.Parse(n.Split('/')[1])) { Sustain = 0.2 }));
        var made = new GuitarPart { Name = "Run", Tuning = [.. TuningPresets.StandardPitches(Instrument.Guitar, 6)], Notes = [.. run] };
        return new Song { Parts = [made] };
    }
    if (!what.StartsWith("lesson:")) return formats.OpenAsPlayed(what);
    var parts = what.Split(':');
    var lesson = Fretbuzz.Learn.Curriculum.Find(parts[1]) ?? throw new ArgumentException($"no lesson {parts[1]}");
    var steps = lesson.Build(Fretbuzz.Learn.Guitar.GuitarContext.Standard).Steps;
    for (var k = 0; k < steps.Count; k++) Console.Error.WriteLine($"  step {k}: {steps[k].GetType().Name} {steps[k].Title.Key}");
    var step = parts.Length > 2 ? steps[int.Parse(parts[2])] : steps.First(x => x is Fretbuzz.Learn.WatchStep);
    return step switch
    {
        Fretbuzz.Learn.WatchStep w => w.Exercise.Song,
        Fretbuzz.Learn.TryStep t => t.Exercise.Song,
        _ => throw new ArgumentException("not a Watch or Try step"),
    };
}

// --chart <song file> [track] [--from seconds] [--to seconds]: the chart's note groups as the detection sees them
// (time, notes per string and fret, techniques, the pitches judged), to see what a passage asks for.
if (args.Contains("--chart"))
{
    var rest = args.SkipWhile(a => a != "--chart").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    double Arg(string name, double fallback) => Array.IndexOf(args, name) is var i and >= 0 ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : fallback;
    var song = formats.OpenAsPlayed(rest[0]);
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == (rest.Length > 1 ? rest[1] : null)) ?? song.GuitarParts()[0];
    var chart = new GuitarChart(song, track);
    Console.WriteLine($"{song.Info.Title} / {track.Name} ({string.Join(", ", song.GuitarParts().Select(t => t.Name))})");
    double from = Arg("--from", 0), to = Arg("--to", from + 30);
    foreach (var section in chart.Sections.Where(x => x.Start <= to)) Console.WriteLine($"  section {section.Start,8:0.000}-{section.End,8:0.000}  {section.Name}");
    for (var gi = 0; gi < chart.Groups.Length; gi++)
    {
        var g = chart.Groups[gi];
        if (g.Time < from || g.Time > to) continue;
        var notes = string.Join(" ", Enumerable.Range(g.First, g.Count).Where(i => chart.GroupOfNote[i] == gi).Select(i => chart.Notes[i])
            .Select(n => $"s{n.String}f{n.Fret}{(n.Techniques != 0 ? "(" + n.Techniques + ")" : "")}{(n.Sustain > 0 ? $"~{n.Sustain:0.00}" : "")}{(n.SlideTo >= 0 ? $" slide>{n.SlideTo}" : "")}{(n.UnpitchedSlideTo >= 0 ? $" slide~>{n.UnpitchedSlideTo}" : "")}{(n.Bend is { Length: > 0 } b ? " bend[" + string.Join(" ", b.Select(p => $"{p.Time - n.Time:0.00}:{p.Semitones:0.#}")) + "]" : "")}"));
        Console.WriteLine($"  #{gi,-4} {g.Time,8:0.000}  {notes,-40} {(g.Unpitched ? "dead" : string.Join("+", g.Midis.Select(m => Fretbuzz.Music.Notes.Name(m))))}");
    }
    return;
}

// --synth <song file> [track] <out.wav> [--from s] [--to s]: the part played by the synthesized guitar of the song
// tones' Listen (PartSynth), as a dry DI recording at 48 kHz starting at --from (to replay with --wait or --transcribe).
// --compare <take.json>: the synthesized guitar against the real DI take of the same chart (Compare.cs).
if (args.Contains("--compare"))
{
    string? Opt(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    if (Take.Load(args[Array.IndexOf(args, "--compare") + 1], formats) is { } compared) Compare.Run(compared, Opt("--through"), Opt("--out"));
    return;
}

// --keys <song file|demo> [part] [--wav <file> [--from s] [--to s]]: a song's keyboard parts as the game reads them
// (docs/keyboard.md): notes, range, hands, groups to judge, sections; --wav plays the part on the built-in keys.
if (args.Contains("--keys"))
{
    var rest = args.SkipWhile(a => a != "--keys").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    string? KeysOpt(string name) => Array.IndexOf(args, name) is var at and >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    var warnings = new List<string>();
    var song = rest[0] == "demo" ? Fretbuzz.Charts.Keyboard.KeyboardDemo.Build() : formats.Import(rest[0], warnings)[0];
    Console.WriteLine($"{song.Info.Title} ({song.Info.Format}), {song.Length:0.0} s, {song.Beats.Count} beats, tempo {string.Join(" > ", song.Tempos.Take(6).Select(t => $"{t.Bpm:0.#}"))}{(song.Tempos.Count > 6 ? " ..." : "")}");
    foreach (var warning in warnings) Console.WriteLine($"  note: {warning}");
    var parts = song.Parts.OfType<Fretbuzz.Songs.Keyboard.KeyboardPart>().ToList();
    foreach (var part in parts)
    {
        var chart = ChartFactory.Make(song, part);
        var (low, high) = part.Range ?? (0, 0);
        int left = part.Notes.Count(n => n.Hand == Fretbuzz.Songs.Keyboard.KeyHand.Left), right = part.Notes.Count(n => n.Hand == Fretbuzz.Songs.Keyboard.KeyHand.Right);
        Console.WriteLine($"  {part.Name}: {part.Notes.Count} notes ({left} left, {right} right), {Fretbuzz.Music.Notes.Name(low)}-{Fretbuzz.Music.Notes.Name(high)}, " +
            $"{chart.Groups.Length} groups to judge, {part.PitchChords().Count()} chords, most keys at once {chart.Groups.Max(g => g.Midis.Length)}, key {chart.Theory.Key?.Name(signs: false) ?? "?"}");
    }
    foreach (var section in song.Sections.Take(12)) Console.WriteLine($"  section {section.Name}: {section.Start:0.00}-{section.End:0.00}");
    if (KeysOpt("--wav") is { } wav && parts.Count > 0)
    {
        var part = parts.FirstOrDefault(x => rest.Length > 1 && x.Name == rest[1]) ?? parts[0];
        double from = double.Parse(KeysOpt("--from") ?? "0", System.Globalization.CultureInfo.InvariantCulture), to = double.Parse(KeysOpt("--to") ?? $"{from + 20}", System.Globalization.CultureInfo.InvariantCulture);
        var samples = Fretbuzz.Synth.PartSynth.Render(part, from, to, 48000);
        using (var writer = new Fretbuzz.Formats.Wav.WavWriter(wav, 1, 48000)) writer.Write(samples);
        Console.WriteLine($"{wav}: {part.Name}, {from:0.00}-{to:0.00} s, {samples.Length / 48000.0:0.0} s, peak {samples.Max(MathF.Abs):0.00}");
    }
    return;
}

if (args.Contains("--synth"))
{
    var rest = args.SkipWhile(a => a != "--synth").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    double SynthArg(string name, double fallback) => Array.IndexOf(args, name) is var at and >= 0 ? double.Parse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture) : fallback;
    var song = formats.Import(rest[0], [])[0];
    var track = rest.Length > 2 ? song.GuitarParts().First(t => t.Name == rest[1]) : song.GuitarParts()[0];
    double from = SynthArg("--from", 0), to = SynthArg("--to", from + 20);
    var samples = Fretbuzz.Synth.PartSynth.Render(track, from, to, 48000);
    using (var writer = new Fretbuzz.Formats.Wav.WavWriter(rest[^1], 1, 48000)) writer.Write(samples);
    Console.WriteLine($"{rest[^1]}: {song.Info.Title} / {track.Name}, {from:0.00}-{to:0.00} s, {samples.Length / 48000.0:0.0} s");
    return;
}

// --wait <DI wav> <song file> [track] [--speed 1] [--from seconds] [--list]: plays a plain recording through the
// practice mode's "wait for the right note" as the game does it (every attack judged against the next note to play),
// starting stopped at the first note from --from: which attacks played which note, which were wrong, where the song waited.
if (args.Contains("--wait"))
{
    var rest = args.SkipWhile(a => a != "--wait").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    var speedAt = Array.IndexOf(args, "--speed");
    var fromAt = Array.IndexOf(args, "--from");
    WaitMode(rest[0], rest[1], rest.Length > 2 ? rest[2] : null, formats, speedAt >= 0 ? double.Parse(args[speedAt + 1], System.Globalization.CultureInfo.InvariantCulture) : 1,
        fromAt >= 0 ? double.Parse(args[fromAt + 1], System.Globalization.CultureInfo.InvariantCulture) : 0, args.Contains("--list"), Enum.Parse<Strictness>(args.FirstOrDefault(a => a.StartsWith("--strictness="))?[13..] ?? "Lenient", true));
    return;
}

// --follow <DI wav> <song file> [track] [--from seconds]: follows the chart through a plain recording without the
// game's clock: at every attack heard, is it the next charted note (or one of the two after it: a note may be
// skipped)? A take played as charted is followed nearly attack by attack; noodling is not. Per strictness.
if (args.Contains("--follow"))
{
    var rest = args.SkipWhile(a => a != "--follow").Skip(1).TakeWhile(a => !a.StartsWith("--")).ToArray();
    var fromAt = Array.IndexOf(args, "--from");
    Follow(rest[0], rest[1], rest.Length > 2 ? rest[2] : null, formats, fromAt >= 0 ? double.Parse(args[fromAt + 1], System.Globalization.CultureInfo.InvariantCulture) : 0, args.Contains("--list"));
    return;
}

// --transcribe <wav>: what sounds after each attack of a plain recording (the chord guesser's notes), to see what
// was really played without a chart.
if (args.Contains("--transcribe"))
{
    var audio = ReadMono(args[Array.IndexOf(args, "--transcribe") + 1], out var rate);
    var guesser = new Fretbuzz.Analysis.ChordGuesser();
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
        var end = Math.Min(audio.Length, i * hop + hop + Fretbuzz.Analysis.ChordGuesser.Size);
        if (end < Fretbuzz.Analysis.ChordGuesser.Size) continue;
        guesser.Guess(audio.AsSpan(0, end), rate);
        line.Append($"{i * hop / (double)rate:0.0}:{string.Join("/", guesser.Notes.Take(3).Select(n => Fretbuzz.Music.Notes.Name(n)))}  ");
    }
    Console.WriteLine(line);
    return;
}

// --onsets <take.json>: the charted groups of an aligned take beside the attacks the onset tracker heard (chart
// time, ms from the nearest group), to see whether every pluck of a quick passage was heard at all.
if (args.Contains("--onsets"))
{
    var take = Take.Load(files[0], formats);
    if (take is null) return;
    var heard = new List<long>();
    var tracker = new OnsetTracker(take.Rate);
    for (var i = 0; i < take.Audio.Length; i += 512) tracker.Push(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), heard.Add);
    double ChartTime(long sample)
    {
        var a = take.Anchors[0];
        foreach (var x in take.Anchors)
            if (x.Sample <= sample) a = x;
        return a.Chart + (sample - a.Sample) / (double)take.Rate;
    }
    var times = heard.Select(ChartTime).ToArray();
    foreach (var group in take.Chart.Groups.Where(g => g.Time >= take.From && g.Time <= take.To))
    {
        var near = times.Where(t => Math.Abs(t - group.Time) <= 0.1).Select(t => $"{(t - group.Time) * 1000:+0;-0}").ToArray();
        Console.WriteLine($"  #{Array.IndexOf(take.Chart.Groups, group),-4} {group.Time,7:0.000}  {string.Join(" ", group.Midis.Select(m => Fretbuzz.Music.Notes.Name(m))),-16} heard {(near.Length == 0 ? "-" : string.Join(",", near))} ms");
    }
    // --flux a b: the raw log spectral flux and level every 5 ms between chart seconds a and b.
    var fluxAt = Array.IndexOf(args, "--flux");
    if (fluxAt >= 0)
    {
        double a = double.Parse(args[fluxAt + 1], System.Globalization.CultureInfo.InvariantCulture), b = double.Parse(args[fluxAt + 2], System.Globalization.CultureInfo.InvariantCulture);
        const int n = 1024, hop = 240;
        var fft = new Fretbuzz.Dsp.Spectral.Fft<double>(n);
        var re = new double[n]; var im = new double[n]; var prev = new double[n / 2];
        for (var s = take.SampleAt(a) - hop; s < take.SampleAt(b); s += hop)
        {
            Array.Clear(im);
            double sq = 0;
            for (var k = 0; k < n; k++) { var v = s + k < take.Audio.Length ? take.Audio[s + k] : 0; sq += v * v; re[k] = v * (0.5 - 0.5 * Math.Cos(2 * Math.PI * k / (n - 1))); }
            fft.Forward(re, im);
            double flux = 0;
            for (var k = 2; k < n / 2; k++) { var m = Math.Log(1 + 100 * Math.Sqrt(re[k] * re[k] + im[k] * im[k])); flux += Math.Max(0, m - prev[k]); prev[k] = m; }
            var t = ChartTime(s);
            if (t >= a) Console.WriteLine($"  {t,7:0.000} level {10 * Math.Log10(sq / n + 1e-14),6:0.0} flux {flux,6:0} {new string('#', (int)Math.Min(80, flux / 4))}");
        }
        return;
    }
    Console.WriteLine($"  onsets heard: {string.Join(" ", times.Where(t => t >= take.From && t <= take.To).Select(t => t.ToString("0.00")))}");
    return;
}

var all = new Dictionary<Strictness, List<Check>>();
foreach (var s in Enum.GetValues<Strictness>()) all[s] = [];
foreach (var file in files)
{
    var take = Take.Load(file, formats);
    if (take is null) continue;
    Console.WriteLine($"{Path.GetFileName(file)}: {take.Title} / {take.Track.Name}, {take.Audio.Length / (double)take.Rate:0} s, charted {take.From:0.0}-{take.To:0.0} s");
    foreach (var s in Enum.GetValues<Strictness>())
    {
        var checks = Replay(take, s, omitted);
        all[s].AddRange(checks);
        if (showFalse && s == Strictness.Lenient)
            foreach (var c in checks.Where(c => !c.Positive && c.Hit).Take(60))
                Console.WriteLine($"    accepted wrong {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.Negative} {c.What} {c.Midi:0.0}  {c.Features}");
        if (showMisses && s == Strictness.Normal)
            foreach (var c in checks.Where(c => c.Positive && !c.Hit).Take(60))
                Console.WriteLine($"    missed {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.What}  {c.Features}");
    }
}

// --levels: how loud played notes are over the noise floor and how many had their own detected onset (what the
// practice mode's "wait for the right note" asks of the note that releases the song).
if (args.Contains("--levels"))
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

// --fresh=dB: tries a Fresh threshold on every group size (Thresholds.Fresh) instead of the preset's.
static DetectionPreset Tried(DetectionPreset p) =>
    Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--fresh=")) is { } a && double.TryParse(a[8..], System.Globalization.CultureInfo.InvariantCulture, out var x)
        ? p with { Single = p.Single with { Fresh = x }, Dyad = p.Dyad with { Fresh = x }, Chord = p.Chord with { Fresh = x } }
        : p;

static string Percent(int n, int of) => of == 0 ? "  -  " : $"{100.0 * n / of,5:0.0} %";

static List<Check> Replay(Take take, Strictness strictness, bool omitted)
{
    var chart = take.Chart;
    var rate = take.Rate;
    var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = Tried(DetectionPreset.Of(strictness)), KnownNoiseFloor = take.NoiseRms };
    var meaning = new Dictionary<long, Check>();
    var holdMeaning = new Dictionary<long, Check>();
    long id = 0;
    var cents = chart.Track.CentOffset + take.TuningOffset;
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
        foreach (var m in group.Midis) meaning[Key(g, m)] = new Check(group.Time, category, true, "", $"{Fretbuzz.Music.Notes.Name(m)}");
        if (group.Unpitched) { meaning[Key(g, -1)] = new Check(group.Time, category, true, "", "dead"); continue; }
        // A note that still rings from just before, asked for while another string is plucked: the player skipped it.
        if (group.Midis.Length == 1)
            for (var p = g - 1; p >= 0 && chart.Groups[p].Time > group.Time - 0.65; p--)
            {
                var prior = chart.Groups[p];
                if (prior.Unpitched || prior.Midis.Length != 1 || group.Midis.Contains(prior.Midis[0])) continue;
                var gid = 1_000_000 + id++;
                verifier.Expect(new ExpectedGroup(gid, start, start, next, prior.Midis, cents));
                meaning[Key(gid, prior.Midis[0])] = new Check(group.Time, category, false, "rings", "");
                break;
            }
        // Wrong pitches: one note of the group moved. Ids above the real groups'.
        foreach (var m in group.Midis)
            foreach (var d in new[] { -2, -1, 1, 2 })
            {
                if (group.Midis.Contains(m + d)) continue;
                var gid = 1_000_000 + id++;
                verifier.Expect(new ExpectedGroup(gid, start, start, next, [.. group.Midis.Select(x => x == m ? x + d : x)], cents));
                meaning[Key(gid, m + d)] = new Check(group.Time, category, false, Math.Abs(d) == 1 ? "±1" : "±2", "");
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
        var played = chart.Track.Pitch(note);
        if (hold.Kind is HoldKind.Bend or HoldKind.Slide && Math.Abs(played - hold.Midi) >= 0.75)
            Add(played, false, hold.Kind == HoldKind.Bend ? "unbent" : "not slid");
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

static void OpenStrings(Take take, string name, bool list)
{
    var chart = take.Chart;
    var tuning = chart.Track.Tuning;
    var detector = new OpenStringDetector(take.Rate, tuning) { Cents = chart.Track.CentOffset + take.TuningOffset };
    var readings = new List<OpenStringReading>();
    var plucked = new List<int>();
    for (var i = 0; i < take.Audio.Length; i += 512)
    {
        var before = detector.Last;
        detector.Process(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), plucked);
        if (detector.Last != before) readings.Add(detector.Last);
    }
    // What the chart has at each onset: a single open string, a single fretted note at an open string's pitch
    // (can't be told apart), or something else.
    int openHit = 0, openMissed = 0, openWrong = 0, samePitch = 0, samePitchPressed = 0, other = 0, otherPressed = 0;
    foreach (var r in readings)
    {
        var expected = -1;
        var kind = "other";
        var what = "";
        var nearest = double.MaxValue;
        foreach (var group in chart.Groups)
        {
            var d = (r.Sample - take.SampleAt(group.Time)) * 1000.0 / take.Rate;
            if (Math.Abs(d) >= Math.Abs(nearest)) continue;
            nearest = d;
            var n = chart.Notes[group.First];
            what = $"{group.Midis.Length} note(s), string {n.String} fret {n.Fret} {n.Techniques}";
        }
        for (var g = 0; g < chart.Groups.Length; g++)
        {
            var group = chart.Groups[g];
            if (Math.Abs(take.SampleAt(group.Time) - r.Sample) > 0.1 * take.Rate) continue;
            if (group.Unpitched || group.Midis.Length != 1) { kind = "other"; break; }
            var note = chart.Notes[group.First];
            var open = Array.IndexOf(tuning, group.Midis[0]);
            kind = note.Fret == 0 && !note.Has(Technique.Harmonic) ? "open" : open >= 0 ? "same pitch" : "other";
            expected = kind == "other" ? -1 : kind == "open" ? note.String : open;
            break;
        }
        var time = (r.Sample - take.Anchors[0].Sample) / (double)take.Rate + take.Anchors[0].Chart;
        var line = $"    {(int)time / 60}:{time % 60:00.00} {kind,-10} expected {expected,2} heard {r.String,2}  salience {r.Salience:0.00} rise {r.Rise:0.00} odd {r.Odd:0.00} margin {r.Margin:0.00}  | {nearest:+0;-0} ms from: {what}";
        switch (kind)
        {
            case "open":
                if (r.String == expected) openHit++; else if (r.String < 0) openMissed++; else openWrong++;
                if (list) Console.WriteLine(line);
                break;
            case "same pitch":
                samePitch++;
                if (r.String >= 0) samePitchPressed++;
                break;
            default:
                other++;
                if (r.String >= 0) { otherPressed++; if (list) Console.WriteLine(line); }
                break;
        }
    }
    var minutes = take.Audio.Length / (double)take.Rate / 60;
    Console.WriteLine($"{name}: {minutes:0.0} min, {readings.Count} onsets");
    Console.WriteLine($"  open strings charted alone: {openHit + openMissed + openWrong}: named {openHit}, not heard {openMissed}, wrong string {openWrong}");
    Console.WriteLine($"  fretted at an open string's pitch: {samePitch}: pressed {samePitchPressed} (can't be told apart)");
    Console.WriteLine($"  everything else: {other} onsets: pressed {otherPressed} ({otherPressed / minutes:0.0} per minute)");
}

static float[] ReadMono(string wav, out int rate)
{
    var (samples, r) = WavFile.ReadMono(wav);
    rate = r;
    return samples;
}

static void Follow(string wav, string songPath, string? trackName, IReadOnlyList<ISongFormat> formats, double from, bool list)
{
    var song = formats.OpenAsPlayed(songPath);
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == trackName) ?? song.GuitarParts()[0];
    var chart = new GuitarChart(song, track);
    var audio = ReadMono(wav, out var rate);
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
        if (db[i] - Math.Min(db[i - 1], Math.Min(db[i - 2], db[i - 3])) >= 8 && db[i] > -55 && (attacks.Count == 0 || i * hop - attacks[^1] > 0.08 * rate) && i * hop >= from * rate)
            attacks.Add((long)i * hop);
    Console.WriteLine($"{Path.GetFileName(wav)}: {audio.Length / (double)rate:0.0} s, {attacks.Count} attacks; {song.Info.Title} / {track.Name}");
    string Name(NoteGroup g) => g.Unpitched ? "dead" : string.Join("+", g.Midis.Select(m => Fretbuzz.Music.Notes.Name(m)));
    foreach (var strictness in Enum.GetValues<Strictness>())
    {
        // Every attack against every candidate group, judged in one pass; then the walk through the chart.
        var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = DetectionPreset.Of(strictness) };
        const int ahead = 3, span = 200;
        for (var a = 0; a < attacks.Count; a++)
            for (var g = 0; g < Math.Min(groups.Length, span); g++)
                verifier.Expect(new ExpectedGroup((long)a * span + g, attacks[a], attacks[a], a + 1 < attacks.Count ? attacks[a + 1] : long.MaxValue, groups[g].Midis, track.CentOffset, groups[g].Unpitched ? GroupKind.Onset : GroupKind.Pitch));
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

static void WaitMode(string wav, string songPath, string? trackName, IReadOnlyList<ISongFormat> formats, double speed, double from, bool list, Strictness strictness)
{
    var song = formats.OpenAsPlayed(songPath);
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == trackName) ?? song.GuitarParts()[0];
    var chart = new GuitarChart(song, track);
    var audio = ReadMono(wav, out var rate);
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
    string Name(int k) => groups[k].Unpitched ? "dead" : string.Join("+", groups[k].Midis.Select(m => Fretbuzz.Music.Notes.Name(m)));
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

static long Key(long group, int midi) => group * 256 + midi + 1;

sealed record Check(double Time, string Category, bool Positive, string Negative, string What)
{
    public double Midi { get; init; }
    public bool Hit { get; init; }
    public string Features { get; init; } = "";
    public double Level { get; init; }
    public double Onset { get; init; } = double.MaxValue;
    public double Strike { get; init; }
}

sealed class Take
{
    public required string Title { get; init; }
    public required GuitarPart Track { get; init; }
    public required GuitarChart Chart { get; init; }
    public required float[] Audio { get; init; }
    public required int Rate { get; init; }
    public required (double Chart, long Sample)[] Anchors { get; init; }
    public double TuningOffset { get; init; }
    public double NoiseRms { get; init; }
    public double From => Anchors[0].Chart;
    public double To => Anchors[^1].Chart + 1;

    /// <summary>The WAV sample where chart time <paramref name="t"/> was played: from the last anchor at or before it.</summary>
    public long SampleAt(double t)
    {
        var a = Anchors[0];
        foreach (var x in Anchors)
            if (x.Chart <= t) a = x;
        return a.Sample + (long)Math.Round((t - a.Chart) * Rate);
    }

    public static Take? Load(string json, IReadOnlyList<ISongFormat> formats)
    {
        var sidecar = TakeSidecar.Read(json);
        if (sidecar.Anchors.Count == 0) { Console.WriteLine($"{Path.GetFileName(json)}: no alignment (the song never played while recording)"); return null; }
        Song song;
        try
        {
            song = formats.OpenAsPlayed(sidecar.SongPath, sidecar.SongIndex); // retimed to added music, like the game
        }
        catch (Exception e) { Console.WriteLine($"{Path.GetFileName(json)}: can't open {sidecar.SongPath}: {e.Message}"); return null; }
        var track = song.GuitarParts().FirstOrDefault(t => t.Name == sidecar.Track) ?? song.GuitarParts()[0];
        var samples = new List<float>();
        using (var reader = new WavReader(File.OpenRead(Path.ChangeExtension(json, ".wav"))))
        {
            var buffer = new float[8192 * reader.Channels];
            int n;
            while ((n = reader.Read(buffer)) > 0)
                for (var i = 0; i < n; i++) samples.Add(buffer[i * reader.Channels]);
        }
        return new Take
        {
            Title = sidecar.Title,
            Track = track,
            Chart = new GuitarChart(song, track),
            Audio = [.. samples],
            Rate = sidecar.SampleRate,
            Anchors = [.. sidecar.Anchors],
            TuningOffset = sidecar.TuningOffsetCents,
            NoiseRms = sidecar.NoiseRms,
        };
    }
}
