// Development tool: what the game makes of songs and of recorded playing, listed and measured on the command line
// (detection over recorded takes, the fingering plan and the ghost hands, theory labels, the synthesized guitar, the
// keyboard's plan, the Learn index). Each mode is in Modes/ with its options and its part of the usage text.
// usage: dotnet run -c Release --project tools/Fretbuzz.Takes -- --help
using Fretbuzz.Formats.All;
using Fretbuzz.Formats.Rocksmith;

internal static class Program
{
    // The first whose flag is on the command line runs. (--keys before --fingering: the keyboard has a --fingering of its own.)
    private static readonly Mode[] Modes =
    [
        Dump.Mode, OpenStringsMode.Mode, LearnIndexMode.Mode, TheoryMode.Mode, KeysMode.Mode, FingeringMode.Mode, ChartMode.Mode, CompareMode.Mode,
        SynthMode.Mode, WaitMode.Mode, FollowMode.Mode, TranscribeMode.Mode, OnsetsMode.Mode, ReplayMode.Mode,
    ];

    private static string Usage =>
        "usage: dotnet run -c Release --project tools/Fretbuzz.Takes -- <one of>\n\n"
        + string.Join("\n\n", Modes.OrderBy(m => m.Flag is not null).Select(m => m.Usage))
        + "\n\n" + SongArgument.Forms + "\n\n" + SampleList.Form + "\n\n"
        + "--help prints this.";

    private static int Main(string[] args)
    {
        if (args.Contains("--help")) { Console.WriteLine(Usage); return 0; }
        var mode = Modes.First(m => m.Flag is null || args.Contains(m.Flag));
        try
        {
            mode.Run(CommandLine.Parse(args, mode.Options), StandardFormats.Songs(RocksmithKeys.DefaultPath));
            return 0;
        }
        catch (CommandLineException e)
        {
            Console.Error.WriteLine(Usage);
            Console.Error.WriteLine($"\n{(mode.Flag is null ? "" : mode.Flag + ": ")}{e.Message}");
            return 2;
        }
    }
}
