using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Views.Guitar;

/// <summary>What the highway's neck and its camera agree on.</summary>
internal static class Neck
{
    /// <summary>The frets a neck has unless the player chooses otherwise: the common 22.</summary>
    public const int DefaultFrets = 22;

    /// <summary>The frets the neck has: the player's <paramref name="frets"/>, or more when the chart goes higher.</summary>
    public static int Frets(GuitarChart chart, int frets = DefaultFrets) => Math.Max(frets, chart.MaxFret);

    /// <summary>Open strings and chords without fretted notes are drawn across at least this many frets of the hand.</summary>
    public const int OpenWidth = 4;

    /// <summary>
    /// The frets an open string or an open chord is drawn across at <paramref name="time"/>: from the hand position's
    /// first fret, at least <see cref="OpenWidth"/> wide (the first frets without a hand position). In frets: the
    /// wires (from, to).
    /// </summary>
    public static (int From, int To) OpenSpan(GuitarChart chart, double time)
    {
        var hand = chart.HandAt(time);
        var from = (hand?.Fret ?? 1) - 1;
        return (from, from + Math.Max(OpenWidth, hand?.Width ?? OpenWidth));
    }

    /// <summary>Harmonics are drawn taller than other notes.</summary>
    public static float GemHalfHeight(in GuitarNote note) =>
        note.Has(Technique.Harmonic) || note.Has(Technique.PinchHarmonic) ? 0.13f : 0.085f;
}
