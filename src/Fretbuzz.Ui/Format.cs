namespace Fretbuzz.Ui;

/// <summary>How the screens write numbers that aren't plain numbers.</summary>
public static class Format
{
    /// <summary>"3:07" (or "3:07.4" with <paramref name="tenths"/>); negative times count as 0.</summary>
    public static string Clock(double seconds, bool tenths = false)
    {
        Span<char> text = stackalloc char[24];
        return TryClock(text, seconds, out var n, tenths) ? new string(text[..n]) : "";
    }

    /// <summary><see cref="Clock"/> into a buffer, without allocating.</summary>
    public static bool TryClock(Span<char> destination, double seconds, out int written, bool tenths = false)
    {
        seconds = Math.Max(0, seconds);
        var minutes = (int)seconds / 60;
        return tenths
            ? destination.TryWrite($"{minutes}:{seconds - minutes * 60:00.0}", out written)
            : destination.TryWrite($"{minutes}:{(int)seconds % 60:00}", out written);
    }
}
