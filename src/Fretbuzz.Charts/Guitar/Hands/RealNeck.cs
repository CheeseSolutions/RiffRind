namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>
/// What of a real guitar's neck the hands count with besides its frets' spacing (that is the neck's own scale length:
/// <see cref="Music.Guitar.HandReach"/>).
/// </summary>
public static class RealNeck
{
    /// <summary>The fret where the neck meets the body's heel on most electric guitars (16th on a Les Paul, 17th on a
    /// Stratocaster): from here on the thumb stays behind. [EST for the hand: a little before.]</summary>
    public const int Heel = 15;
}
