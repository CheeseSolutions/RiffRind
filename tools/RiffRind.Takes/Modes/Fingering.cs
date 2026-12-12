using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

/// <summary><c>--fingering</c>: the guitar's fingering plan and the ghost hands' motion, listed and measured (docs/fingering.md, docs/ghost-hands.md).</summary>
internal sealed class FingeringMode
{
    public static readonly Mode Mode = new("--fingering", """
        --fingering <song> [part] [--from <s>] [--to <s>] [--blind]
            The fingering the ghost hands play (docs/ghost-hands.md): per note the string, fret, finger and the
            pick's stroke (v down, ^ up, ~ tremolo, m palm muted; * = the chart's own), the hand's shifts, the chart's
            shapes and anchors, the arpeggios held. Default: the first part, 30 s from --from.
            --blind  worked out without the chart's own fingers and hand positions
        --fingering <song> [part] [--from <s>] [--to <s>] --holds | --poses | --motion [--trace] [--list] | --load [--sum]
            --holds   what the plan asks of each finger (HandIntent.Holds)
            --poses   the ghost hand's pose every 50 ms (per finger: fret, string, press, placed, barre)
            --motion  the moments a finger moves faster than a hand does and pressing fingers that cross, then (to the
                      song's end unless --to is given) the moves made late although there was time (Hurry.cs; --list:
                      which) and what the plan asked of the hand; --trace: the pose itself, a line a sixtieth of a second
            --load    what the strings ask of the fretting hand, bend by bend (docs/string-forces.md; to the song's end
                      unless --to is given); --sum: only the totals
        --fingering <song> --check
            Every part, start to end, for what a hand can't do or wouldn't: fingers jumping or crossing, a hand
            spanning more than five frets, a finger lying across a string that sounds lower, barres by other fingers
            than the index (listed, not wrong), fretted notes without a finger.
        --fingering <song> | --sample <list file>  --score [--list] [--no-arpeggios]
            Every part fingered without the chart's fingers, hand positions and shapes, against them: how often the
            planner agrees with the chart (the measure of the planner). Over a list (tools/fingering-sample.txt): a
            line a part and the sum.
            --list          the notes where they differ
            --no-arpeggios  planned without looking for arpeggios
        --fingering <song> | --sample <list file>  --lint [--list]
            What is plainly odd in each part's fingering as the game shows it (FingeringLint), by kind; --list: where.
        --fingering <song> | --sample <list file>  --plucking [--list]
            How the picking hand is planned to play each part: attacks with a pick and with the fingers, the modes,
            down and up strokes, quick strokes repeated in one direction (--list: where).
        All of them:
            --reach small|medium|large  the hand the plan is made for (Music.HandSize; default medium)
            --scale <mm>                the neck it is made for (default: 648 on a guitar, 864 on a bass)
            --strings <set>             the string set on it (Music.Guitar.StringSet: 10-46, 9-42, 11-49, ...; default: the instrument's usual)
            --style rock|classical      the school it fingers by (Music.Guitar.FingeringStyle; default rock)
            --fingers                   the parts are played with the fingers, as chosen per part in the game (default: a pick)
            --explain <from> <to>       what the planner weighed for the events between two times (the cheapest holds
                                        of each; --ways: with the move from each of the cheapest holds before)
        """,
        [new("--fingering"), new("--from", 1), new("--to", 1), new("--blind"), new("--holds"), new("--poses"), new("--motion"), new("--trace"), new("--list"),
            new("--load"), new("--sum"), new("--check"), new("--sample", 1), new("--score"), new("--no-arpeggios"), new("--lint"), new("--plucking"),
            new("--reach", 1), new("--scale", 1), new("--strings", 1), new("--style", 1), new("--fingers"), new("--explain", 2), new("--ways")],
        (command, formats) => new FingeringMode(command, formats).Run());

    private readonly CommandLine _command;
    private readonly ISongFormat[] _formats;
    private readonly HandSize? _hand;
    private readonly FingeringStyle _style;
    private readonly RiffRind.Charts.Guitar.Hands.PluckChoice _plucking;
    private readonly double? _scale;
    private readonly string? _stringSet;

