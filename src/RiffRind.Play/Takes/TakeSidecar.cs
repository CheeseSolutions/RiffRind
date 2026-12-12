using System.Text.Json;

namespace RiffRind.Play.Takes;

/// <summary>A verdict the game gave live while a take was recorded.</summary>
public readonly record struct TakeVerdict(string Kind, long Id, int Midi, bool Hit);

/// <summary>
/// The JSON next to a take's WAV (M9): which song and track was played, how detection was set up, the alignment of
/// chart time to WAV samples, and the live verdicts. Written by <see cref="PlayDetection"/>, read by tools/RiffRind.Takes.
/// </summary>
public sealed record TakeSidecar
{
    public required string SongPath { get; init; }
    /// <summary>Which song of the file (archives can hold several).</summary>
    public int SongIndex { get; init; }
    public string SongFormat { get; init; } = "";
    public string Title { get; init; } = "";
    public string Track { get; init; } = "";
    public int SampleRate { get; init; }
    public string Strictness { get; init; } = "";
    public double TuningOffsetCents { get; init; }
    public double NoiseRms { get; init; }
    /// <summary>(chart seconds, sample in the WAV) pairs.</summary>
    public IReadOnlyList<(double Chart, long Sample)> Anchors { get; init; } = [];
    public IReadOnlyList<TakeVerdict> Verdicts { get; init; } = [];

    /// <summary>The sidecar of a take's WAV.</summary>
    public static string PathFor(string wav) => System.IO.Path.ChangeExtension(wav, ".json");

    public void Write(string path)
    {
        using var file = File.Create(path);
        using var w = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
        w.WriteStartObject();
        w.WriteString("songPath", SongPath);
        w.WriteNumber("songIndex", SongIndex);
        w.WriteString("songFormat", SongFormat);
        w.WriteString("title", Title);
        w.WriteString("track", Track);
        w.WriteNumber("sampleRate", SampleRate);
        w.WriteString("strictness", Strictness);
        w.WriteNumber("tuningOffsetCents", TuningOffsetCents);
        w.WriteNumber("noiseRms", NoiseRms);
        w.WriteString("note", "anchors: [chart seconds, sample in this WAV]; verdicts: what the game judged live");
        w.WriteStartArray("anchors");
        foreach (var (chart, sample) in Anchors)
        {
            w.WriteStartArray();
            w.WriteNumberValue(chart);
            w.WriteNumberValue(sample);
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteStartArray("verdicts");
        foreach (var v in Verdicts)
        {
            w.WriteStartObject();
            w.WriteString("kind", v.Kind);
            w.WriteNumber("id", v.Id);
            w.WriteNumber("midi", v.Midi);
            w.WriteBoolean("hit", v.Hit);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>Reads a sidecar. Throws <see cref="JsonException"/> or <see cref="KeyNotFoundException"/> for a broken one.</summary>
    public static TakeSidecar Read(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var r = doc.RootElement;
        string Text(string key) => r.TryGetProperty(key, out var v) ? v.GetString() ?? "" : "";
        return new TakeSidecar
        {
            SongPath = r.GetProperty("songPath").GetString()!,
            SongIndex = r.GetProperty("songIndex").GetInt32(),
            SongFormat = Text("songFormat"),
            Title = Text("title"),
            Track = Text("track"),
            SampleRate = r.GetProperty("sampleRate").GetInt32(),
            Strictness = Text("strictness"),
            TuningOffsetCents = r.TryGetProperty("tuningOffsetCents", out var t) ? t.GetDouble() : 0,
            NoiseRms = r.TryGetProperty("noiseRms", out var n) ? n.GetDouble() : 0,
            Anchors = [.. r.GetProperty("anchors").EnumerateArray().Select(a => (a[0].GetDouble(), a[1].GetInt64()))],
            Verdicts = r.TryGetProperty("verdicts", out var vs)
                ? [.. vs.EnumerateArray().Select(v => new TakeVerdict(v.GetProperty("kind").GetString() ?? "", v.GetProperty("id").GetInt64(),
                    v.GetProperty("midi").GetInt32(), v.GetProperty("hit").GetBoolean()))]
                : [],
        };
    }
}
