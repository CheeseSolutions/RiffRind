using RiffRind.Music;
using RiffRind.Music.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

/// <summary>
/// Which hand and finger plays each note of a part on a keyboard: the part's own where it writes them, the plan's
/// for the rest (<see cref="HandSplit"/>, <see cref="KeyFingeringPlanner"/>; docs/keyboard-hands.md). Indexed like
/// the chart's sounds.
/// </summary>
public sealed class KeyFingering
{
    /// <summary>Per sound: its hand (<see cref="KeyHand.None"/>: no key plays it).</summary>
    public KeyHand[] Hands { get; }
    /// <summary>Per sound: its finger, 1 the thumb to 5 (<see cref="KeyFinger"/>; 0: none).</summary>
    public byte[] Fingers { get; }
    /// <summary>The hand it was planned for.</summary>
    public KeyReach Reach { get; }

    private KeyFingering(KeyHand[] hands, byte[] fingers, KeyReach reach) => (Hands, Fingers, Reach) = (hands, fingers, reach);

    /// <summary>
    /// The fingering of <paramref name="sounds"/> for hands of <paramref name="size"/>.
    /// <paramref name="hands"/>, <paramref name="fingers"/>: what the part writes per sound (null: nothing);
    /// <paramref name="pedal"/>: when the sustain pedal is down.
    /// </summary>
    public static KeyFingering Plan(PartNote[] sounds, KeyHand[]? hands = null, byte[]? fingers = null, IReadOnlyList<PedalSpan>? pedal = null, HandSize? size = null)
    {
        var reach = KeyReach.Of(size);
        var split = HandSplit.Of(sounds, hands ?? new KeyHand[sounds.Length], reach);
        var written = fingers ?? new byte[sounds.Length];
        var planned = new byte[sounds.Length];
        PedalSpan[] spans = [.. pedal ?? []];
        KeyFingeringPlanner.Plan(sounds, split, KeyHand.Left, written, spans, reach, planned);
        KeyFingeringPlanner.Plan(sounds, split, KeyHand.Right, written, spans, reach, planned);
        return new KeyFingering(split, planned, reach);
    }

    /// <summary>The fingering of a part: a keyboard part's written hands, fingers and pedal are kept
    /// (<paramref name="useWritten"/>: false plans blind, to measure the plan against them).</summary>
    public static KeyFingering Plan(Chart chart, HandSize? size = null, bool useWritten = true)
    {
        if (chart.Part is not KeyboardPart keyboard) return Plan(chart.Sounds, size: size);
        var notes = keyboard.Sorted(); // the chart's sounds follow this order
        return Plan(chart.Sounds, [.. notes.Select(n => n.Hand)], useWritten ? [.. notes.Select(n => (byte)Math.Clamp(n.Finger, 0, KeyFinger.Count))] : null, keyboard.Pedal, size);
    }
}
