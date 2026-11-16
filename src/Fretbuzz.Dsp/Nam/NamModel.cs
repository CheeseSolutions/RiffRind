using System.Text.Json;

namespace Fretbuzz.Dsp.Nam;

/// <summary>A layer's activation: Tanh, ReLU, Hardtanh, Sigmoid or LeakyReLU (with its slope).</summary>
public readonly record struct NamActivation(string Type, float NegativeSlope = 0.01f);

/// <summary>
/// One layer array of a NAM WaveNet. A1 (.nam 0.5): one kernel size and activation for all layers, a 1×1 head.
/// A2 (.nam 0.6+): per-layer kernel sizes and activations, a causal convolution as the head, optional layer 1×1.
/// </summary>
public sealed record NamLayerArray(
    int InputSize, int ConditionSize, int HeadSize, int Channels, int[] KernelSizes, int[] Dilations,
    NamActivation[] Activations, bool HeadBias, int HeadKernel = 1, int HeadDilation = 1, bool Layer1x1 = true);

/// <summary>
/// A Neural Amp Modeler model file (.nam): JSON with the architecture, its config, a flat weight list and metadata.
/// Supports WaveNet A1 and A2 (non-gated, no FiLM, no grouped convolutions, no head1x1), also inside a
/// SlimmableContainer (TONE3000's current exports), where the full-size model is used.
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
        if (root.TryGetProperty("architecture", out var arch) && arch.GetString() == "SlimmableContainer")
        {
            // Several sizes of the same capture, sorted by max_value; the last (≥ 1) is the full one, NAM's default.
            var submodels = root.GetProperty("config").GetProperty("submodels");
            if (submodels.GetArrayLength() == 0) throw new InvalidDataException("SlimmableContainer without submodels.");
            var full = submodels.EnumerateArray().Last().GetProperty("model");
            return Parse(full, root);
        }
        return Parse(root, root);
    }

    /// <summary>Parses one model; metadata comes from <paramref name="metaRoot"/> first (a container's), then the model's.</summary>
    private static NamModel Parse(JsonElement root, JsonElement metaRoot)
    {
        var architecture = root.GetProperty("architecture").GetString() ?? "";
        var version = root.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
        if (architecture != "WaveNet")
            throw new NotSupportedException($"NAM architecture \"{architecture}\" is not supported yet (only WaveNet).");

        var config = root.GetProperty("config");
        if (config.TryGetProperty("head", out var head) && head.ValueKind != JsonValueKind.Null)
            throw new NotSupportedException("WaveNet with a post-stack head is not supported yet.");
        if (config.TryGetProperty("condition_dsp", out var cdsp) && cdsp.ValueKind != JsonValueKind.Null)
            throw new NotSupportedException("WaveNet with a condition DSP is not supported yet.");

        var arrays = new List<NamLayerArray>();
        foreach (var layer in config.GetProperty("layers").EnumerateArray()) arrays.Add(ParseLayerArray(layer));

        var weights = root.GetProperty("weights");
        var w = new float[weights.GetArrayLength()];
        var i = 0;
        foreach (var x in weights.EnumerateArray()) w[i++] = x.GetSingle();

        JsonElement? MetaValue(string key, JsonValueKind kind)
        {
            foreach (var r in new[] { metaRoot, root })
                if (r.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object &&
                    m.TryGetProperty(key, out var x) && x.ValueKind == kind) return x;
            return null;
        }
        double? Meta(string key) => MetaValue(key, JsonValueKind.Number)?.GetDouble();
        string? MetaString(string key) => MetaValue(key, JsonValueKind.String)?.GetString();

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

    private static NamLayerArray ParseLayerArray(JsonElement layer)
    {
        static bool Has(JsonElement e, string key, out JsonElement value) =>
            e.TryGetProperty(key, out value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.False);
        static bool Active(JsonElement e, string key) =>
            Has(e, key, out var v) && (v.ValueKind == JsonValueKind.True ||
                v.ValueKind == JsonValueKind.Object && (!v.TryGetProperty("active", out var a) || a.ValueKind == JsonValueKind.True));
        static int Int(JsonElement e, string key, int fallback) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;

        var dilations = layer.GetProperty("dilations").EnumerateArray().Select(d => d.GetInt32()).ToArray();
        var n = dilations.Length;
        var channels = layer.GetProperty("channels").GetInt32();

        // Options we don't run (yet): reject with a clear message rather than sound wrong.
        if (Int(layer, "bottleneck", channels) != channels) throw new NotSupportedException("WaveNet with a bottleneck is not supported yet.");
        if (Int(layer, "groups_input", 1) != 1 || Int(layer, "groups_input_mixin", 1) != 1)
            throw new NotSupportedException("WaveNet with grouped convolutions is not supported yet.");
        if (Active(layer, "head1x1")) throw new NotSupportedException("WaveNet with head1x1 is not supported yet.");
        foreach (var film in new[] { "conv_pre_film", "conv_post_film", "input_mixin_pre_film", "input_mixin_post_film",
                     "activation_pre_film", "activation_post_film", "layer1x1_post_film", "head1x1_post_film" })
            if (Active(layer, film)) throw new NotSupportedException("WaveNet with FiLM conditioning is not supported yet.");
        if (Has(layer, "slimmable", out _)) throw new NotSupportedException("Slimmable WaveNet layers are not supported yet.");
        if (layer.TryGetProperty("gated", out var gated) && gated.ValueKind == JsonValueKind.True)
            throw new NotSupportedException("Gated WaveNet layers are not supported yet.");
        if (Has(layer, "gating_mode", out var gating))
        {
            var modes = gating.ValueKind == JsonValueKind.Array ? gating.EnumerateArray().Select(m => m.GetString()) : [gating.GetString()];
            if (modes.Any(m => m != "none")) throw new NotSupportedException("Gated or blended WaveNet layers are not supported yet.");
        }
        if (layer.TryGetProperty("layer1x1", out var l1) && l1.ValueKind == JsonValueKind.Object &&
            l1.TryGetProperty("groups", out var l1g) && l1g.GetInt32() != 1)
            throw new NotSupportedException("WaveNet with grouped convolutions is not supported yet.");
        var layer1x1 = !layer.TryGetProperty("layer1x1", out var l1x) || l1x.ValueKind != JsonValueKind.Object ||
            !l1x.TryGetProperty("active", out var l1a) || l1a.ValueKind == JsonValueKind.True;

        int[] kernels = layer.TryGetProperty("kernel_sizes", out var ks) && ks.ValueKind == JsonValueKind.Array
            ? [.. ks.EnumerateArray().Select(k => k.GetInt32())]
            : [.. Enumerable.Repeat(layer.GetProperty("kernel_size").GetInt32(), n)];
        if (kernels.Length != n) throw new InvalidDataException("kernel_sizes and dilations differ in length.");

        static NamActivation Activation(JsonElement a)
        {
            if (a.ValueKind == JsonValueKind.String) return new(a.GetString()!);
            var type = a.GetProperty("type").GetString()!;
            if (a.TryGetProperty("negative_slopes", out var slopes) && slopes.ValueKind != JsonValueKind.Null)
                throw new NotSupportedException($"Activation \"{type}\" with per-channel slopes is not supported yet.");
            return a.TryGetProperty("negative_slope", out var s) && s.ValueKind == JsonValueKind.Number ? new(type, s.GetSingle()) : new(type);
        }
        var act = layer.GetProperty("activation");
        NamActivation[] activations = act.ValueKind == JsonValueKind.Array
            ? [.. act.EnumerateArray().Select(Activation)]
            : [.. Enumerable.Repeat(Activation(act), n)];
        if (activations.Length != n) throw new InvalidDataException("activation and dilations differ in length.");

        // Head: A2's {"out_channels", "kernel_size", "bias", "head_dilation"?}, or A1's head_size + head_bias (1×1).
        int headSize, headKernel = 1, headDilation = 1;
        bool headBias;
        if (layer.TryGetProperty("head", out var head) && head.ValueKind == JsonValueKind.Object)
        {
            headSize = head.GetProperty("out_channels").GetInt32();
            headKernel = head.GetProperty("kernel_size").GetInt32();
            headDilation = Int(head, "head_dilation", 1);
            headBias = head.GetProperty("bias").ValueKind == JsonValueKind.True;
            if (headKernel < 1 || headDilation < 1) throw new InvalidDataException("Invalid head kernel size or dilation.");
        }
        else
        {
            headSize = layer.GetProperty("head_size").GetInt32();
            headBias = layer.TryGetProperty("head_bias", out var hb) && hb.ValueKind == JsonValueKind.True;
        }

        return new NamLayerArray(
            layer.GetProperty("input_size").GetInt32(), layer.GetProperty("condition_size").GetInt32(), headSize, channels,
            kernels, dilations, activations, headBias, headKernel, headDilation, layer1x1);
    }
}
