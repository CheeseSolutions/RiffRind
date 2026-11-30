using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fretbuzz.Audio.Engine;

/// <summary>
/// One block of a chain as stored in tones and sent to the engine. What only the engine needs (the plugin hosts fill
/// it in on the copy they send) is in <see cref="Wiring"/>, which a stored tone never has (<see cref="ChainSpec.Stored"/>).
/// </summary>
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
    /// <summary>Native plugins (type "native"): plugin state saved by the plugin, base64. Stored in presets.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? State { get; set; }
    /// <summary>Engine side only: how a plugin block is connected. Null in a stored tone and for the built-in effects.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BlockWiring? Wiring { get; set; }
}

/// <summary>How the engine reaches a plugin block, filled in by the plugin hosts on the chain they send.</summary>
/// <param name="Bridge">Host plugins (type "plugin"): the bridge the host set up for the block (ADR 0007).</param>
/// <param name="Instance">Native plugins (type "native"): the engine instance the host created for the block (ADR 0008).</param>
/// <param name="Stereo">Host plugins: the plugin's output is stereo.</param>
public sealed record BlockWiring(int? Bridge = null, int? Instance = null, bool Stereo = false);

/// <summary>A serial effect chain (one per input).</summary>
public sealed record ChainSpec
{
    public List<BlockSpec> Blocks { get; set; } = [];

    /// <summary>This chain as a tone stores it: without the engine side's <see cref="BlockSpec.Wiring"/>.</summary>
    public ChainSpec Stored() =>
        Blocks.TrueForAll(b => b.Wiring is null) ? this : this with { Blocks = Blocks.ConvertAll(b => b with { Wiring = null }) };

    public string ToJson() => JsonSerializer.Serialize(this, ChainJson.Default.ChainSpec);

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, ChainJson.Default.ChainSpec);

    public static ChainSpec FromJson(string json) => JsonSerializer.Deserialize(json, ChainJson.Default.ChainSpec) ?? new ChainSpec();

    public static ChainSpec FromJson(ReadOnlySpan<byte> utf8) => JsonSerializer.Deserialize(utf8, ChainJson.Default.ChainSpec) ?? new ChainSpec();
}

/// <summary>
/// The chain as the C ABI carries it (fb_chain_set): camelCase like the native plugin messages (ADR 0007, 0008).
/// Tones store chains in the app's own files, with the app's own options (AppCoreJson).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ChainSpec))]
internal sealed partial class ChainJson : JsonSerializerContext;

/// <summary>Block types the engine provides besides the built-in effects (the host resolves them before sending a chain).</summary>
public static class BlockTypes
{
    /// <summary>A C# plugin running in the host, connected by <see cref="BlockWiring.Bridge"/> (ADR 0007).</summary>
    public const string Plugin = "plugin";
    /// <summary>A CLAP/VST3 plugin instance inside the engine, <see cref="BlockWiring.Instance"/> (ADR 0008).</summary>
    public const string Native = "native";
}
