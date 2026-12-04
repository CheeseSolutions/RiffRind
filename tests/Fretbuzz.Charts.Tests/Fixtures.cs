using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts.Tests;

/// <summary>What several test classes here start from.</summary>
internal static class Fixtures
{
    /// <summary>A lead part of these notes on a guitar in standard tuning, as anyone plays it.</summary>
    public static GuitarChart Chart(params GuitarNote[] notes)
    {
        var track = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. notes] };
        return new GuitarChart(new Song { Parts = [track] }, track);
    }
}