    private FingeringMode(CommandLine command, ISongFormat[] formats)
    {
        _command = command;
        _formats = formats;
        _hand = command.Value("--reach") is { } reach ? Enum.Parse<HandSize>(reach, ignoreCase: true) : null;
        _style = FingeringStyle.Find(command.Value("--style"));
        _plucking = command.Has("--fingers") ? RiffRind.Charts.Guitar.Hands.PluckChoice.Fingers : RiffRind.Charts.Guitar.Hands.PluckChoice.Pick;
        _scale = command.Number("--scale");
        _stringSet = command.Value("--strings");
    }

    private HandReach ReachOf(GuitarPart t) => HandReach.Of(_scale ?? HandReach.UsualScale(t.Instrument), _hand);

    private void Run()
    {
        if (_command.Has("--explain"))
            RiffRind.Charts.Guitar.Hands.FingeringPlanner.Explain(_command.Numbers("--explain")[0], _command.Numbers("--explain")[1], Console.WriteLine, _command.Has("--ways"));
        var rest = _command.Positionals;
        if (_command.Has("--lint"))
        {
            if (_command.Value("--sample") is { } sample)
                foreach (var file in SampleList.Read(sample)) Lint(_formats.OpenAsPlayed(file));
            else Lint(SongArgument.Open(_formats, rest[0]));
            Console.WriteLine($"in all: {_linted} notes, " + string.Join(", ", Enum.GetValues<RiffRind.Charts.Guitar.Hands.Oddity>().Select(k => $"{k.ToString().ToLowerInvariant()} {_odd[(int)k]}")));
            return;
        }
        if (_command.Has("--plucking"))
        {
            if (_command.Value("--sample") is { } sample)
                foreach (var file in SampleList.Read(sample)) Plucked(_formats.OpenAsPlayed(file));
            else Plucked(SongArgument.Open(_formats, rest[0]));
            return;
        }
        if (_command.Value("--sample") is { } list)
        {
            var whole = new RiffRind.Charts.Guitar.Hands.FingeringReport();
            foreach (var file in SampleList.Read(list))
                whole = whole.Add(Score(_formats.OpenAsPlayed(file), lines: false));
            Console.WriteLine($"the sample: {whole.Describe()}");
            return;
        }
        var song = SongArgument.Open(_formats, rest[0]);
        if (_command.Has("--score"))
        {
            Score(song, lines: true);
            return;
        }
        if (_command.Has("--check"))
        {
            Check(song);
            return;
        }
        var track = song.GuitarParts().FirstOrDefault(t => t.Name == (rest.Length > 1 ? rest[1] : null)) ?? song.GuitarParts()[0];
        var chart = RiffRind.Charts.ChartFactory.Make(song, track, new RiffRind.Charts.PlayedBy(_hand, new(_style, _plucking, _scale, _stringSet)));
        Console.WriteLine($"{song.Info.Title} / {track.Name} ({string.Join(", ", song.GuitarParts().Select(t => t.Name))})");
        double from = _command.Number("--from", 0), to = _command.Number("--to", from + 30);
        if (_command.Has("--load"))
        {
            Load(song, chart, from, to);
            return;
        }
        // --blind: the fingering worked out without the chart's own fingers and _hand positions.
        var fg = _command.Has("--blind") ? RiffRind.Charts.Guitar.Hands.FingeringPlanner.Plan(chart.Notes, chart.Strings, chart.HandPositions, chart.NextOnString, chart.Forces, useChart: false,
            arpeggios: Arpeggios.Find(chart.Notes, track.Tuning, track.Shapes, [], useChart: false, look: track.Instrument != Instrument.Bass, chords: track.Chords), reach: ReachOf(track)) : chart.Fingering;
        if (_command.Has("--holds")) Holds(chart, from, to);
        else if (_command.Has("--poses")) Poses(chart, from, to);
        else if (_command.Has("--motion")) Motion(song, chart, from, to);
        else Listing(track, chart, fg, from, to);
    }

