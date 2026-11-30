using Fretbuzz.Charts.Guitar;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts;

/// <summary>
/// What of its player a chart is prepared for. Two players for whom this is equal can share a chart.
/// <see cref="GuitarHand"/>: the hand a guitar chart's fingering is planned for (<see cref="GuitarChart.Hand"/>).
/// </summary>
public sealed record PlayedBy(HandSize? GuitarHand = null)
{
    public static PlayedBy Anyone { get; } = new();
}

/// <summary>Prepares a part for playing it: each kind of part has its chart (a guitar part a <see cref="GuitarChart"/>).</summary>
public static class ChartFactory
{
    public static Chart Make(Song song, Part part, PlayedBy? player = null) => part switch
    {
        GuitarPart guitar => new GuitarChart(song, guitar, player?.GuitarHand),
        _ => new Chart(song, part) { PlayedBy = player ?? PlayedBy.Anyone },
    };
}
