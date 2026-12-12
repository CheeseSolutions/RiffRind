using RiffRind.Songs.Library;

internal static class LearnIndexMode
{
    public static readonly Mode Mode = new("--index", """
        --index <folder> [count]
            Builds the Learn index's facts (docs/learn.md §7) for the songs in a folder (the first <count> by name),
            timing the import and the facts apart. With a count of 10 or less: what each part's sections hold in short.
        """, [new("--index")], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var rest = command.Positionals;
        var folder = rest[0];
        var limit = rest.Length > 1 && int.TryParse(rest[1], out var l) ? l : int.MaxValue;
        var songFiles = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => formats.Any(x => x.Accepts(f))).OrderBy(f => f).Take(limit).ToArray();
        var import = new System.Diagnostics.Stopwatch();
        var facts = new System.Diagnostics.Stopwatch();
        var failed = 0;
        var all = new System.Text.StringBuilder(); // every section's facts, for the hash at the end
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
                    var f = RiffRind.Learn.Index.SongFacts.Of(song);
                    facts.Stop();
                    foreach (var part in f.Parts)
                    {
                        foreach (var x in part.Sections)
                        {
                            all.Append(song.Info.Title).Append('|').Append(part.Name).Append('|').Append(x.Name).Append('|').Append(x.Key).Append('|').AppendJoin(' ', x.ChordNames).Append('|').Append(x.Progression)
                                .Append('|').AppendJoin(',', x.Counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}={c.Value}"))
                                .Append('|').AppendJoin(',', x.Kinds.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}={c.Value}")).Append('\n');
                        }
                    }

                    if (!verbose) continue;
                    Console.WriteLine($"{song.Info.Artist} – {song.Info.Title} ({f.Bpm:0} bpm)");
                    foreach (var part in f.Parts)
                    {
                        Console.WriteLine($"  {part.Name} [{string.Join(' ', part.Tuning)}]");
                        foreach (var s in part.Sections)
                        {
                            Console.WriteLine($"    {s.Name,-12} {s.Key,-10} {s.NotesPerSecond,4:0.0}/s frets {s.LowFret}-{s.HighFret} chords {string.Join(' ', s.ChordNames)} | {s.Progression} | " +
                                string.Join(", ", s.Counts.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}")) +
                                (s.Scales.Count > 0 ? " | " + string.Join(", ", s.Scales.Select(x => $"{x.Name} {x.Seconds:0}s")) : ""));
                        }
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
        // (What a change to the index or to the theory under it must leave alone: compare this line before and after.)
        Console.WriteLine($"facts {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(all.ToString())))[..16]}");
        Console.WriteLine($"{songFiles.Length} files ({failed} failed): import {import.Elapsed.TotalSeconds:0.0} s, facts {facts.Elapsed.TotalSeconds:0.0} s");
    }
}
