using System.Numerics;

namespace RiffRind.Views;

/// <summary>
/// The time axis of a view whose notes scroll past a fixed now line from the right, spaced by time (the tab, the
/// staff): where a time is drawn, what time a place shows, and what has gone by (drawn faded).
/// </summary>
internal readonly record struct ScrollAxis(double Now, float NowX, float PixelsPerSecond)
{
    /// <summary>The playhead's colour.</summary>
    public static readonly Vector4 NowLine = new(1f, 1f, 1f, 0.8f);

    /// <summary>Where the now line goes in a view <paramref name="width"/> wide whose gutter ends at <paramref name="left"/>: a fifth of the way in, clear of the gutter by <paramref name="clear"/>.</summary>
    public static float NowLineX(float width, float left, float clear) => Math.Max(left + clear, width * 0.2f);

    public float X(double time) => NowX + (float)(time - Now) * PixelsPerSecond;
    public double TimeAt(float x) => Now + (x - NowX) / PixelsPerSecond;
    /// <summary>Whether <paramref name="time"/> has gone by the now line.</summary>
    public bool Past(double time) => time < Now - 0.03;
    /// <summary><paramref name="color"/> faded when what it draws has gone by.</summary>
    public static Vector4 Fade(Vector4 color, bool past) => past ? color with { W = color.W * 0.4f } : color;
}