    // --score: every part planned blind (no chart fingers, _hand positions or shapes), measured (RiffRind.Charts.Guitar.Hands.FingeringReport).
    // --fingering --sample <list file> --score: the same over every song of a list (file names in the songs folder,
    // one a line; tools/fingering-sample.txt), each part in a line and the sum at the end.
    private RiffRind.Charts.Guitar.Hands.FingeringReport Score(Song scored, bool lines)
    {
        var sum = new RiffRind.Charts.Guitar.Hands.FingeringReport();
        foreach (var t in scored.GuitarParts())
        {
            var c = RiffRind.Charts.ChartFactory.Make(scored, t, new RiffRind.Charts.PlayedBy(_hand, new(_style, _plucking, _scale, _stringSet)));
            var blind = RiffRind.Charts.Guitar.Hands.FingeringPlanner.Plan(c.Notes, c.Strings, c.HandPositions, c.NextOnString, c.Forces, useChart: false,
                arpeggios: _command.Has("--no-arpeggios") ? null : Arpeggios.Find(c.Notes, t.Tuning, t.Shapes, [], useChart: false, look: t.Instrument != Instrument.Bass, chords: t.Chords),
                reach: ReachOf(t), style: _style);
            if (_command.Has("--list"))
            {
                for (var i = 0; i < c.Notes.Length; i++)
                {
                    if (c.Notes[i] is { Fret: > 0, Finger: >= 1 } n && !n.Has(RiffRind.Songs.Guitar.Technique.Tap) && blind.Fingers[i] != n.Finger)
                        Console.WriteLine($"    {n.Time,8:0.000} s{n.String} f{n.Fret}: chart {n.Finger}, planner {blind.Fingers[i]}");
                }
            }

            var anchors = c.HandPositions;
            var report = RiffRind.Charts.Guitar.Hands.FingeringReport.Of(c.Notes, blind, ReachOf(t).ScaleLength,
                anchors.Length == 0 ? null : time => Chart.LowerBound(anchors, time + 1e-6, static h => h.Time) - 1 is >= 0 and var at ? anchors[at].Fret : null);
            if (lines) Console.WriteLine($"{scored.Info.Title} / {t.Name}: {report.Describe()}");
            else Console.WriteLine($"{scored.Info.Title} / {t.Name}: fingers {(report.Charted.Sum() > 0 ? $"{report.Agreement:0.0} % of {report.Charted.Sum()}" : "-")}, violations {report.Violations}");
            sum = sum.Add(report);
        }
        return sum;
    }

    // --fingering <song> --plucking (or --sample <list> --plucking): how the picking _hand is planned to play each
    // part: the share of attacks with a pick, with the fingers and hybrid, where the mode changes, down and up
    // strokes, and quick strokes repeated in one direction (a pick going the same way twice within 0.2 s on single
    // notes, unless it sweeps on to the next string in its direction; --list: where).
    private void Plucked(Song played)
    {
        foreach (var t in played.GuitarParts())
        {
            var c = RiffRind.Charts.ChartFactory.Make(played, t, new RiffRind.Charts.PlayedBy(_hand, new(_style, _plucking, _scale, _stringSet)));
            var attacks = c.Plucking.Attacks;
            int pick = 0, fingers = 0, down = 0, up = 0, same = 0, thumb = 0;
            for (var i = 0; i < attacks.Length; i++)
            {
                var a = attacks[i];
                if (a.With == RiffRind.Charts.Guitar.Hands.PluckWith.Pick)
                {
                    pick++;
                    if (a.Up) up++; else down++;
                    if (i > 0 && attacks[i - 1] is { With: RiffRind.Charts.Guitar.Hands.PluckWith.Pick } b && b.Up == a.Up && a.Time - b.Time < 0.2 && a.LowString == a.HighString && b.LowString == b.HighString && (a.Up ? a.LowString >= b.LowString : a.LowString <= b.LowString)) { same++; if (_command.Has("--list")) Console.WriteLine($"  {b.Time:0.00} then {a.Time:0.00}: {(a.Up ? "up" : "down")} twice, strings {b.LowString} and {a.LowString}{(a.PalmMute ? ", muted" : "")}"); }
                }
                else if (a.With != RiffRind.Charts.Guitar.Hands.PluckWith.None) { fingers++; if (a.With == RiffRind.Charts.Guitar.Hands.PluckWith.Thumb) thumb++; }
            }
            var modes = string.Join(", ", c.Plucking.Modes.Take(8).Select(m => $"{m.Mode.ToString().ToLowerInvariant()} from {m.From:0}"));
            if (c.Plucking.Modes.Length > 8) modes += $", ... ({c.Plucking.Modes.Length} spans)";
            Console.WriteLine($"{played.Info.Artist} - {played.Info.Title} / {t.Name} ({t.Kind.ToString().ToLowerInvariant()}): pick {pick} (down {down}, up {up}, quick repeats {same}), fingers {fingers} (thumb {thumb}); {modes}");
        }
    }

