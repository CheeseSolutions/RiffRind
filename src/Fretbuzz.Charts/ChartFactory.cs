using Fretbuzz.Charts.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts;

/// <summary>
/// What of its player a chart is prepared for. Two players for whom this is equal can share a chart.
/// <see cref="Hand"/>: the size of the hands a fingering is planned for (null: medium); <see cref="Guitar"/>: what a
/// guitar chart needs besides; <see cref="On"/>: the kind of instrument in the player's hands (null: the part's own),
/// which decides what is planned (a guitar part played on keys has no fretting hand to plan).
/// </summary>
public sealed record PlayedBy(HandSize? Hand = null, GuitarPlayedBy? Guitar = null, InstrumentKind? On = null)
{
    public static PlayedBy Anyone { get; } = new();

    /// <summary>How a guitar is played (the usual way when nothing was said).</summary>
    public GuitarPlayedBy Guitar { get; init; } = Guitar ?? GuitarPlayedBy.Usual;
}

/// <summary>
/// How a guitar chart's player plays. <see cref="Style"/>: the school the chart is fingered by
/// (<see cref="GuitarChart.Style"/>; null: rock); <see cref="Plucking"/>: a pick or the fingers, as chosen for the
/// part (not the player's: it is here because charts that differ in it can't be shared either);
/// <see cref="ScaleMm"/>: the scale length of the neck the player holds (<see cref="GuitarChart.ScaleLength"/>; null:
/// the usual one of the part's instrument); <see cref="Strings"/>: the string set on it (<see cref="StringSet.Id"/>;
/// null: the usual one).
/// </summary>
public sealed record GuitarPlayedBy(FingeringStyle? Style = null, Guitar.Hands.PluckChoice Plucking = Guitar.Hands.PluckChoice.Pick,
    double? ScaleMm = null, string? Strings = null)
{
    public static GuitarPlayedBy Usual { get; } = new();
}

/// <summary>Prepares a part for playing it: each kind of part has its chart (a guitar part a <see cref="GuitarChart"/>).</summary>
public static class ChartFactory
{
    public static Chart Make(Song song, Part part, PlayedBy? player = null) => part switch
    {
        // (A guitar part on another instrument: its notes and its theory, without the guitarist's hands.)
        GuitarPart guitar when (player?.On ?? InstrumentKind.Guitar) != InstrumentKind.Guitar =>
            new Chart(song, guitar, new GuitarTheory(song, guitar)) { PlayedBy = player ?? PlayedBy.Anyone },
        GuitarPart guitar => Make(song, guitar, player),
        _ => new Chart(song, part) { PlayedBy = player ?? PlayedBy.Anyone },
    };

    /// <summary>A guitar part's chart, as <paramref name="player"/> plays it: the one way to it for the game and the
    /// tools that measure it.</summary>
    public static GuitarChart Make(Song song, GuitarPart part, PlayedBy? player = null) => new(song, part, player);
}
