// S7: can a song's tone be assembled without the user choosing every block? Two sources are tried, and both together:
//   - the chart's own description (a Rocksmith arrangement lists its tones' gear; RocksmithTones translates it),
//   - the recording (Matcher: score-informed features of the song's audio, a chain assembled by trying).
// usage: dotnet run -c Release --project tools/spikes/S7.ToneMatch -- <command>
//   examples [folder]                 chains we know, hidden from the matcher, at rising complexity; writes WAVs to compare
//   song <file> [track] [--tone name] [--from s] [--to s] [--out folder]
//                                     a real song: the chart's tone, the chain by ear, and the chart's tone refined by ear
//   gear                              how much of the library's tone gear the translation covers
// See docs/spikes/S7-tone-matching.md.
using System.Globalization;
using System.Text.Json;
using RiffRind.Audio.Files;
using RiffRind.Formats.All;
using RiffRind.Formats.Rocksmith;
using RiffRind.Formats.Wav;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "RiffRind");
var songs = Path.Combine(music, "Songs");
var formats = StandardFormats.Songs(RocksmithKeys.DefaultPath);
string? Option(string name) => Array.IndexOf(args, name) is var at and >= 0 && at + 1 < args.Length ? args[at + 1] : null;
var positional = args.Where((a, i) => !a.StartsWith("--") && (i == 0 || !args[i - 1].StartsWith("--"))).ToArray();

switch (positional.FirstOrDefault())
{
    case "examples": Examples.Run(formats, songs, positional.ElementAtOrDefault(1) ?? Path.Combine(music, "ToneMatch")); break;
    case "song":
        RealSong.Run(formats, positional[1], positional.ElementAtOrDefault(2), Option("--tone"),
            Option("--from") is { } f ? double.Parse(f) : null, Option("--to") is { } t ? double.Parse(t) : null,
            Option("--out") ?? Path.Combine(music, "ToneMatch"));
        break;
    case "gear": Gear.Run(formats, songs); break;
    default: Console.WriteLine("commands: examples [folder] | song <file> [track] [--tone name] [--from s] [--to s] [--out folder] | gear"); break;
}

static class Common
{
    public static List<Block> Blocks(SongTone tone) => [.. tone.Blocks.Select(b => new Block(b.Type, new Dictionary<string, float>(b.Params)))];

    /// <summary>
    /// The stretch of a part that shows a tone best: many notes, all in that tone; held ones (modulation shows on them)
    /// and ones stopped by the next note on their string (reverb shows after them; a delay after the short ones,
    /// <paramref name="shortNotes"/> asks for those).
    /// </summary>
    public static (double From, double To) Passage(GuitarPart track, string? tone, double seconds, bool shortNotes = false)
    {
        var best = (From: 0.0, Score: -1.0);
        var end = track.End;
        for (var from = 0.0; from + seconds <= end + seconds / 2; from += 1)
        {
            var to = from + seconds;
            if (tone is not null && (track.ToneAt(from + 0.1) != tone || track.ToneAt(to - 0.1) != tone)) continue;
            double score = 0;
            foreach (var n in Features.Score(track, from, to)) score += (n.End - n.Start >= 0.6 ? 4 : n.End - n.Start >= 0.3 ? 2 : 1) + (n.Stopped ? shortNotes && n.End - n.Start < 0.4 ? 8 : 4 : 0);
            if (score > best.Score) best = (from, score);
        }
        return (best.From, best.From + seconds);
    }

    /// <summary>The song's own audio from <paramref name="from"/> to <paramref name="to"/> (chart seconds), at 48 kHz.</summary>
    public static (float[] L, float[]? R) Audio(Song song, double from, double to)
    {
        var audio = song.Audio ?? throw new InvalidOperationException("the song has no audio");
        using var reader = StandardFormats.Audio.Open(audio.Open(), audio.Format);
        var all = reader.ReadAll();
        int channels = reader.Channels, rate = reader.SampleRate;
        var left = new float[(int)((to - from) * Render.Rate)];
        var right = channels > 1 ? new float[left.Length] : null;
        for (var i = 0; i < left.Length; i++)
        {
            var position = (from + audio.Offset + (double)i / Render.Rate) * rate;
            var frame = (long)position;
            if (frame < 0 || (frame + 1) * channels + channels > all.Length) continue;
            var t = (float)(position - frame);
            left[i] = all[frame * channels] + t * (all[(frame + 1) * channels] - all[frame * channels]);
            if (right is not null) right[i] = all[frame * channels + 1] + t * (all[(frame + 1) * channels + 1] - all[frame * channels + 1]);
        }
        return (left, right);
    }

    /// <summary>Writes a WAV at about −20 dBFS (so files compare by sound, not by level), stereo when there is a right channel.</summary>
    public static void Write(string path, float[] left, float[]? right = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        double sum = 0;
        var peak = 1e-9f;
        for (var i = 0; i < left.Length; i++)
        {
            sum += left[i] * left[i];
            peak = Math.Max(peak, Math.Abs(left[i]));
            if (right is not null) peak = Math.Max(peak, Math.Abs(right[i]));
        }
        var gain = Math.Min(0.1f / (float)Math.Sqrt(sum / left.Length + 1e-12), 0.97f / peak);
        var channels = right is null ? 1 : 2;
        var data = new float[left.Length * channels];
        for (var i = 0; i < left.Length; i++)
        {
            data[i * channels] = left[i] * gain;
            if (right is not null) data[i * channels + 1] = right[i] * gain;
        }
        if (File.Exists(path)) File.Delete(path);
        using var writer = new WavWriter(path, channels, Render.Rate);
        writer.Write(data);
    }

    public static void Write(string path, (float[] L, float[]? R) signal) => Write(path, signal.L, signal.R);

    /// <summary>A chain as a tone file of the app (copy it into ~/.local/share/CheeseHub/RiffRind/tones to play it).</summary>
    public static void WriteTone(string path, string name, IReadOnlyList<Block> chain)
    {
        var blocks = chain.Select((b, i) => new Dictionary<string, object>
        {
            ["Id"] = $"{b.Type}{i + 1}",
            ["Type"] = b.Type,
            ["Enabled"] = true,
            ["Params"] = b.P,
        }).ToList();
        var tone = new Dictionary<string, object> { ["Name"] = name, ["Chain"] = new Dictionary<string, object> { ["Blocks"] = blocks } };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(tone, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static string Describe(IEnumerable<Block> chain) => string.Join("\n", chain.Select(b => $"      {b}"));
}
