using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fretbuzz.Engine;

/// <summary>One block of a chain as stored in presets and sent to the engine.</summary>
public sealed record BlockSpec
{
    /// <summary>Stable id within the chain: a rebuilt chain keeps the instance (and its tails) of a block with the same id and type.</summary>
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>Parameter values by id; missing ones take their defaults.</summary>
    public Dictionary<string, float> Params { get; set; } = [];
    /// <summary>The file the block uses (amp model, IR), for types with a <see cref="ResourceKind"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Resource { get; set; }
    /// <summary>Host plugins (type "plugin"): which plugin effect, as "assembly/effect id". Stored in presets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Plugin { get; set; }
    /// <summary>Host plugins: run on the audio thread (no added latency, exposed to the app's GC) instead of isolated.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Inline { get; set; }
    /// <summary>Host plugins, engine side only: the bridge the host set up for this block.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Bridge { get; set; }
    /// <summary>Native plugins (type "native"): plugin state saved by the plugin, base64. Stored in presets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? State { get; set; }
    /// <summary>Native plugins, engine side only: the engine instance the host created for this block.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Instance { get; set; }
    /// <summary>Host plugins, engine side only: the plugin's output is stereo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Stereo { get; set; }
}

/// <summary>A serial effect chain (one per input).</summary>
public sealed record ChainSpec
{
    public List<BlockSpec> Blocks { get; set; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, ChainJson.Default.ChainSpec);

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, ChainJson.Default.ChainSpec);

    public static ChainSpec FromJson(string json) => JsonSerializer.Deserialize(json, ChainJson.Default.ChainSpec) ?? new ChainSpec();

    public static ChainSpec FromJson(ReadOnlySpan<byte> utf8) => JsonSerializer.Deserialize(utf8, ChainJson.Default.ChainSpec) ?? new ChainSpec();
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ChainSpec))]
internal sealed partial class ChainJson : JsonSerializerContext;

/// <summary>Block types the engine provides besides the built-in effects (the host resolves them before sending a chain).</summary>
public static class BlockTypes
{
    /// <summary>A C# plugin running in the host, connected by <see cref="BlockSpec.Bridge"/> (ADR 0007).</summary>
    public const string Plugin = "plugin";
    /// <summary>A CLAP/VST3 plugin instance inside the engine, <see cref="BlockSpec.Instance"/> (ADR 0008).</summary>
    public const string Native = "native";
}
