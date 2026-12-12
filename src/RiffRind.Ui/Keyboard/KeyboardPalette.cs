using System.Numerics;

namespace RiffRind.Ui.Keyboard;

/// <summary>The colours of a keyboard and of the notes on it, shared by every view and screen that draws one.</summary>
public sealed class KeyboardPalette
{
    public static KeyboardPalette Standard { get; } = new();

    /// <summary>A white key, a black key, and the gap between keys.</summary>
    public Vector4 White { get; init; } = new(0.92f, 0.91f, 0.87f, 1);
    public Vector4 Black { get; init; } = new(0.10f, 0.10f, 0.12f, 1);
    public Vector4 Gap { get; init; } = new(0.03f, 0.03f, 0.04f, 1);
    /// <summary>Notes for the right hand, the left hand, and for neither in particular (blue and orange stay apart
    /// for the common kinds of colour blindness).</summary>
    public Vector4 Right { get; init; } = new(0.28f, 0.62f, 0.98f, 1);
    public Vector4 Left { get; init; } = new(0.96f, 0.60f, 0.20f, 1);
    public Vector4 Either { get; init; } = new(0.36f, 0.80f, 0.62f, 1);
    /// <summary>A key the player holds down.</summary>
    public Vector4 Pressed { get; init; } = new(0.98f, 0.86f, 0.36f, 1);

    /// <summary>The colour of a note for hand <paramref name="hand"/> (0: none in particular, 1: left, 2: right).</summary>
    public Vector4 Note(int hand) => hand switch { 1 => Left, 2 => Right, _ => Either };
}
