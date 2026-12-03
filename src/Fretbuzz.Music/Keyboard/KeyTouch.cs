namespace Fretbuzz.Music.Keyboard;

/// <summary>Where on its key a finger plays, from the white keys' front edge toward the keyboard's back
/// (millimetres): white keys on their front half, black keys behind their front end, the short thumb and little
/// finger nearer the front than the long fingers (docs/keyboard-hands.md, section 2). [EST]</summary>
public static class KeyTouch
{
    private const double White = 32, WhiteShort = 20, OnBlack = 20, OnBlackShort = 12;

    /// <summary>How far in finger <paramref name="finger"/> (1 the thumb to 5) plays a key.</summary>
    public static double Depth(bool black, int finger)
    {
        var shortFinger = finger is 1 or 5;
        return black ? KeyLayout.WhiteFrontMm + (shortFinger ? OnBlackShort : OnBlack) : shortFinger ? WhiteShort : White;
    }
}
