using Fretbuzz.Dsp;

namespace Fretbuzz.Audio.Hosting;

/// <summary>The chain block of a native plugin instance (<c>"type": "native"</c>, <c>"instance": id</c>).</summary>
public sealed unsafe class NativeBlock : Effect
{
    public const string TypeId = "native";
    private static readonly EffectInfo MonoInfo = new(TypeId, "Native plugin", "Plugin", []);
    private static readonly EffectInfo StereoInfo = new(TypeId, "Native plugin", "Plugin", [], MakesStereo: true);

    private readonly NativePlugin _plugin;

    public NativeBlock(int instance, NativePlugin plugin) : base(plugin.OutChannels >= 2 ? StereoInfo : MonoInfo)
    {
        Instance = instance;
        _plugin = plugin;
    }

    public int Instance { get; }

    public override bool CanReuseFor(BlockSpec spec) =>
        spec.Type == TypeId && spec.Instance == Instance && NativePlugins.Get(Instance) == _plugin
        && (_plugin.OutChannels >= 2) == Info.MakesStereo;

    protected override int MaxProcessFrames => NativePlugin.MaxFrames;

    public override void Reset() => _plugin.RequestReset();

    protected override void Process(float* left, float* right, int frames) => _plugin.Process(left, right, frames);
}
