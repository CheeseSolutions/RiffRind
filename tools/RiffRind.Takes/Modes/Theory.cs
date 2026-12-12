using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

internal static class TheoryMode
{
    public static readonly Mode Mode = new("--theory", """
        --theory <song> [--progressions]
            The key the game finds for the song and each section, every guitar part's chord changes with their names
            and degrees as the views show them, and the scales of its single-note passages (~) (docs/theory-labels.md).
            --progressions  each section's progression (=)
        """, [new("--theory"), new("--progressions")], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var song = SongArgument.Open(formats, command.Positionals[0]);
        foreach (var track in song.GuitarParts())
        {
            var chart = RiffRind.Charts.ChartFactory.Make(song, track);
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
            if (command.Has("--progressions"))
            {
                for (var i = 0; i < chart.Sections.Length; i++)
                    if (chart.Theory.Progressions[i].Length > 0) Console.WriteLine($"  = {chart.Sections[i].Name}: {chart.Theory.Progressions[i]}");
            }

            static string Range(PhraseRange r, PhraseNeck n)
            {
                string Note(int midi) => Notes.Name(midi, r.Flats, signs: true);
                var range = r.Last < r.First ? $"{Note(r.First)} down to {Note(r.Last)}" : r.Last > r.First ? $"{Note(r.First)} up to {Note(r.Last)}" : $"{Note(r.Low)} to {Note(r.High)}";
                return !n.HandStays ? range : n.LowFret == n.HighFret ? $"{range} · fret {n.LowFret}" : $"{range} · frets {n.LowFret}–{n.HighFret}";
            }
            foreach (var (phrase, k) in chart.Theory.Phrases.Select((p, k) => (p, k)))
                Console.WriteLine($"  ~ {phrase.Start,7:0.00}-{phrase.End,7:0.00} {(phrase.Repeats ? "(again) " : "")}{phrase.Name} · {Range(phrase.Range, chart.Theory.Necks[k])}");
        }
    }
}
