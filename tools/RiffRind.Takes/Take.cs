using RiffRind.Charts.Guitar;
using RiffRind.Formats.Wav;
using RiffRind.Play.Takes;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

/// <summary>A take recorded in the game with its alignment: the DI, the chart it was played to, and where the chart's times fall in it.</summary>
internal sealed class Take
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

    /// <summary>
    /// The takes a command line names with its first argument: a take's .json, or a folder of them (default
    /// ~/Music/RiffRind/Takes). Says so when there are none.
    /// </summary>
    public static string[] Files(CommandLine command)
    {
        var target = command.Positionals.FirstOrDefault() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "RiffRind", "Takes");
        string[] files = File.Exists(target) ? [target] : Directory.Exists(target) ? Directory.GetFiles(target, "*.json").Order().ToArray() : [];
        if (files.Length == 0) Console.WriteLine($"No takes in {target}");
        return files;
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
            Chart = RiffRind.Charts.ChartFactory.Make(song, track),
            Audio = [.. samples],
            Rate = sidecar.SampleRate,
            Anchors = [.. sidecar.Anchors],
            TuningOffset = sidecar.TuningOffsetCents,
            NoiseRms = sidecar.NoiseRms,
        };
    }
}
