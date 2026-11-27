using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>What the highway's neck and its camera agree on.</summary>
internal static class Neck
{
    /// <summary>The frets the neck has: a whole guitar neck (24), or more when the chart goes higher.</summary>
    public static int Frets(ChartData chart) => Math.Max(24, chart.MaxFret + 1);

    /// <summary>Open strings and chords without fretted notes are drawn across at least this many frets of the hand.</summary>
    public const int OpenWidth = 4;

    /// <summary>
    /// The frets an open string or an open chord is drawn across at <paramref name="time"/>: from the hand position's
    /// first fret, at least <see cref="OpenWidth"/> wide (the first frets without a hand position). In frets: the
    /// wires (from, to).
    /// </summary>
    public static (int From, int To) OpenSpan(ChartData chart, double time)
    {
        var hand = chart.HandAt(time);
        var from = (hand?.Fret ?? 1) - 1;
        return (from, from + Math.Max(OpenWidth, hand?.Width ?? OpenWidth));
    }

    /// <summary>Harmonics are drawn taller than other notes.</summary>
    public static float GemHalfHeight(in Note note) =>
        note.Has(Technique.Harmonic) || note.Has(Technique.PinchHarmonic) ? 0.13f : 0.085f;
}
