using System.Runtime.CompilerServices;
using RiffRind.Charts.Keyboard.Hands;

namespace RiffRind.Charts.Keyboard;

/// <summary>
/// How a chart is played on a keyboard: which hand and finger takes each note (<see cref="KeyFingering"/>) and where
/// the hands are at any time (<see cref="KeyHandMotion"/>). It is worked out from the chart's pitches, so any part a
/// keyboard seat plays has it, a guitar's too; that is why it hangs beside the chart and not on a chart type of the
/// keyboard's own. Built once per chart, when it is first asked for (the hand size is the chart's player's:
/// <see cref="PlayedBy.Hand"/>).
/// </summary>
public sealed class KeyHands
{
    public KeyFingering Fingering { get; }
    public KeyHandMotion Motion { get; }

    private KeyHands(Chart chart)
    {
        Fingering = KeyFingering.Plan(chart, chart.PlayedBy.Hand);
        Motion = new KeyHandMotion(chart.Sounds, Fingering);
    }

    private static readonly ConditionalWeakTable<Chart, KeyHands> Made = [];

    public static KeyHands Of(Chart chart) => Made.GetValue(chart, static c => new KeyHands(c));
}
