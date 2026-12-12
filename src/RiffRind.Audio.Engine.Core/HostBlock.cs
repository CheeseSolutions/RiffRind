using System.Runtime.CompilerServices;
using RiffRind.Dsp.Effects;

namespace RiffRind.Audio.Engine.Core;

/// <summary>
/// The engine's chain block for a host plugin. Runs whole host blocks. Inline: calls the host on the audio thread.
/// Isolated: hands the block to the host's worker and plays the worker's result for the previous block (or that
/// block's dry input if it isn't ready), so the block adds exactly one cycle of latency and can't stall the engine.
/// </summary>
public sealed unsafe class HostBlock : Effect
{
    public const string TypeId = BlockTypes.Plugin;
    private static readonly EffectInfo MonoInfo = new(TypeId, "Plugin", "Plugin", []);
    private static readonly EffectInfo StereoInfo = new(TypeId, "Plugin", "Plugin", [], MakesStereo: true);

    private readonly PluginBridge _bridge;
    private long _cycle;            // isolated: next sequence number
    private long _lastFed = -2;     // isolated: the cycle whose input was handed over last

    public HostBlock(int bridgeId, bool stereo) : base(stereo ? StereoInfo : MonoInfo)
    {
        BridgeId = bridgeId;
        Stereo = stereo;
        _bridge = PluginBridges.Get(bridgeId);
    }

    public int BridgeId { get; }
    public bool Stereo { get; }

    /// <summary>Makes the engine's chain block for plugin specs (<c>"type": "plugin"</c> with a bridge id).</summary>
    public static HostBlock? TryCreate(BlockSpec spec) =>
        spec.Type == TypeId && spec.Wiring?.Bridge is { } id && !PluginBridges.Get(id).IsNull ? new HostBlock(id, spec.Wiring.Stereo) : null;

    /// <summary>Whether this block can stay in a rebuilt chain for <paramref name="spec"/>.</summary>
    public bool Matches(BlockSpec spec) =>
        spec.Type == TypeId && spec.Wiring?.Bridge == BridgeId && (spec.Wiring?.Stereo ?? false) == Stereo;

    protected override int MaxProcessFrames => int.MaxValue;

    public override void Reset() => Volatile.Write(ref _bridge.Header.ResetRequested, 1);

    protected override void Process(Span<float> left, Span<float> right)
    {
        ref var h = ref _bridge.Header;
        if (Volatile.Read(ref h.Faulted) != 0) return; // pass through
        h.Cycles++;
        if (Volatile.Read(ref h.Mode) == (int)BridgeMode.Inline)
        {
            h.LatencyFrames = 0;
            var callback = PluginBridges.Callback;
            if (callback != null)
                fixed (float* l = left, r = right) callback(BridgeId, l, r, left.Length); // r is null for an empty span
            return;
        }
        RunIsolated(ref h, left, right);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RunIsolated(ref BridgeHeader h, Span<float> left, Span<float> right)
    {
        var frames = Math.Min(left.Length, PluginBridge.MaxFrames);
        var stereo = !right.IsEmpty;
        left = left[..frames];
        if (stereo) right = right[..frames];
        var c = _cycle++;
        var k = (int)(c % PluginBridge.Slots);
        ref var slot = ref _bridge.Slot(k);

        // Hand this block over.
        left.CopyTo(new Span<float>(_bridge.InL(k), frames));
        if (stereo) right.CopyTo(new Span<float>(_bridge.InR(k), frames));
        slot.Frames = frames;
        slot.Stereo = stereo ? 1 : 0;
        Volatile.Write(ref slot.InSeq, c);
        Volatile.Write(ref h.Latest, c);
        PluginBridges.Wake();
        h.LatencyFrames = frames;

        // Play the previous block's result (or its dry input).
        var fedPrevious = _lastFed == c - 1;
        _lastFed = c;
        var p = (int)((c - 1 + PluginBridge.Slots) % PluginBridge.Slots);
        ref var prev = ref _bridge.Slot(p);
        if (!fedPrevious || prev.Frames != frames)
        {
            // First block after a start, a re-enable or a block-size change: there is no previous block to play
            // (its input wasn't kept), so one block of silence; the base class fades the block in anyway.
            left.Clear();
            right.Clear();
            return;
        }
        var ready = Volatile.Read(ref prev.OutSeq) == c - 1;
        if (!ready) h.Misses++;
        var srcL = ready ? _bridge.OutL(p) : _bridge.InL(p);
        var srcR = ready ? _bridge.OutR(p) : _bridge.InR(p);
        new Span<float>(srcL, frames).CopyTo(left);
        if (stereo) new Span<float>(prev.Stereo != 0 ? srcR : srcL, frames).CopyTo(right);
    }
}
