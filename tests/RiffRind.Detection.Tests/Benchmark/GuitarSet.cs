using System.Text.Json;
using RiffRind.Formats.Wav;

namespace RiffRind.Detection.Benchmark;

/// <summary>An annotated note: onset, duration, MIDI pitch (rounded from GuitarSet's float), string (0 = low E).</summary>
public readonly record struct Expected(double Time, double Duration, int Midi, int String, double RawMidi);

public sealed record Take(string Name, string Player, string Style, float[] Audio, int Rate, Expected[] Notes);

/// <summary>Loads GuitarSet (CC BY 4.0): JAMS annotations + mono pickup mix WAVs.</summary>
public static class GuitarSet
{
    public static readonly int[] Tuning = [40, 45, 50, 55, 59, 64];

    public static IEnumerable<string> Names(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "annotation"), "*.jams", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension).OfType<string>().Order();

    public static Take Load(string root, string name)
    {
        var jams = Directory.EnumerateFiles(Path.Combine(root, "annotation"), name + ".jams", SearchOption.AllDirectories).First();
        var wav = Directory.EnumerateFiles(Path.Combine(root, "audio_mono-pickup_mix"), name + "_mix.wav", SearchOption.AllDirectories).First();
        var notes = new List<Expected>();
        using (var doc = JsonDocument.Parse(File.ReadAllBytes(jams)))
        {
            foreach (var a in doc.RootElement.GetProperty("annotations").EnumerateArray())
            {
                if (a.GetProperty("namespace").GetString() != "note_midi") continue;
                var source = a.GetProperty("annotation_metadata").GetProperty("data_source").GetString();
                var s = int.Parse(source ?? "0");
                foreach (var d in Data(a.GetProperty("data")))
                {
                    var midi = d.Value;
                    notes.Add(new Expected(d.Time, d.Duration, (int)Math.Round(midi), s, midi));
                }
            }
        }
        float[] audio;
        int rate;
        using (var reader = new WavReader(File.OpenRead(wav)))
        {
            rate = reader.SampleRate;
            var ch = reader.Channels;
            var all = new List<float>((int)Math.Max(0, reader.Frames));
            var buffer = new float[4096 * ch];
            int n;
            while ((n = reader.Read(buffer)) > 0)
            {
                for (var i = 0; i < n; i++)
                {
                    float sum = 0;
                    for (var c = 0; c < ch; c++) sum += buffer[i * ch + c];
                    all.Add(sum / ch);
                }
            }

            audio = [.. all];
        }
        var parts = name.Split('_');
        return new Take(name, parts[0], parts[^1], audio, rate, [.. notes.OrderBy(n => n.Time).ThenBy(n => n.String)]);
    }

    /// <summary>JAMS data is a list of observations, or (older files) columns of arrays.</summary>
    private static IEnumerable<(double Time, double Duration, double Value)> Data(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in data.EnumerateArray())
                yield return (d.GetProperty("time").GetDouble(), d.GetProperty("duration").GetDouble(), d.GetProperty("value").GetDouble());
            yield break;
        }
        var t = data.GetProperty("time").EnumerateArray().Select(e => e.GetDouble()).ToArray();
        var du = data.GetProperty("duration").EnumerateArray().Select(e => e.GetDouble()).ToArray();
        var v = data.GetProperty("value").EnumerateArray().Select(e => e.GetDouble()).ToArray();
        for (var i = 0; i < t.Length; i++) yield return (t[i], du[i], v[i]);
    }
}
