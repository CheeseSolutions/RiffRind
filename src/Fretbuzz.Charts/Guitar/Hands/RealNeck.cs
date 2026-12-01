namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>
/// A real guitar's neck in millimetres, the measure a hand is made for (a 25.5" scale): how much room a fret gives the
/// fingers (<see cref="HandMotion"/>), and how much wider the highway's frets are than a real neck's (the views
/// stretch the hand they draw by that).
/// </summary>
public static class RealNeck
{
    /// <summary>Nut to bridge, millimetres.</summary>
    public const double ScaleLength = 648;
    /// <summary>The fret where the neck meets the body's heel on most electric guitars (16th on a Les Paul, 17th on a
    /// Stratocaster): from here on the thumb stays behind. [EST for the hand: a little before.]</summary>
    public const int Heel = 15;
    /// <summary>How wide a fingertip pressing a string is, millimetres.</summary>
    public const double FingertipWidth = 10.5;

    /// <summary>The width of fret <paramref name="fret"/>'s space (between its wire and the one before), millimetres.</summary>
    public static double FretWidth(double fret) => FretWidth(fret, ScaleLength);

    /// <summary>The same on a neck of <paramref name="scaleLength"/> millimetres.</summary>
    public static double FretWidth(double fret, double scaleLength) => scaleLength * (Math.Pow(2, -(fret - 1) / 12) - Math.Pow(2, -fret / 12));

    /// <summary>How many fingertips fit side by side in fret <paramref name="fret"/>'s space: two up to the 10th fret, three up to the 3rd.</summary>
    public static int Fingertips(int fret) => Math.Max(1, (int)(FretWidth(fret) / FingertipWidth));
}
