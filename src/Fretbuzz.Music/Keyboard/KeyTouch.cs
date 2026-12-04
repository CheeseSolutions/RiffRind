namespace Fretbuzz.Music.Keyboard;

/// <summary>
/// Where on their keys a hand plays, from the white keys' front edge toward the keyboard's back (millimetres;
/// docs/keyboard-hands.md, section 2). The hand has one line across the keys that its short fingers (thumb and
/// little finger) play on, the long fingers a little further in. With nothing else asked the line is on the white
/// keys' front half (<see cref="Front"/>). A black key is played behind its front end: a long finger reaches it from
/// there, but with a short finger on one the whole hand is in, and its other fingers play their white keys between
/// the black ones. [EST]
/// </summary>
public static class KeyTouch
{
    /// <summary>The hand's line where nothing asks it further in.</summary>
    public const double Front = 20;
    private const double LongFurther = 12, OnBlackShort = 12, OnBlackLong = 20, OnBlackMost = 42;

    private static bool Short(int finger) => finger is 1 or 5;

    /// <summary>Where the hand's line may be for <paramref name="finger"/> (1 the thumb to 5) to play a key: from the
    /// white keys' front half to where a short finger is on a black key, and only there and further in for a short
    /// finger on a black key.</summary>
    public static (double Least, double Most) Line(bool black, int finger) => black && Short(finger)
        ? (KeyLayout.WhiteFrontMm + OnBlackShort, KeyLayout.WhiteFrontMm + OnBlackMost)
        : (Front, KeyLayout.WhiteFrontMm + OnBlackShort);

    /// <summary>How far in <paramref name="finger"/> plays a key with the hand's line at <paramref name="line"/>.</summary>
    public static double Depth(double line, bool black, int finger) =>
        Short(finger) ? line : black ? Math.Max(line + LongFurther, KeyLayout.WhiteFrontMm + OnBlackLong) : line + LongFurther;
}
