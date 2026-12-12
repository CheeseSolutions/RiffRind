using RiffRind.Dsp.Effects;
using RiffRind.Formats.Nam;
using RiffRind.Formats.Wav;

namespace RiffRind.Audio.Engine.Core;

/// <summary>
/// Turns a <see cref="ChainSpec"/> into a running <see cref="Chain"/>: built-in effects from
/// <see cref="EffectCatalog"/>, plugin blocks from the engine's bridges and native instances, and the files blocks
/// need (amp models, IRs), loaded here. Control thread.
/// </summary>
public static class ChainBuilder
{
    /// <summary>
    /// Builds a chain from <paramref name="spec"/>, reusing instances from <paramref name="current"/> by id and type.
    /// New blocks are prepared for <paramref name="sampleRate"/> (if known) here, on the control thread.
    /// <paramref name="dropped"/> receives the instances no longer used: dispose them only once the audio thread
    /// can't be running <paramref name="current"/> anymore. A block that can't be built (an unknown type, reported in
    /// <paramref name="errors"/>; a plugin block the host couldn't give a bridge or instance, which the host reported)
    /// becomes a <see cref="MissingBlock"/>: the chain keeps the spec's positions.
    /// </summary>
    public static Chain Build(ChainSpec spec, Chain? current, float sampleRate, out List<Effect> dropped, out List<string> errors)
    {
        var reusable = new Dictionary<string, Effect>();
        if (current is not null)
        {
            for (var i = 0; i < current.Blocks.Count; i++)
                if (!reusable.TryAdd(current.IdOf(i), current.Blocks[i])) reusable[$"\0dup{i}"] = current.Blocks[i];
        }

        errors = [];
        var blocks = new List<Effect>();
        var ids = new List<string>();
        foreach (var block in spec.Blocks ?? [])
        {
            if (block?.Type is null)
            {
                errors.Add("block without a type");
                blocks.Add(new MissingBlock(""));
                ids.Add(block?.Id ?? "");
                continue;
            }
            var id = block.Id ?? "";
            var fresh = false;
            if (!reusable.Remove(id, out var effect) || !CanReuse(effect, block))
            {
                if (effect is not null) reusable[id + "\0replaced"] = effect;
                effect = Create(block);
                if (effect is null)
                {
                    if (block.Type is not (BlockTypes.Plugin or BlockTypes.Native)) errors.Add($"unknown effect type \"{block.Type}\"");
                    effect = new MissingBlock(block.Type);
                }
                fresh = true;
            }
            var info = effect.Info;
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
            if (fresh ? resource is not null : resource != effect.ResourceKey)
                if (LoadResource(effect, resource, sampleRate, live: !fresh) is { } loadError) errors.Add($"{id}: {loadError}");
            blocks.Add(effect);
            ids.Add(id);
        }
        dropped = [.. reusable.Values];
        return new Chain([.. blocks], [.. ids]);
    }

    /// <summary>A new block: built in, or one the engine hosts (plugin bridge, native plugin instance).</summary>
    private static Effect? Create(BlockSpec block) =>
        EffectCatalog.Create(block.Type) ?? HostBlock.TryCreate(block) ?? (Effect?)NativeBlock.TryCreate(block);

    /// <summary>Whether an instance can stay in the rebuilt chain for <paramref name="block"/> (same id assumed).</summary>
    private static bool CanReuse(Effect effect, BlockSpec block) => effect switch
    {
        MissingBlock => false, // the plugin may be there now

        HostBlock host => host.Matches(block),
        NativeBlock native => native.Matches(block),
        _ => effect.Info.Type == block.Type,
    };

    /// <summary>Loads <paramref name="path"/> (null unloads) into the block. Returns null or an error; the previous resource stays on error.</summary>
    private static string? LoadResource(Effect effect, string? path, float sampleRate, bool live)
    {
        IDisposable? prepared = null;
        if (path is not null)
        {
            var rate = sampleRate > 0 ? sampleRate : 48000;
            try
            {
                prepared = effect.Info.Resource switch
                {
                    ResourceKind.NamModel => Amp.Prepare(NamFile.Load(path)),
                    ResourceKind.ImpulseResponse => PrepareIr(path, rate),
                    _ => throw new NotSupportedException($"{effect.Info.Name} doesn't take a file."),
                };
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException
                                          or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                return $"{Path.GetFileName(path)}: {e.Message}";
            }
        }
        effect.SetResource(prepared, path, live);
        return null;
    }

    private static IDisposable PrepareIr(string path, float sampleRate)
    {
        var (samples, rate) = WavFile.ReadMono(path);
        return Cab.Prepare(samples, rate, sampleRate);
    }
}
