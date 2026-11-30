namespace Fretbuzz.Ui.Guitar;

/// <summary>
/// The guitar as a controller (ADR 0013): plucking an open string presses a button. Relative to the instrument's
/// string count: the highest string confirms, the lowest goes back, the strings between move. With six or more
/// strings the four below the highest are up, down, left, right (A D G B on a guitar in standard tuning); a
/// five-string has up, down and right; a four-string up and down.
/// </summary>
public static class GuitarButtons
{
    /// <summary>What plucking string <paramref name="s"/> (0 = lowest) of <paramref name="strings"/> does, or null.</summary>
    public static NavAction? Action(int s, int strings)
    {
        if (strings < 3 || s < 0 || s >= strings) return null;
        if (s == 0) return NavAction.Back;
        if (s == strings - 1) return NavAction.Confirm;
        if (strings >= 6)
            return (strings - 1 - s) switch { 4 => NavAction.Up, 3 => NavAction.Down, 2 => NavAction.Left, 1 => NavAction.Right, _ => null };
        return s switch { 1 => NavAction.Up, 2 when strings > 3 => NavAction.Down, 3 => NavAction.Right, _ => null };
    }

    /// <summary>The string (0 = lowest) that does <paramref name="action"/> on an instrument of <paramref name="strings"/>, or -1.</summary>
    public static int String(NavAction action, int strings)
    {
        for (var s = 0; s < strings; s++)
            if (Action(s, strings) == action) return s;
        return -1;
    }
}
