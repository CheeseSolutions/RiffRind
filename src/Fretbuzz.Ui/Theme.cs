using System.Numerics;

namespace Fretbuzz.Ui;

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

public enum TextStyle { Body, Small, Heading, Title }

/// <summary>
/// The look: flat and dark, colour only where it means something (focus and selection, good / warning / bad, the
/// strings). Sizes are in layout units (<see cref="Ui.ReferenceHeight"/> of them make the window's height at scale 1).
/// </summary>
public sealed record Theme
{
    public static Theme Dark { get; } = new();

    public Vector4 Background { get; init; } = new(0.07f, 0.075f, 0.09f, 1);
    /// <summary>Panels.</summary>
    public Vector4 Surface { get; init; } = new(0.115f, 0.12f, 0.14f, 1);
    /// <summary>Buttons and setting rows: idle, under the pointer, held down.</summary>
    public Vector4 Control { get; init; } = new(0.17f, 0.18f, 0.21f, 1);
    public Vector4 ControlHover { get; init; } = new(0.22f, 0.23f, 0.27f, 1);
    public Vector4 ControlActive { get; init; } = new(0.27f, 0.29f, 0.34f, 1);
    /// <summary>Tracks and other insets inside a control.</summary>
    public Vector4 Inset { get; init; } = new(0.09f, 0.095f, 0.11f, 1);
    /// <summary>Focus, selection and the filled part of a value.</summary>
    public Vector4 Accent { get; init; } = new(0.36f, 0.62f, 0.98f, 1);
    public Vector4 Text { get; init; } = new(0.93f, 0.94f, 0.96f, 1);
    public Vector4 TextDim { get; init; } = new(0.62f, 0.64f, 0.70f, 1);
    public Vector4 TextDisabled { get; init; } = new(0.40f, 0.42f, 0.46f, 1);
    public Vector4 Good { get; init; } = new(0.36f, 0.82f, 0.48f, 1);
    public Vector4 Warn { get; init; } = new(0.96f, 0.76f, 0.26f, 1);
    public Vector4 Bad { get; init; } = new(0.94f, 0.36f, 0.34f, 1);
    public StringPalette Strings { get; init; } = StringPalette.Standard;

    public float RowHeight { get; init; } = 40;
    public float Gap { get; init; } = 8;
    public float Padding { get; init; } = 14;
    public float Radius { get; init; } = 6;
    public float FocusWidth { get; init; } = 2;
    public float ScrollbarWidth { get; init; } = 8;
    public float HintBarHeight { get; init; } = 36;
    public float BodySize { get; init; } = 18;
    public float SmallSize { get; init; } = 14;
    public float HeadingSize { get; init; } = 24;
    public float TitleSize { get; init; } = 40;

    public float Size(TextStyle style) => style switch
    {
        TextStyle.Small => SmallSize, TextStyle.Heading => HeadingSize, TextStyle.Title => TitleSize, _ => BodySize,
    };

    /// <summary>Headings and titles are bold (font face 1).</summary>
    public static int Face(TextStyle style) => style is TextStyle.Heading or TextStyle.Title ? 1 : 0;
}