    // --fingering <song> --lint (or --sample <list> --lint): what is plainly _odd in each part's fingering as the game
    // shows it (FingeringLint), counted by kind; --list: where.
    private readonly int[] _odd = new int[Enum.GetValues<RiffRind.Charts.Guitar.Hands.Oddity>().Length];
    private int _linted;

    private void Lint(Song played)
    {
        foreach (var t in played.GuitarParts())
        {
            var c = RiffRind.Charts.ChartFactory.Make(played, t, new RiffRind.Charts.PlayedBy(_hand, new(_style, _plucking, _scale, _stringSet)));
            var found = RiffRind.Charts.Guitar.Hands.FingeringLint.Find(c.Notes, c.Fingering, c.NextOnString);
            _linted += c.Notes.Length;
            foreach (var f in found) _odd[(int)f.Kind]++;
            Console.WriteLine($"{played.Info.Artist} - {played.Info.Title} / {t.Name}: {c.Notes.Length} notes, " + string.Join(", ", found.GroupBy(f => f.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key.ToString().ToLowerInvariant()} {g.Count()}")));
            if (_command.Has("--list"))
            {
                foreach (var f in found)
                {
                    Console.WriteLine($"    {f.Time,8:0.000} {f.Kind.ToString().ToLowerInvariant(),-9}" + (f.Note >= 0 ? $" s{c.Notes[f.Note].String} f{c.Notes[f.Note].Fret} finger {c.Fingering.Fingers[f.Note]}{(c.Fingering.FromChart[f.Note] ? "*" : "")} hand at {c.Fingering.PositionAt(f.Time)}" : "")
                        + (f.Other >= 0 ? $"  after s{c.Notes[f.Other].String} f{c.Notes[f.Other].Fret} finger {c.Fingering.Fingers[f.Other]}{(c.Fingering.FromChart[f.Other] ? "*" : "")}" : ""));
                }
            }
        }
    }

    // --check: every part of the song, from start to end, for what a _hand can't do or wouldn't: fingers jumping
    // or crossing (as --motion), a _hand spanning more than five frets, a finger lying across a string that
    // sounds lower than its fret (it would stop it), barres by other fingers than the index (listed, not wrong),
    // fretted notes without a finger.
    private void Check(Song song)
    {
        foreach (var t in song.GuitarParts())
        {
            var c = RiffRind.Charts.ChartFactory.Make(song, t, new RiffRind.Charts.PlayedBy(_hand, new(_style, _plucking, _scale, _stringSet)));
            if (c.Notes.Length == 0) continue;
            var faults = new SortedDictionary<string, List<double>>();
            void Fault(string what, double at) { if (!faults.TryGetValue(what, out var l)) faults[what] = l = []; if (l.Count == 0 || at - l[^1] > 0.5) l.Add(at); }
            for (var i = 0; i < c.Notes.Length; i++)
                if (c.Notes[i].Fret > 0 && !c.Fingering.Tapped[i] && c.Fingering.Fingers[i] is < 0 or > 4) Fault("fretted note without a finger", c.Notes[i].Time);
            var pose = new RiffRind.Charts.Guitar.Hands.HandPose();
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
    }

    // --load [--from --to]: what the strings ask of the fretting _hand (docs/string-forces.md): the set and its
    // tensions, then every bent or shaken note with the force of its string (newtons), the finger, the fingers behind
    // it, how far the thumb hooks over and the effort left; at the end how often each happens in the part.
    private void Load(Song song, GuitarChart chart, double from, double to)
    {
        var load = chart.Fingering.Load;
        if (!_command.Has("--to")) to = song.Length;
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
            if (!_command.Has("--sum"))
                Console.WriteLine($"{n.Time,8:0.00}  string {n.String} fret {n.Fret,2}  {(n.MaxBend > 0 ? $"+{n.MaxBend:0.##}" : "~"),-5} {load.Peak(i),5:0.0} N  finger {chart.Fingering.Fingers[i]}  behind it {load.Helpers(i)} (wants {load.HelpersWanted(i)})  hook {load.Hook(i):0.00}  effort {effort:0.00}");
        }
        Console.WriteLine($"{bends} bent or shaken notes: {string.Join(", ", helpers.Select((c, k) => $"{c} with {k} behind"))}; thumb more than half over for {hooked}; {hard} harder than easy, the hardest {most:0.00}");
    }

    // --holds: what the plan asks of each finger (HandIntent.Holds) between --from and --to.
    private static void Holds(GuitarChart chart, double from, double to)
    {
        var asked = chart.Fingering.Intent.Holds;
        for (var f = 0; f < asked.Length; f++)
        {
            foreach (var h in asked[f].Where(h => h.Start <= to && h.Until >= from))
                Console.WriteLine($"  finger {f + 1}  {h.Start,8:0.000} to {h.Until,8:0.000}  s{h.String:0} f{h.Fret}{(h.EndFret != h.Fret ? $" to {h.EndFret}" : "")}{(h.Across > 0 ? $" across {h.Across:0}" : "")}{(h.Supports ? " behind a bend" : "")}{(h.Guide ? " guide" : "")}{(h.Hammered ? " hammered" : "")}{(h.PullsOff ? " pulls off" : "")}{(h.Leave != double.MinValue ? $" leaves {h.Leave:0.000}" : "")}  note {h.Note}");
        }
    }

    // --poses: the ghost _hand's pose every 50 ms (per finger: fret, string, press, placed, barre).
    private static void Poses(GuitarChart chart, double from, double to)
    {
        var at = new RiffRind.Charts.Guitar.Hands.HandPose();
        for (var t = from; t < to; t += 0.05)
        {
            chart.Hands.At(t, ref at);
            Console.Write($"  {t,8:0.00}  pos {at.Position,5:0.0}");
            for (var f = 0; f < 4; f++) Console.Write($"  | f{at[f].Fret,5:0.0} s{at[f].String,4:0.0} p{at[f].Press,4:0.0} w{at[f].Placed,4:0.0} b{at[f].Barre,3:0.0}");
            Console.Write($"  | tap f{at.Tap.Fret,5:0.0} s{at.Tap.String,4:0.0} p{at.Tap.Press,4:0.0} w{at.Tap.Placed,4:0.00}");
            Console.WriteLine();
        }
    }

    // --motion: the moments a finger of the ghost _hand moves faster than a _hand does (more than three
    // quarters of a fret or a string in 5 ms; the fastest shifts a chart asks for peak at 0.6-0.7: Hurricane's solo
    // goes 12 frets in 0.16 s), and pressing fingers that cross (a higher finger on a lower fret).
    private void Motion(Song song, GuitarChart chart, double from, double to)
    {
        var pose = new RiffRind.Charts.Guitar.Hands.HandPose();
        var before = pose;
        chart.Hands.At(from, ref before);
        // --motion --trace: the pose itself, a line a sixtieth of a second (the _hand's position, then fret, string,
        // placed and press per finger).
        if (_command.Has("--trace"))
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
                {
                    if (pose[f].Press > 0.9 && pose[g].Press > 0.9 && pose[g].Fret < pose[f].Fret - 0.5 && t - lastCross > 0.25)
                    {
                        crossed++; lastCross = t;
                        Console.WriteLine($"  {t,8:0.000}  finger {g + 1} at fret {pose[g].Fret:0.0} below finger {f + 1} at {pose[f].Fret:0.0}");
                    }
                }
            }
            before = pose;
        }
        Console.WriteLine($"{fast} jumps, {crossed} crossings");
        // (Moves made late although there was time: Hurry.)
        if (!_command.Has("--to")) to = song.Length;
        Hurry.Report(chart, from, to, _command.Has("--list"));
        // What the plan asked of the _hand (HandIntent).
        var intent = chart.Fingering.Intent;
        var held = intent.Holds.SelectMany(h => h).ToArray();
        Console.WriteLine($"{held.Length} holds: {held.Count(h => h.Guide)} guide a shift ({chart.Fingering.Positions.Length - 1} shifts), {held.Count(h => h.Supports)} stand behind a bend, "
            + $"{held.Count(h => h.Early > 0)} land ahead of their chord, {held.Count(h => h.Note >= 0 && h.Start < chart.Notes[h.Note].Time - 1e-9)} are down before their note");
        Console.WriteLine("grips: " + string.Join(", ", Enum.GetValues<RiffRind.Charts.Guitar.Hands.Grip>().Skip(1).Select(g => $"{g} {intent.Grips.Count(s => s.Grip == g)}x {intent.Grips.Where(s => s.Grip == g).Sum(s => s.To - s.From):0} s")));
    }

    // The listing: the notes with their fingers and strokes, and between them the _hand's shifts and what is held.
    private static void Listing(GuitarPart track, GuitarChart chart, RiffRind.Charts.Guitar.Hands.Fingering fg, double from, double to)
    {
        // The arpeggios held (the chart's and those found), as the listing prints them between the notes.
        var heldAt = 0;
        var shift = 0;
        int span = 0, anchor = 0;
        for (var i = 0; i < chart.Notes.Length; i++)
        {
            var n = chart.Notes[i];
            if (n.Time < from || n.Time > to) continue;
            var shifts = fg.Positions;
            // The chart's own held shapes and _hand positions (Rocksmith handshapes and anchors), where it has them.
            for (; span < track.ShapeSpans.Count && track.ShapeSpans[span].Start <= n.Time + 1e-6; span++)
            {
                if (track.ShapeSpans[span] is { } held && held.End >= from && held.Shape >= 0 && held.Shape < track.Shapes.Count)
                    Console.WriteLine($"  {held.Start,8:0.000}  chart shape until {held.End:0.000}{(held.IsArpeggio ? " (arpeggio)" : "")}: {track.Shapes[held.Shape].Name} frets {string.Join(" ", track.Shapes[held.Shape].Frets.Select(f => f < 0 ? "x" : f.ToString()))} fingers {string.Join(" ", track.Shapes[held.Shape].Fingers.Select(f => f < 0 ? "-" : f.ToString()))}");
            }

            for (; anchor < chart.HandPositions.Length && chart.HandPositions[anchor].Time <= n.Time + 1e-6; anchor++)
                if (chart.HandPositions[anchor].Time >= from) Console.WriteLine($"  {chart.HandPositions[anchor].Time,8:0.000}  chart anchor {chart.HandPositions[anchor].Fret} wide {chart.HandPositions[anchor].Width}");
            for (; heldAt < chart.Theory.Arpeggios.Length && chart.Theory.Arpeggios[heldAt].Start <= n.Time + 1e-6; heldAt++)
            {
                if (chart.Theory.Arpeggios[heldAt] is { } a && a.End >= from)
                    Console.WriteLine($"  {a.Start,8:0.000}  {(a.FromChart ? "chart" : "found")} arpeggio until {a.End:0.000}: {chart.Theory.ArpeggioNames[heldAt]} frets {string.Join(" ", a.Shape.Frets.Select(f => f < 0 ? "x" : f.ToString()))} fingers {string.Join(" ", a.Shape.Fingers.Select(f => f < 0 ? "-" : f.ToString()))}");
            }

            while (shift < shifts.Length && shifts[shift].Time <= n.Time + 1e-6)
            {
                if (shifts[shift].Time >= from) Console.WriteLine($"  {shifts[shift].Time,8:0.000}  hand at fret {shifts[shift].Fret}");
                shift++;
            }
            var finger = fg.Tapped[i] ? "tap" : fg.Fingers[i] switch { < 0 => "-", 0 => "T", var f => f.ToString() };
            // The picking _hand's stroke at the note: v down, ^ up (* = the chart's own), ~ tremolo, m palm muted; nothing: not picked.
            var stroke = "";
            foreach (var e in chart.Plucking.Attacks)
            {
                if (Math.Abs(e.Time - n.Time) < 0.003 && n.String >= e.LowString && n.String <= e.HighString)
                    stroke = $"{(e.Up ? "^" : "v")}{(e.FromChart ? "*" : "")}{(e.Tremolo ? "~" : "")}{(e.PalmMute ? "m" : "")}";
            }

            Console.WriteLine($"  {n.Time,8:0.000}  s{n.String} f{n.Fret,-2} {finger + (fg.FromChart[i] ? "*" : ""),-4} {stroke,-4}{(n.Techniques != 0 ? "  " + n.Techniques : "")}{(n.MaxBend > 0 ? $"  bend {n.MaxBend:0.#}" : "")}{(n.SlideTarget > 0 ? $"  slide to {n.SlideTarget}" : "")}{(n.Sustain > 0 ? $"  for {n.Sustain:0.00}" : "")}{(fg.HeldUntil[i] > n.Time + Math.Max(n.Sustain, 0.01) ? $"  held until {fg.HeldUntil[i]:0.000}" : "")}{(fg.HeldFrom[i] < n.Time - 0.01 ? $"  down from {fg.HeldFrom[i]:0.000}" : "")}");
        }
    }
}
