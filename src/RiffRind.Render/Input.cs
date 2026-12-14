using System.Text;

namespace RiffRind.Render;

/// <summary>Keys the app knows, independent of the window library.</summary>
public enum Key
{
    None,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Tab, Left, Right, Up, Down, PageUp, PageDown, Home, End, Insert, Delete, Backspace, Space, Enter, KeypadEnter, Escape,
    LeftCtrl, RightCtrl, LeftShift, RightShift, LeftAlt, RightAlt, LeftSuper, RightSuper,
    Minus, Equals, Period, Comma, Slash, Semicolon,
}

/// <summary>
/// Where a key is on the keyboard, whatever its layout prints on it (named after a US layout): for keys used by their
/// place, as the rows that stand in for a piano's keys. <see cref="Key"/> is what the layout says the key means.
/// </summary>
public enum Scan
{
    None,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D1, D2, D3, D4, D5, D6, D7, D8, D9, D0,
    Minus, Equals, LeftBracket, RightBracket, Backslash, Semicolon, Apostrophe, Grave, Comma, Period, Slash,
}

[Flags]
public enum KeyMods { None = 0, Ctrl = 1, Shift = 2, Alt = 4, Super = 8 }

public enum PointerButton { Left, Right, Middle, X1, X2 }

public enum InputKind
{
    KeyDown, KeyUp,
    /// <summary>One typed character (<see cref="InputEvent.Char"/>), after the keyboard layout and input method.</summary>
    Text,
    /// <summary>An input method is composing <see cref="InputEvent.Text"/>: shown at the caret, not typed yet (empty: it stopped).</summary>
    Composition,
    PointerMove, PointerDown, PointerUp,
    /// <summary>The wheel moved by (<see cref="InputEvent.X"/>, <see cref="InputEvent.Y"/>) steps; y &gt; 0 is away from the user.</summary>
    Wheel,
    PointerLeave, FocusGained, FocusLost,
    /// <summary>A file or folder was dropped on the window: its path is <see cref="InputEvent.Text"/>.</summary>
    Drop,
}

/// <summary>One window event. Pointer positions are in the window's logical units (<see cref="GameWindow.Size"/>).</summary>
public readonly struct InputEvent
{
    public InputKind Kind { get; init; }
    public Key Key { get; init; }
    /// <summary>The key's place on the keyboard (key events); None for keys outside the letter block.</summary>
    public Scan Scan { get; init; }
    public KeyMods Mods { get; init; }
    /// <summary>A key held down repeating (KeyDown only).</summary>
    public bool Repeat { get; init; }
    public PointerButton Button { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public Rune Char { get; init; }
    /// <summary>The text being composed (<see cref="InputKind.Composition"/>).</summary>
    public string? Text { get; init; }
    /// <summary>When it happened, on the clock of <see cref="GameWindow.TicksNs"/>; 0 when the system didn't say.</summary>
    public long TimeNs { get; init; }
}

/// <summary>Receives the window's events.</summary>
public interface IWindowEvents
{
    void Handle(in InputEvent e);
}
