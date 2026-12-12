using System.Globalization;
using System.Text;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

// --dump <song or list file> ...: everything the game works out per part, written out in full so that two builds can
// be compared byte for byte (a refactoring that should change nothing). Per part: the theory labels (chord names and
// numerals, keys, section titles, progressions, scale phrases and their positions, arpeggios), the fingering (per
// note finger, tapped, from the chart, held from/until, lies from/to; the hand's positions), the hand's pose and the
// pick's every 10 ms. "lessons" stands for the exercise of every Watch and Try step of every lesson.
internal static class Dump
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    public static readonly Mode Mode = new("--dump", """
        --dump <song | list file (.txt, a path a line) | lessons> ...
            Everything the game works out per guitar part, written out in full so that two builds can be compared byte
            for byte (scripts/prove.sh): theory labels, the fingering, the hand's pose and the pick's every 10 ms.
            lessons stands for the exercise of every Watch and Try step of every lesson.
        """, [new("--dump")], (command, formats) => Run(command.Positionals, f => formats.OpenAsPlayed(f), Console.Out));

    public static void Run(IEnumerable<string> what, Func<string, Song> open, TextWriter output)
    {
        foreach (var item in what)
        {
            if (item == "lessons")
            {
                foreach (var lesson in RiffRind.Learn.Curriculum.All)
                {
                    var steps = lesson.Build(RiffRind.Learn.Guitar.GuitarContext.Standard).Steps;
                    for (var k = 0; k < steps.Count; k++)
                    {
                        if (steps[k] switch { RiffRind.Learn.WatchStep w => w.Exercise.Song, RiffRind.Learn.TryStep t => t.Exercise.Song, _ => null } is { } song)
                            Song($"lesson:{lesson.Id}:{k}", song, output);
                    }
                }
                continue;
            }
            var files = File.Exists(item) && item.EndsWith(".txt") ? File.ReadAllLines(item).Where(l => l.Length > 0) : [item];
            foreach (var file in files)
            {
                Song song;
                try { song = open(file); }
                catch (Exception e) { output.WriteLine($"# {Path.GetFileName(file)}: {e.GetType().Name}"); continue; }
                Song(Path.GetFileName(file), song, output);
            }
        }
    }

    private static string F(double v) => v.ToString("R", C);
    private static string F(float v) => v.ToString("R", C);

    private static void Song(string name, Song song, TextWriter o)
    {
        foreach (var track in song.GuitarParts())
        {
            var chart = RiffRind.Charts.ChartFactory.Make(song, track);
            o.WriteLine($"# {name} / {track.Name}");
            var th = chart.Theory;
            o.WriteLine($"key {th.Key?.Name() ?? "-"}");
            for (var s = 0; s < th.SectionTitles.Length; s++)
                o.WriteLine($"section {s} {th.SectionTitles[s]} | {th.SectionKeys[s]?.Name() ?? "-"} | change {th.KeyChanges[s]} | {th.Progressions[s]}");
            for (var c = 0; c < th.ChordNames.Length; c++) o.WriteLine($"chord {c} {th.ChordNames[c]} {th.ChordNumerals[c]}");
            for (var k = 0; k < th.Phrases.Length; k++)
            {
                var (p, r, n) = (th.Phrases[k], th.Phrases[k].Range, th.Necks[k]);
                // (The range as it was printed when the frets were part of it: the dumps stay comparable.)
                var range = $"PhraseRange {{ First = {r.First}, Last = {r.Last}, Low = {r.Low}, High = {r.High}, LowFret = {n.LowFret}, HighFret = {n.HighFret}, Flats = {r.Flats}, HandStays = {n.HandStays} }}";
                o.WriteLine($"phrase {F(p.Start)} {F(p.End)} {p.Name} {range} {p.Repeats} {n.Wanders} {string.Join(' ', n.Positions.Select(Position))}");
            }
            for (var a = 0; a < th.Arpeggios.Length; a++)
            {
                var h = th.Arpeggios[a];
                o.WriteLine($"arpeggio {F(h.Start)} {F(h.End)} {string.Join(',', h.Shape.Frets)} {string.Join(',', h.Shape.Fingers)} {h.Chord?.ToString() ?? "-"} {h.FromChart} {th.ArpeggioNames[a]} {string.Join(' ', th.ArpeggioPositions[a].Select(Position))}");
            }
            var fg = chart.Fingering;
            for (var i = 0; i < chart.Notes.Length; i++)
                o.WriteLine($"note {i} s{chart.Notes[i].String} f{chart.Notes[i].Fret} finger {fg.Fingers[i]} tap {fg.Tapped[i]} chart {fg.FromChart[i]} held {F(fg.HeldFrom[i])}..{F(fg.HeldUntil[i])} lies {fg.LiesFrom[i]}-{fg.LiesTo[i]} hand {chart.HandAt(chart.Notes[i].Time)?.Fret.ToString(C) ?? "-"}");
            o.WriteLine("positions " + string.Join(' ', fg.Positions.ToArray().Select(p => $"{F(p.Time)}:{p.Fret}")));
            foreach (var e in chart.Plucking.Attacks) o.WriteLine($"pick {e}");
            // (The tremolo bar, where the part has one: its uses and how the hand works them.)
            foreach (var u in track.Bar.Uses) o.WriteLine($"bar {u}");
            foreach (var v in chart.Plucking.BarVisits) o.WriteLine($"barhand {v}");
            var barred = track.Bar.Any;
            var pose = new HandPose();
            var pick = new PluckPose();
            var plucked = chart.Plucking.Attacks.Any(a => a.With != PluckWith.Pick);
            var line = new StringBuilder();
            var end = Math.Max(song.Length, chart.Notes.Length > 0 ? chart.Notes[^1].Time + 2 : 0);
            for (var n = 0; n * 0.01 < end; n++)
            {
                var t = n * 0.01;
                chart.Hands.At(t, ref pose);
                chart.Plucking.At(t, ref pick);
                line.Clear().Append("t ").Append(F(t)).Append(' ').Append(F(pose.Position)).Append(' ').Append(F(pose.Presence));
                for (var f = 0; f < 4; f++) Finger(line, pose[f]);
                Finger(line, pose.Tap);
                line.Append(" | ").Append(F(pick.Row)).Append(' ').Append(F(pick.Through)).Append(' ').Append(F(pick.Mute)).Append(' ')
                    .Append(F(pick.Swing)).Append(' ').Append(F(pick.Arm)).Append(' ').Append(F(pick.Rest));
                // (The plucking fingers, where the part has any: their string, touch and pull.)
                if (plucked)
                {
                    line.Append(" | ").Append(F(pick.Home));
                    for (var f = 0; f < 4; f++) line.Append(' ').Append(F(pick[f].String)).Append(' ').Append(F(pick[f].Touch)).Append(' ').Append(F(pick[f].Pull));
                }
                if (barred) line.Append(" | ").Append(F(pick.Bar)).Append(' ').Append(F(pick.BarHold)).Append(' ').Append(F(pick.BarPush)).Append(' ').Append(F(pick.BarShown));
                o.WriteLine(line);
            }
        }
    }

    private static string Position(ScalePosition p) => $"{p.String}/{p.Fret}{(p.Root ? "R" : "")}{p.Degree}";

    private static void Finger(StringBuilder line, in FingerPose p) =>
        line.Append(" |").Append(' ').Append(F(p.Fret)).Append(' ').Append(F(p.String)).Append(' ').Append(F(p.Press)).Append(' ').Append(F(p.Placed))
            .Append(' ').Append(F(p.Barre)).Append(' ').Append(F(p.Wire)).Append(' ').Append(F(p.Light)).Append(' ').Append(F(p.Lift))
            .Append(' ').Append(F(p.Pick)).Append(' ').Append(F(p.Flick)).Append(' ').Append(F(p.Drag)).Append(' ').Append(F(p.Raised));
}
