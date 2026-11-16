using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Dsp.Effects;

namespace Fretbuzz.Dsp;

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

    public string ToJson() => JsonSerializer.Serialize(this, DspJson.Default.ChainSpec);

    public static ChainSpec FromJson(string json) => JsonSerializer.Deserialize(json, DspJson.Default.ChainSpec) ?? new ChainSpec();

    public static ChainSpec FromJson(ReadOnlySpan<byte> utf8) => JsonSerializer.Deserialize(utf8, DspJson.Default.ChainSpec) ?? new ChainSpec();
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ChainSpec))]
public sealed partial class DspJson : JsonSerializerContext;

/// <summary>The built-in effect types.</summary>
public static class EffectCatalog
{
    public static readonly IReadOnlyList<EffectInfo> All =
    [
        Gate.Type, Compressor.Type, Wah.Type, Drive.OverdriveType, Drive.DistortionType, Drive.FuzzType,
        Amp.Type, Cab.Type, Equalizer.Type, Chorus.Type, Flanger.Type, Phaser.Type, Delay.Type, Reverb.Type, Volume.Type,
    ];

    public static EffectInfo? Find(string type) => All.FirstOrDefault(i => i.Type == type);

    public static Effect? Create(string type) => type switch
    {
        "gate" => new Gate(),
        "compressor" => new Compressor(),
        "wah" => new Wah(),
        "overdrive" => new Drive(DriveKind.Overdrive),
        "distortion" => new Drive(DriveKind.Distortion),
        "fuzz" => new Drive(DriveKind.Fuzz),
        "amp" => new Amp(),
        "cab" => new Cab(),
        "eq" => new Equalizer(),
        "chorus" => new Chorus(),
        "flanger" => new Flanger(),
        "phaser" => new Phaser(),
        "delay" => new Delay(),
        "reverb" => new Reverb(),
        "volume" => new Volume(),
        _ => null,
    };
}

/// <summary>
/// A built chain: an immutable list of effect instances. Published to the audio thread by reference; editing a chain
/// means building a new one (<see cref="Build"/>), which keeps the instances of unchanged blocks.
/// </summary>
public sealed unsafe class Chain
{
    private readonly Effect[] _blocks;

    public static readonly Chain Empty = new([]);

    private Chain(Effect[] blocks) => _blocks = blocks;

    public IReadOnlyList<Effect> Blocks => _blocks;

    /// <summary>Whether the output is stereo (some block makes it so).</summary>
    public bool IsStereo => _blocks.Any(b => b.Info.MakesStereo);

    /// <summary>
    /// Builds a chain from <paramref name="spec"/>, reusing instances from <paramref name="current"/> by id and type.
    /// New blocks are prepared for <paramref name="sampleRate"/> (if known) here, on the control thread.
    /// <paramref name="dropped"/> receives the instances no longer used: dispose them only once the audio thread
    /// can't be running <paramref name="current"/> anymore. Unknown types are skipped and reported in <paramref name="errors"/>.
    /// </summary>
    public static Chain Build(ChainSpec spec, Chain? current, float sampleRate, out List<Effect> dropped, out List<string> errors,
        Func<BlockSpec, Effect?>? external = null)
    {
        var reusable = new Dictionary<string, Effect>();
        var ids = new List<string>();
        if (current is not null)
            for (var i = 0; i < current._blocks.Length; i++)
                if (!reusable.TryAdd(current.IdOf(i), current._blocks[i])) reusable[$"\0dup{i}"] = current._blocks[i];
        errors = [];
        var blocks = new List<Effect>();
        foreach (var block in spec.Blocks ?? [])
        {
            if (block?.Type is null) { errors.Add("block without a type"); continue; }
            var info = EffectCatalog.Find(block.Type);
            var id = block.Id ?? "";
            Effect? effect;
            var fresh = false;
            if (info is null)
            {
                // Not built in: maybe a block the engine's host provides (plugins).
                if (reusable.Remove(id, out effect) && !effect.CanReuseFor(block)) { reusable[id + "\0replaced"] = effect; effect = null; }
                if (effect is null)
                {
                    effect = external?.Invoke(block);
                    if (effect is null) { errors.Add($"unknown effect type \"{block.Type}\""); continue; }
                    fresh = true;
                }
                info = effect.Info;
            }
            else if (!reusable.Remove(id, out effect) || !effect.CanReuseFor(block))
            {
                if (effect is not null) reusable[id + "\0replaced"] = effect;
                effect = EffectCatalog.Create(block.Type)!;
                fresh = true;
            }
            for (var p = 0; p < info.Params.Length; p++)
                effect.SetParam(p, block.Params is not null && block.Params.TryGetValue(info.Params[p].Id, out var v) ? v : info.Params[p].Default);
            effect.Enabled = block.Enabled;
            if (fresh)
            {
                effect.SnapParams();
                if (sampleRate > 0) effect.SetSampleRate(sampleRate);
            }
            // Files: loaded here (control thread). A running block swaps behind a short output dip.
            var resource = info.Resource == ResourceKind.None || string.IsNullOrWhiteSpace(block.Resource) ? null : block.Resource;
            if (fresh ? resource is not null : resource != effect.ResourcePath)
                if (effect.LoadResource(resource, sampleRate, live: !fresh) is { } loadError) errors.Add($"{id}: {loadError}");
            blocks.Add(effect);
            ids.Add(id);
        }
        dropped = [.. reusable.Values];
        return new Chain([.. blocks]) { _ids = [.. ids] };
    }

    private string[] _ids = [];
    private string IdOf(int index) => index < _ids.Length ? _ids[index] : $"#{index}";

    /// <summary>
    /// Runs the chain in place on <paramref name="left"/> (and <paramref name="right"/> once a block made the signal
    /// stereo). Returns whether <paramref name="right"/> holds a separate channel. Audio thread.
    /// </summary>
    public bool Process(float* left, float* right, int frames, float sampleRate, float* scratchL, float* scratchR)
    {
        var stereo = false;
        foreach (var block in _blocks)
        {
            if (block.SampleRate != sampleRate) block.SetSampleRate(sampleRate);
            if (!stereo && block.Info.MakesStereo)
            {
                Buffer.MemoryCopy(left, right, frames * sizeof(float), frames * sizeof(float));
                stereo = true;
            }
            block.Run(left, stereo ? right : null, frames, scratchL, scratchR);
        }
        return stereo;
    }
}
