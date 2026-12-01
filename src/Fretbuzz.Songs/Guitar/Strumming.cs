namespace Fretbuzz.Songs.Guitar;

/// <summary>How a strum goes through its strings: one rule for what is heard (the synthesized guitar) and what is
/// drawn (the picking hand).</summary>
public static class Strumming
{
    /// <summary>Between neighbouring strings of a strum, seconds: a quick one and a calm one. Barbancho et al.
    /// (ISMIR 2014) measured 11 to 55 ms on recorded strums.</summary>
    public const double Quick = 0.012, Calm = 0.03;
    /// <summary>A strum takes at most this share of the time until the next attack.</summary>
    private const double Share = 0.25;

    /// <summary>The time between neighbouring strings of a strum over <paramref name="strings"/> strings with
    /// <paramref name="until"/> seconds to the next attack: calm where there is the time, never slower than the
    /// music leaves room for.</summary>
    public static double PerString(int strings, double until) =>
        strings <= 1 ? 0 : Math.Clamp(Share * until / (strings - 1), Quick, Calm);
}
