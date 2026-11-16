using System.Text.Json;

namespace Fretbuzz.Dsp.Nam;

/// <summary>One layer array of a NAM WaveNet ("A1" architecture, .nam versions 0.5.x).</summary>
public sealed record NamLayerArray(
    int InputSize, int ConditionSize, int HeadSize, int Channels, int KernelSize, int[] Dilations,
    string Activation, bool Gated, bool HeadBias);

/// <summary>
/// A Neural Amp Modeler model file (.nam): JSON with the architecture, its config, a flat weight list and metadata.
/// Only the WaveNet A1 architecture is supported so far (what almost every capture on TONE3000 uses).
/// </summary>
public sealed class NamModel
{
    public required string Version { get; init; }
    public required string Architecture { get; init; }
    public required IReadOnlyList<NamLayerArray> LayerArrays { get; init; }
    public required float[] Weights { get; init; }
    /// <summary>The rate the model was trained at; it must run at that rate (resample otherwise).</summary>
    public double SampleRate { get; init; } = 48000;
    /// <summary>Output loudness in dB (metadata "loudness"), for level normalization. Null if absent.</summary>
    public double? Loudness { get; init; }
    /// <summary>The reamp interface's level in dBu that corresponds to 0 dBFS at the input (calibration), if known.</summary>
    public double? InputLevelDbu { get; init; }
    public double? OutputLevelDbu { get; init; }
    public string? Name { get; init; }

    public static NamModel Load(string path) => Parse(File.ReadAllBytes(path));

    /// <summary>Parses a .nam file. Throws <see cref="NotSupportedException"/> for architectures we can't run yet.</summary>
    public static NamModel Parse(ReadOnlySpan<byte> utf8)
    {
        using var doc = JsonDocument.Parse(utf8.ToArray());
        var root = doc.RootElement;
        var architecture = root.GetProperty("architecture").GetString() ?? "";
        var version = root.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
        if (architecture != "WaveNet")
            throw new NotSupportedException($"NAM architecture \"{architecture}\" is not supported yet (only WaveNet).");

        var config = root.GetProperty("config");
        if (config.TryGetProperty("head", out var head) && head.ValueKind != JsonValueKind.Null)
            throw new NotSupportedException("WaveNet with a post-stack head is not supported yet.");
        if (config.TryGetProperty("condition_dsp", out var cdsp) && cdsp.ValueKind != JsonValueKind.Null)
            throw new NotSupportedException("WaveNet with a condition DSP (A2) is not supported yet.");

        var arrays = new List<NamLayerArray>();
        foreach (var layer in config.GetProperty("layers").EnumerateArray())
        {
            foreach (var key in new[] { "head1x1", "layer1x1", "bottleneck", "groups_input", "film", "kernel_sizes", "gating_mode", "head_kernel_size" })
                if (layer.TryGetProperty(key, out var extra) && extra.ValueKind is not (JsonValueKind.Null or JsonValueKind.False))
                    throw new NotSupportedException($"WaveNet layer option \"{key}\" (newer than A1) is not supported yet.");
            var activation = layer.GetProperty("activation");
            arrays.Add(new NamLayerArray(
                layer.GetProperty("input_size").GetInt32(),
                layer.GetProperty("condition_size").GetInt32(),
                layer.GetProperty("head_size").GetInt32(),
                layer.GetProperty("channels").GetInt32(),
                layer.GetProperty("kernel_size").GetInt32(),
                [.. layer.GetProperty("dilations").EnumerateArray().Select(d => d.GetInt32())],
                activation.ValueKind == JsonValueKind.String ? activation.GetString()! : activation.GetProperty("type").GetString()!,
                layer.TryGetProperty("gated", out var g) && g.ValueKind == JsonValueKind.True,
                layer.TryGetProperty("head_bias", out var hb) && hb.ValueKind == JsonValueKind.True));
        }

        var weights = root.GetProperty("weights");
        var w = new float[weights.GetArrayLength()];
        var i = 0;
        foreach (var x in weights.EnumerateArray()) w[i++] = x.GetSingle();

        double? Meta(string key) =>
            root.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object &&
            m.TryGetProperty(key, out var x) && x.ValueKind == JsonValueKind.Number ? x.GetDouble() : null;
        string? MetaString(string key) =>
            root.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object &&
            m.TryGetProperty(key, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;

        return new NamModel
        {
            Version = version,
            Architecture = architecture,
            LayerArrays = arrays,
            Weights = w,
            SampleRate = root.TryGetProperty("sample_rate", out var sr) && sr.ValueKind == JsonValueKind.Number ? sr.GetDouble() : 48000,
            Loudness = Meta("loudness"),
            InputLevelDbu = Meta("input_level_dbu"),
            OutputLevelDbu = Meta("output_level_dbu"),
            Name = MetaString("name"),
        };
    }
}
