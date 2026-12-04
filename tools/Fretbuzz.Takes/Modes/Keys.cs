using Fretbuzz.Charts;
using Fretbuzz.Songs.Library;

internal static class KeysMode
{
    public static readonly Mode Mode = new("--keys", """
        --keys <song|demo> [part] [--wav <file> [--from <s>] [--to <s>]]
            A song's keyboard parts as the game reads them (docs/keyboard.md): notes, range, hands, groups to judge,
            sections. demo is the built-in keyboard demo.
            --wav  plays the part on the built-in keys into a WAV (default: 20 s from --from)
        --keys <song|demo> [part] --fingering [--list [--from <s>] [--to <s>]] [--motion <t1,t2,...>] [--score] [--lint]
            The plan for the hands (docs/keyboard-hands.md): how many notes each hand and finger takes. Any part: a
            guitar's is played on the keys by its pitches.
            --list    the fingers moment by moment (a written finger the plan would choose otherwise is marked)
            --motion  where the plan has each hand at those moments
            --score   the plan made without the written fingers, against them
            --lint    what looks wrong in it (--list: where)
        --keys --sample <list file> --fingering
            Score and lint over every file of a list (tools/keys-fingering-sample.txt).
        --keys --pig <folder>
            The plan against the PIG dataset's fingerings, for whoever has it under its terms (docs/keyboard-hands.md,
            section 1; it is not downloaded by this project, and this never read a real file).
        All of them: --hand small|medium|large  the hand the plan is made for (default medium).
        """,
        [new("--keys"), new("--pig", 1), new("--sample", 1), new("--fingering"), new("--list"), new("--from", 1), new("--to", 1), new("--motion", 1),
            new("--score"), new("--lint"), new("--hand", 1), new("--wav", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        if (command.Value("--pig") is { } pig)
        {
            KeysFingering.Pig(command, pig);
            return;
        }
        if (command.Value("--sample") is { } sample)
        {
            KeysFingering.Sample(command, SampleList.Read(sample), formats);
            return;
        }
        var rest = command.Positionals;
        var warnings = new List<string>();
        var song = SongArgument.Open(formats, rest[0], warnings);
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
        if (command.Has("--fingering"))
        {
            KeysFingering.Run(command, song, rest.Length > 1 ? rest[1] : null);
            return;
        }
        foreach (var section in song.Sections.Take(12)) Console.WriteLine($"  section {section.Name}: {section.Start:0.00}-{section.End:0.00}");
        if (command.Value("--wav") is { } wav && parts.Count > 0)
        {
            var part = parts.FirstOrDefault(x => rest.Length > 1 && x.Name == rest[1]) ?? parts[0];
            double from = command.Number("--from", 0), to = command.Number("--to", from + 20);
            var samples = Fretbuzz.Synth.PartSynth.Render(part, from, to, 48000);
            using (var writer = new Fretbuzz.Formats.Wav.WavWriter(wav, 1, 48000)) writer.Write(samples);
            Console.WriteLine($"{wav}: {part.Name}, {from:0.00}-{to:0.00} s, {samples.Length / 48000.0:0.0} s, peak {samples.Max(MathF.Abs):0.00}");
        }
    }
}
