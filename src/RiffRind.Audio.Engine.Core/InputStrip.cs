using System.Numerics.Tensors;
using RiffRind.Dsp;
using RiffRind.Dsp.Effects;
using RiffRind.Dsp.Instruments;

namespace RiffRind.Audio.Engine.Core;

/// <summary>
/// One of the engine's inputs: its gain, what plays into it besides the captured signal (a feed, a note source's
/// voice), its effect chain with a switch in progress, and its meters. Made up front, one per possible input;
/// <see cref="Process"/> runs on the audio thread and never allocates. The fields say who writes them.
/// </summary>
internal sealed class InputStrip
{
    // Written by control threads (single stores are atomic), read once per callback.
    /// <summary>The gain asked for (linear).</summary>
    public float Gain = 1f;
    /// <summary>The chain, published by reference (<see cref="EngineCore.SetChain"/>).</summary>
    public Chain Chain = Chain.Empty;
    /// <summary>A chain waiting to replace <see cref="Chain"/> (ADR 0014): the audio thread fades this input's chain
    /// output out, swaps at silence and fades back in, so a switch never clicks.</summary>
    public Chain? Pending;
    /// <summary>A feed's ring (mono samples added before the chain) and a note source's ring (ADR 0023), each
    /// published by pointer; 0: none.</summary>
    public nint Feed, Notes;
    /// <summary>Which of the backend's inputs this is; −1: a generated input, nothing is captured.</summary>
    public int BackendInput;

    // The audio thread's own.
    public float CurrentGain = 1f, SwitchGain = 1f, RmsSmoothed;
    /// <summary>The voice that plays the note source (only the audio thread touches it).</summary>
    public readonly KeysVoice Voice = new();

    // Written by the audio thread, read by control threads.
    public float Peak;
    public long Clips;

    public void ResetMeters() => (Peak, RmsSmoothed, Clips) = (0, 0, 0);

    /// <summary>
    /// One block: the captured <paramref name="input"/> (empty: none) × gain (ramped over the block against zipper
    /// noise), plus the feed and the note source's voice, through the chain, added to the stereo mix.
    /// <paramref name="chainL"/>, <paramref name="chainR"/>, <paramref name="dryL"/>, <paramref name="dryR"/> and
    /// <paramref name="played"/> are the cycle's scratch, a block long.
    /// </summary>
    public void Process(ReadOnlySpan<float> input, Span<float> chainL, Span<float> chainR, Span<float> dryL, Span<float> dryR, Span<float> played,
        Span<float> mixL, Span<float> mixR, int rate, float rmsCoefficient)
    {
        var frames = chainL.Length;
        var target = Volatile.Read(ref Gain);
        var gain = CurrentGain;
        var step = (target - gain) / frames;
        float peak = 0, sumSq = 0;
        var clipped = false;
        if (!input.IsEmpty)
        {
            for (var i = 0; i < input.Length; i++)
            {
                gain += step;
                var x = input[i] * gain;
                var ax = MathF.Abs(x);
                if (ax > peak) peak = ax;
                if (ax >= 1f) clipped = true;
                sumSq += x * x;
                chainL[i] = x;
            }
        }
        else
        {
            chainL.Clear();
        }
        // A feed plays into the input (after the meters: they show the guitar).
        var feed = Volatile.Read(ref Feed);
        if (feed != 0)
        {
            var fed = played[..new NativeFloatRing(feed).Read(played)];
            TensorPrimitives.Add(chainL[..fed.Length], fed, chainL);
        }
        // A note source plays into the input: what was played since the last block starts or stops now. Its level
        // is the input's on the meters (there is no guitar on a generated input).
        var notes = Volatile.Read(ref Notes);
        var voice = Voice;
        if (notes != 0)
        {
            var ring = new NativeNoteRing(notes);
            while (ring.Read(out var note))
            {
                if (note.Velocity > 0) voice.NoteOn(note.Pitch, note.Velocity);
                else voice.NoteOff(note.Pitch);
            }
        }
        else if (voice.Active)
        {
            voice.AllOff(); // the source is gone: nothing hangs
        }

        if (voice.Active)
        {
            played.Clear();
            voice.Render(played, rate);
            TensorPrimitives.Add(chainL, played, chainL);
            var loudest = TensorPrimitives.MaxMagnitude(played);
            if (MathF.Abs(loudest) > peak) peak = MathF.Abs(loudest);
            sumSq += TensorPrimitives.SumOfSquares(played);
        }
        CurrentGain = target;
        if (clipped) Clips++;
        if (peak > Volatile.Read(ref Peak)) Volatile.Write(ref Peak, peak);
        RmsSmoothed += rmsCoefficient * (sumSq / frames - RmsSmoothed);

        // A chain switch: fade this input's chain out, swap at silence, fade back in (ADR 0014).
        var switchGain = SwitchGain;
        var pending = Volatile.Read(ref Pending);
        if (pending is not null && switchGain <= 0)
        {
            Volatile.Write(ref Chain, pending);
            Volatile.Write(ref Pending, null);
            pending = null;
        }
        var chain = Volatile.Read(ref Chain);
        var stereo = chain.Process(chainL, chainR, rate, dryL, dryR);
        var right = stereo ? chainR : chainL;
        if (pending is null && switchGain >= 1)
        {
            TensorPrimitives.Add(mixL, chainL, mixL);
            TensorPrimitives.Add(mixR, right, mixR);
        }
        else
        {
            var fade = (pending is null ? 1f : -1f) / (float)(EngineCore.SwitchFadeSeconds * rate);
            for (var i = 0; i < frames; i++)
            {
                switchGain = Math.Clamp(switchGain + fade, 0f, 1f);
                mixL[i] += chainL[i] * switchGain;
                mixR[i] += right[i] * switchGain;
            }
            SwitchGain = switchGain;
        }
    }
}
