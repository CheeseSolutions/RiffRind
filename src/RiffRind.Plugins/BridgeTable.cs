using System.Runtime.InteropServices;
using RiffRind.Audio.Engine;

namespace RiffRind.Plugins;

/// <summary>
/// The plugin instance behind each engine bridge, for the engine's inline callback and the isolated worker. Process
/// wide because the engine is (one engine per process) and the callback is a plain function pointer without context;
/// <see cref="PluginHost"/> fills it.
/// </summary>
internal static unsafe class BridgeTable
{
    private static readonly PluginInstance?[] Instances = new PluginInstance?[EngineAbi.MaxBridges];

    public static PluginInstance? Get(int bridge) => (uint)bridge < (uint)Instances.Length ? Volatile.Read(ref Instances[bridge]) : null;

    public static void Set(int bridge, PluginInstance? instance) => Volatile.Write(ref Instances[bridge], instance);

    /// <summary>What the engine calls for an inline bridge, on the audio thread (rr_plugin_callback).</summary>
    public static nint Callback => (nint)(delegate* unmanaged<int, float*, float*, int, int>)&Inline;

    [UnmanagedCallersOnly]
    private static int Inline(int bridge, float* left, float* right, int frames)
    {
        Get(bridge)?.Run(new Span<float>(left, frames), right == null ? default : new Span<float>(right, frames));
        return 0;
    }
}
