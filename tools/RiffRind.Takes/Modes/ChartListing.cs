using RiffRind.Charts.Guitar;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

internal static class ChartMode
{
    public static readonly Mode Mode = new("--chart", """
        --chart <song> [part] [--from <s>] [--to <s>]
            The part's note groups as the detection sees them (time, notes per string and fret, techniques, the
            pitches judged), its sections and its uses of the tremolo bar, to see what a passage asks for.
            Default: 30 s from --from.
        """, [new("--chart"), new("--from", 1), new("--to", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var rest = command.Positionals;
        var song = SongArgument.Open(formats, rest[0]);
        var track = song.GuitarParts().FirstOrDefault(t => t.Name == (rest.Length > 1 ? rest[1] : null)) ?? song.GuitarParts()[0];
        var chart = RiffRind.Charts.ChartFactory.Make(song, track);
        Console.WriteLine($"{song.Info.Title} / {track.Name} ({string.Join(", ", song.GuitarParts().Select(t => t.Name))})");
        double from = command.Number("--from", 0), to = command.Number("--to", from + 30);
        foreach (var section in chart.Sections.Where(x => x.Start <= to)) Console.WriteLine($"  section {section.Start,8:0.000}-{section.End,8:0.000}  {section.Name}");
        var bar = track.Bar;
        foreach (var use in bar.Uses.Where(u => u.End >= from && u.Start <= to))
        {
            Console.WriteLine($"  bar {use.Start,8:0.000}-{use.End,8:0.000}  {use.Shape,-7} {use.Lowest:+0.#;-0.#;0}..{use.Highest:+0.#;-0.#;0}  ["
                + string.Join(" ", bar.Points[use.First..(use.Last + 1)].Select(p => $"{p.Time - use.Start:0.00}:{p.Semitones:+0.#;-0.#;0}")) + "]");
        }
        // (How the picking hand works the bar: reached for, or held while it plays.)
        if (chart is GuitarChart guitar)
        {
            foreach (var visit in guitar.Plucking.BarVisits.Where(v => v.Back >= from && v.Leave <= to))
                Console.WriteLine($"  hand {visit.Leave,8:0.000} grip {visit.Grip:0.000} release {visit.Release:0.000} back {visit.Back:0.000}  {visit.How} uses {visit.FirstUse}-{visit.LastUse}");
        }

        for (var gi = 0; gi < chart.Groups.Length; gi++)
        {
            var g = chart.Groups[gi];
            if (g.Time < from || g.Time > to) continue;
            var notes = string.Join(" ", Enumerable.Range(g.First, g.Count).Where(i => chart.GroupOfNote[i] == gi).Select(i => chart.Notes[i])
                .Select(n => $"s{n.String}f{n.Fret}{(n.Techniques != 0 ? "(" + n.Techniques + ")" : "")}{(n.Sustain > 0 ? $"~{n.Sustain:0.00}" : "")}{(n.SlideTo >= 0 ? $" slide>{n.SlideTo}" : "")}{(n.UnpitchedSlideTo >= 0 ? $" slide~>{n.UnpitchedSlideTo}" : "")}{(n.Bend is { Length: > 0 } b ? " bend[" + string.Join(" ", b.Select(p => $"{p.Time - n.Time:0.00}:{p.Semitones:0.#}")) + "]" : "")}"));
            Console.WriteLine($"  #{gi,-4} {g.Time,8:0.000}  {notes,-40} {(g.Unpitched ? "dead" : string.Join("+", g.Midis.Select(m => RiffRind.Music.Notes.Name(m))))}");
        }
    }
}
