using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Synth;
using static Common;

/// <summary>
/// A real song: its recording against (1) the chart's own tone translated to RiffRind effects, (2) a chain assembled
/// by ear, (3) the chart's tone refined by ear. The part is played by the synthesized guitar through each, so the
/// results can be heard next to the recording.
/// </summary>
static class RealSong
{
    public static void Run(IReadOnlyList<ISongFormat> formats, string file, string? trackName, string? toneName, double? from, double? to, string outFolder)
    {
        var song = formats.OpenAsPlayed(file);
        var track = trackName is null ? song.GuitarParts()[0] : song.GuitarParts().First(t => t.Name.Contains(trackName, StringComparison.OrdinalIgnoreCase));
        var range = from is { } f ? (From: f, To: to ?? f + 14) : Passage(track, toneName, 14, shortNotes: true);
        var tone = toneName ?? track.ToneAt(range.From + 0.1);
        var folder = Path.Combine(outFolder, Clean($"{song.Info.Title} - {track.Name} - {(tone.Length > 0 ? tone : "tone")}"));
        var report = new StringWriter();
        void Say(string line) { Console.WriteLine(line); report.WriteLine(line); }

        Say($"{song.Info.Artist} - {song.Info.Title} / {track.Name}, tone \"{tone}\", {range.From:0.0}-{range.To:0.0} s");
        var target = Audio(song, range.From, range.To + 1);
        var di = PartSynth.Render(track, range.From, range.To, Render.Rate);
        var notes = Features.Score(track, range.From, range.To);
        var targetFeatures = Features.Of(target, notes);
        Say($"  {notes.Count} notes, {targetFeatures.LongNotes} held long enough for modulation, {targetFeatures.EchoNotes} stopped by the next on their string");
        Write(Path.Combine(folder, "0 recording.wav"), target);
        Write(Path.Combine(folder, "1 dry guitar.wav"), di);
        var bass = track.Role == PartRole.Bass;

        var definition = track.ToneDefinitions.FirstOrDefault(d => d.Name == tone);
        if (definition is not null)
        {
            var chain = Blocks(definition);
            var loss = Loss.Between(targetFeatures, Features.Of(Render.Run(chain, di), notes));
            Say($"\n  The chart's tone ({string.Join(", ", definition.Blocks.Select(b => b.Source))}):\n{Describe(chain)}\n    distance {loss}");
            Write(Path.Combine(folder, "2 chart tone.wav"), Render.Run(chain, di));
            WriteTone(Path.Combine(folder, "2 chart tone.json"), $"{song.Info.Title} {tone} (chart)", chain);
        }
        else
        {
            Say("\n  The chart doesn't describe this tone.");
        }

        Say("\n  By ear:");
        var matcher = new Matcher(di, notes, targetFeatures, bass, Say) { InMix = true };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var byEar = matcher.Assemble();
        Say($"  Result ({matcher.Evaluations} chains tried in {watch.Elapsed.TotalSeconds:0} s):\n{Describe(byEar.Chain)}\n    distance {byEar.Loss}");
        Write(Path.Combine(folder, "3 by ear.wav"), Render.Run(byEar.Chain, di));
        WriteTone(Path.Combine(folder, "3 by ear.json"), $"{song.Info.Title} {tone} (by ear)", byEar.Chain);

        if (definition is not null)
        {
            Say("\n  The chart's tone, refined by ear:");
            matcher = new Matcher(di, notes, targetFeatures, bass, Say) { InMix = true };
            var refined = matcher.Refine(Blocks(definition));
            Say($"  Result:\n{Describe(refined.Chain)}\n    distance {refined.Loss}");
            Write(Path.Combine(folder, "4 chart tone refined.wav"), Render.Run(refined.Chain, di));
            WriteTone(Path.Combine(folder, "4 chart tone refined.json"), $"{song.Info.Title} {tone} (refined)", refined.Chain);
        }
        File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
        Console.WriteLine($"\n  → {folder}");
    }

    public static string Clean(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
