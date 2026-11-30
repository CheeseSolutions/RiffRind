using Fretbuzz.Dsp.Effects;
using Fretbuzz.Audio.PluginFormats;

namespace Fretbuzz.Audio.Engine.Core;

/// <summary>The chain block of a native plugin instance (<c>"type": "native"</c>, <c>"instance": id</c>).</summary>
public sealed class NativeBlock : Effect
{
    public const string TypeId = BlockTypes.Native;
    private static readonly EffectInfo MonoInfo = new(TypeId, "Native plugin", "Plugin", []);
    private static readonly EffectInfo StereoInfo = new(TypeId, "Native plugin", "Plugin", [], MakesStereo: true);

    private readonly NativePlugin _plugin;

    public NativeBlock(int instance, NativePlugin plugin) : base(plugin.OutChannels >= 2 ? StereoInfo : MonoInfo)
    {
        Instance = instance;
        _plugin = plugin;
    }

    public int Instance { get; }

    /// <summary>Makes the chain block for <c>"type": "native"</c> specs with an instance id.</summary>
    public static NativeBlock? TryCreate(BlockSpec spec) =>
        spec.Type == TypeId && spec.Wiring?.Instance is { } id && NativePlugins.Get(id) is { } plugin ? new NativeBlock(id, plugin) : null;

    /// <summary>Whether this block can stay in a rebuilt chain for <paramref name="spec"/>.</summary>
    public bool Matches(BlockSpec spec) =>
        spec.Type == TypeId && spec.Wiring?.Instance == Instance && NativePlugins.Get(Instance) == _plugin
        && (_plugin.OutChannels >= 2) == Info.MakesStereo;

    protected override int MaxProcessFrames => NativePlugin.MaxFrames;

    public override void Reset() => _plugin.RequestReset();

    protected override void Process(Span<float> left, Span<float> right) => _plugin.Process(left, right);
}
