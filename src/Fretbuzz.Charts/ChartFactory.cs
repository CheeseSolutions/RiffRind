using Fretbuzz.Charts.Guitar;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts;

/// <summary>
/// What of its player a chart is prepared for. Two players for whom this is equal can share a chart.
/// <see cref="GuitarHand"/>, <see cref="GuitarStyle"/>: the hand a guitar chart's fingering is planned for and the
/// school it fingers by (<see cref="GuitarChart.Hand"/>, <see cref="GuitarChart.Style"/>; null: a medium hand, rock);
/// <see cref="GuitarPlucking"/>: a pick or the fingers, as chosen for the part (not the player's: it is here because
/// charts that differ in it can't be shared either); <see cref="GuitarScaleMm"/>: the scale length of the neck the
/// player holds (<see cref="GuitarChart.ScaleLength"/>; null: the usual one of the part's instrument);
/// <see cref="GuitarStrings"/>: the string set on it (<see cref="StringSet.Id"/>; null: the usual one).
/// </summary>
public sealed record PlayedBy(HandSize? GuitarHand = null, FingeringStyle? GuitarStyle = null, Guitar.Hands.PluckChoice GuitarPlucking = Guitar.Hands.PluckChoice.Pick,
    double? GuitarScaleMm = null, string? GuitarStrings = null)
{
    public static PlayedBy Anyone { get; } = new();
}

/// <summary>Prepares a part for playing it: each kind of part has its chart (a guitar part a <see cref="GuitarChart"/>).</summary>
public static class ChartFactory
{
    public static Chart Make(Song song, Part part, PlayedBy? player = null) => part switch
    {
        GuitarPart guitar => new GuitarChart(song, guitar, player?.GuitarHand, player?.GuitarStyle, player?.GuitarPlucking ?? Guitar.Hands.PluckChoice.Pick, player?.GuitarScaleMm, player?.GuitarStrings),
        _ => new Chart(song, part) { PlayedBy = player ?? PlayedBy.Anyone },
    };
}
