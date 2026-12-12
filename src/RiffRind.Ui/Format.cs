using System.Diagnostics.CodeAnalysis;

namespace RiffRind.Ui;

/// <summary>How the screens write numbers that aren't plain numbers.</summary>
public static class Format
{
    /// <summary>"3:07" (or "3:07.4" with <paramref name="tenths"/>); negative times count as 0.</summary>
    public static string Clock(double seconds, bool tenths = false) => new ClockTime(seconds, tenths).ToString();

    /// <summary><see cref="Clock"/> into a buffer, without allocating.</summary>
    public static bool TryClock(Span<char> destination, double seconds, out int written, bool tenths = false) =>
        new ClockTime(seconds, tenths).TryFormat(destination, out written, default, null);
}

/// <summary>
/// A time as a clock shows it, "3:07" (or "3:07.4" with tenths; negative times count as 0), that formats into an
/// interpolated span without allocating: <c>text.TryWrite($"{new ClockTime(at)} / {new ClockTime(length)}", out n)</c>.
/// </summary>
public readonly record struct ClockTime(double Seconds, bool Tenths = false) : ISpanFormattable
{
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        var seconds = Math.Max(0, Seconds);
        var minutes = (int)seconds / 60;
        return Tenths
            ? destination.TryWrite($"{minutes}:{seconds - minutes * 60:00.0}", out charsWritten)
            : destination.TryWrite($"{minutes}:{(int)seconds % 60:00}", out charsWritten);
    }

    public string ToString([StringSyntax(StringSyntaxAttribute.NumericFormat)] string? format, IFormatProvider? formatProvider) => ToString();

    public override string ToString()
    {
        Span<char> text = stackalloc char[24];
        return TryFormat(text, out var n, default, null) ? new string(text[..n]) : "";
    }
}
