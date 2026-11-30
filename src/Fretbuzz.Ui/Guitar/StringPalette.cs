using System.Numerics;

namespace Fretbuzz.Ui.Guitar;

/// <summary>
/// The colours of an instrument's strings, shared by every view and screen so a string looks the same everywhere.
/// </summary>
public sealed class StringPalette
{
    private readonly Vector4[] _colors;

    private StringPalette(params Vector4[] colors) => _colors = colors;

    /// <summary>
    /// Six-string colours from the high string down (0 = high e … 5 = low E), then extra low strings. A bass's
    /// E A D G match the guitar's; a 7- or 8-string keeps the usual six and adds colours below.
    /// </summary>
    public static StringPalette Standard { get; } = new(
        new(0.72f, 0.42f, 0.95f, 1), new(0.30f, 0.82f, 0.45f, 1), new(0.98f, 0.58f, 0.18f, 1),
        new(0.28f, 0.58f, 0.98f, 1), new(0.98f, 0.82f, 0.22f, 1), new(0.92f, 0.26f, 0.30f, 1),
        new(0.20f, 0.82f, 0.82f, 1), new(0.95f, 0.45f, 0.75f, 1));

    /// <summary>The Okabe–Ito colours, which stay apart for the common kinds of colour blindness.</summary>
    public static StringPalette ColorBlind { get; } = new(
        new(0.80f, 0.47f, 0.65f, 1), new(0.00f, 0.62f, 0.45f, 1), new(0.90f, 0.62f, 0.00f, 1),
        new(0.00f, 0.45f, 0.70f, 1), new(0.94f, 0.89f, 0.26f, 1), new(0.84f, 0.37f, 0.00f, 1),
        new(0.34f, 0.71f, 0.91f, 1), new(0.92f, 0.92f, 0.92f, 1));

    /// <summary>The colour of string <paramref name="s"/> (0 = lowest-pitched) of <paramref name="strings"/>.</summary>
    public Vector4 Color(int s, int strings)
    {
        var k = s - Math.Max(0, strings - 6);   // 0 = the guitar's low E position
        return _colors[Math.Clamp(5 - k, 0, _colors.Length - 1)];
    }
}
