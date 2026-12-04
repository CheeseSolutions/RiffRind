using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs.Library;

internal static class SynthMode
{
    public static readonly Mode Mode = new("--synth", """
        --synth <song> [part] <out.wav> [--from <s>] [--to <s>]
            The part played by the synthesized guitar of the song tones' Listen (PartSynth), as a dry DI recording at
            48 kHz that starts at --from (to replay with --wait, --follow or --transcribe). Default: 20 s from --from.
        """, [new("--synth"), new("--from", 1), new("--to", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        var rest = command.Positionals;
        var song = SongArgument.Open(formats, rest[0]);
        var track = rest.Length > 2 ? song.GuitarParts().First(t => t.Name == rest[1]) : song.GuitarParts()[0];
        double from = command.Number("--from", 0), to = command.Number("--to", from + 20);
        var samples = Fretbuzz.Synth.PartSynth.Render(track, from, to, 48000);
        using (var writer = new Fretbuzz.Formats.Wav.WavWriter(rest[^1], 1, 48000)) writer.Write(samples);
        Console.WriteLine($"{rest[^1]}: {song.Info.Title} / {track.Name}, {from:0.00}-{to:0.00} s, {samples.Length / 48000.0:0.0} s");
    }
}

internal static class CompareMode
{
    public static readonly Mode Mode = new("--compare", """
        --compare <take.json> [--through fuzz|lead|crunch] [--out <folder>]
            The synthesized guitar against the real DI take of the same chart, note by note (Compare.cs).
            --through  both through a chain of the built-in effects first (Through.cs)
            --out      writes both as WAVs into the folder, to listen
        """, [new("--compare", 1), new("--through", 1), new("--out", 1)], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        if (Take.Load(command.Value("--compare")!, formats) is { } compared) Compare.Run(compared, command.Value("--through"), command.Value("--out"));
    }
}
