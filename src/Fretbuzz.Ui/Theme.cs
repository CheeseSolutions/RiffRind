using Fretbuzz.Ui.Guitar;
using System.Numerics;

namespace Fretbuzz.Ui;

public enum TextStyle { Body, Small, Heading, Title }

/// <summary>
/// The look: flat and dark, colour only where it means something (focus and selection, good / warning / bad, the
/// strings). Sizes are in layout units (<see cref="Gui.ReferenceHeight"/> of them make the window's height at scale 1).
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
    /// <summary>Behind selected text.</summary>
    public Vector4 Selection { get; init; } = new(0.36f, 0.62f, 0.98f, 0.45f);
    public Vector4 Text { get; init; } = new(0.93f, 0.94f, 0.96f, 1);
    public Vector4 TextDim { get; init; } = new(0.62f, 0.64f, 0.70f, 1);
    public Vector4 TextDisabled { get; init; } = new(0.40f, 0.42f, 0.46f, 1);
    public Vector4 Good { get; init; } = new(0.36f, 0.82f, 0.48f, 1);
    public Vector4 Warn { get; init; } = new(0.96f, 0.76f, 0.26f, 1);
    public Vector4 Bad { get; init; } = new(0.94f, 0.36f, 0.34f, 1);
    public StringPalette Strings { get; init; } = StringPalette.Standard;
    /// <summary>A colour per seat (player 1 to 4), wherever a player is told apart from the others. The seats' own:
    /// whatever they play (they began as the four low strings' colours and still look like them).</summary>
    public IReadOnlyList<Vector4> Seats { get; init; } =
        [new(0.92f, 0.26f, 0.30f, 1), new(0.98f, 0.82f, 0.22f, 1), new(0.28f, 0.58f, 0.98f, 1), new(0.98f, 0.58f, 0.18f, 1)];
    public Vector4 SeatColor(int seat) => Seats[Math.Clamp(seat, 0, Seats.Count - 1)];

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
