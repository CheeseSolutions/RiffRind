using System.Numerics;

namespace Fretbuzz.Views;

/// <summary>Colors every view shares, so a string looks the same on the highway and in the tab.</summary>
public static class ViewColors
{
    public static readonly Vector3 Background = new(0.045f, 0.045f, 0.06f);

    /// <summary>
    /// Six-string colors from the high string down (0 = high e … 5 = low E), then extra low strings. A bass's
    /// E A D G match the guitar's; a 7- or 8-string keeps the usual six and adds colors below.
    /// </summary>
    private static readonly Vector4[] Palette =
    [
        new(0.72f, 0.42f, 0.95f, 1), new(0.30f, 0.82f, 0.45f, 1), new(0.98f, 0.58f, 0.18f, 1),
        new(0.28f, 0.58f, 0.98f, 1), new(0.98f, 0.82f, 0.22f, 1), new(0.92f, 0.26f, 0.30f, 1),
        new(0.20f, 0.82f, 0.82f, 1), new(0.95f, 0.45f, 0.75f, 1),
    ];

    /// <summary>The color of string <paramref name="s"/> (0 = lowest-pitched) of <paramref name="strings"/>.</summary>
    public static Vector4 String(int s, int strings)
    {
        var k = s - Math.Max(0, strings - 6);   // 0 = the guitar's low E position
        return Palette[Math.Clamp(5 - k, 0, Palette.Length - 1)];
    }
}
