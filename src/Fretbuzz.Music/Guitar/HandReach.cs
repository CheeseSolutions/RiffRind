namespace Fretbuzz.Music.Guitar;

/// <summary>How big the player's fretting hand is.</summary>
public enum HandSize { Small, Medium, Large }

/// <summary>
/// How far apart a hand's fingers reach along a string, in millimetres on a real neck (docs/fingering.md, section 2):
/// for every pair of fingers a distance they hold without effort and the most they stretch to. Frets get narrower up
/// the neck, so the same hand spans four frets at the nut and six at the twelfth; a bass has longer frets and takes
/// three where a guitar takes four. Fingers are 1 to 4, index to little finger.
/// </summary>
public sealed record HandReach
{
    /// <summary>Scale lengths (nut to bridge, millimetres): a guitar's usual 25.5 inches (Fender's), a bass's 34;
    /// Gibson's shorter 24.75 inches, a classical guitar's 650 mm.</summary>
    public const double GuitarScale = 648, BassScale = 864, GibsonScale = 628.65, ClassicalScale = 650;
    /// <summary>The usual scale length of <paramref name="instrument"/>: what a plan counts with when nobody says
    /// which neck it is played on.</summary>
    public static double UsualScale(Instrument instrument) => instrument == Instrument.Bass ? BassScale : GuitarScale;
    /// <summary>How wide a fingertip pressing a string is, millimetres.</summary>
    public const double FingertipWidth = 10.5;

    /// <summary>The string's length the frets are laid out on.</summary>
    public double ScaleLength { get; private init; } = GuitarScale;
    public HandSize Size { get; private init; } = HandSize.Medium;

    /// <summary>A medium hand on a guitar.</summary>
    public static HandReach Guitar { get; } = new();

    public static HandReach Of(Instrument instrument, HandSize? size = null) => Of(UsualScale(instrument), size);
    public static HandReach Of(double scaleLength, HandSize? size = null) => new() { ScaleLength = scaleLength, Size = size ?? HandSize.Medium };

    /// <summary>From the index fingertip to the little finger's at full stretch (millimetres): a medium hand spans
    /// frets 3 to 7 of a guitar. [EST] from Radicioni and Lombardo's four frets for that pair and what players say of
    /// small and large hands; no measurement was found.</summary>
    public static double Stretch(HandSize size) => size switch { HandSize.Small => 100, HandSize.Large => 126, _ => 112 };

    // Per pair of fingers (12, 13, 14, 23, 24, 34), a medium hand, millimetres between the fingertips along the
    // string. The most: Radicioni and Lombardo 2005's frets per pair (2, 3, 4, their 0 for 2-3 taken as 2, 3, 1 taken
    // as 2 from the ninth fret up), laid out from a guitar's third fret (index to little finger: frets 3 to 7, the stretch of
    // three notes on a string two whole steps apart). Without effort: a finger per fret there. [EST]
    private static readonly double[] Easy = [38, 62, 90, 36, 62, 36], Far = [62, 88, 114, 56, 86, 46];
    /// <summary>Fingertips closer along the string than this per finger between them crowd each other. [EST]</summary>
    private const double Crowded = 14;

    private static int Pair(int a, int b) => (Math.Min(a, b), Math.Max(a, b)) switch { (1, 2) => 0, (1, 3) => 1, (1, 4) => 2, (2, 3) => 3, (2, 4) => 4, _ => 5 };
    private double Sized => Stretch(Size) / Stretch(HandSize.Medium);

    /// <summary>How far apart fingers <paramref name="a"/> and <paramref name="b"/> are held without effort, and at most.</summary>
    public double Comfortable(int a, int b) => a == b ? 0 : Easy[Pair(a, b)] * Sized;
    public double Most(int a, int b) => a == b ? 0 : Far[Pair(a, b)] * Sized;

    /// <summary>How far a fret's wire is from the nut on a string of <paramref name="scale"/> (the same unit).</summary>
    public static double Wire(double scale, double fret) => scale * (1 - Math.Pow(2, -fret / 12));
    public double Wire(double fret) => Wire(ScaleLength, fret);

    /// <summary>The width of fret <paramref name="fret"/>'s space (between its wire and the one before) on a string of <paramref name="scale"/>.</summary>
    public static double FretWidth(double scale, double fret) => Wire(scale, fret) - Wire(scale, fret - 1);
    public double FretWidth(double fret) => FretWidth(ScaleLength, fret);

    /// <summary>How many fingertips fit side by side in fret <paramref name="fret"/>'s space (on a guitar: three up to
    /// the 3rd fret, two up to the 10th).</summary>
    public int Fingertips(int fret) => Math.Max(1, (int)(FretWidth(fret) / FingertipWidth));

    /// <summary>How many fingertips stand behind each other in fret <paramref name="fret"/> on one string, pressed
    /// together as the fingers behind a bend are (each takes <see cref="Bunched"/> of its width then). [EST]</summary>
    public int Helpers(int fret) => Math.Max(1, (int)(FretWidth(fret) / (FingertipWidth * Bunched)));
    private const double Bunched = 0.85;

    /// <summary>How far apart along the string fingertips on two frets are.</summary>
    public double Apart(int fretA, int fretB) => Math.Abs(Wire(fretB) - Wire(fretA));

    /// <summary>
    /// Finger <paramref name="a"/> on <paramref name="fretA"/> and finger <paramref name="b"/> on
    /// <paramref name="fretB"/> can be down together: the higher finger isn't on the lower fret, one finger is on one
    /// fret, and they are no further apart than the pair stretches (<paramref name="slack"/> times that).
    /// </summary>
    public bool Fits(int fretA, int a, int fretB, int b, double slack = 1)
    {
        if (a == b) return fretA == fretB;
        if (FretHand.Spread(fretA, a, fretB, b) < 0) return false;
        return Apart(fretA, fretB) <= Most(a, b) * slack + 1e-9;
    }

    /// <summary>A finger a fret is too much for when it is stretched this far toward its most from the index.</summary>
    private const double TooFar = 0.5;

    /// <summary>
    /// The hand's frame: with the index at <paramref name="position"/>, the finger that has <paramref name="fret"/>.
    /// A finger per fret, as long as that finger gets there without much of a stretch; where the frets are longer than
    /// the hand (a bass near the nut) the next finger has it: one, two, four. 0: none reaches.
    /// </summary>
    public int FrameFinger(int position, int fret)
    {
        if (fret <= position) return fret == position ? 1 : 0;
        var finger = Math.Min(4, fret - position + 1);
        while (finger < 4 && Strain(position, 1, fret, finger) > TooFar) finger++;
        return Fits(position, 1, fret, finger) ? finger : 0;
    }

    /// <summary>How hard the pair is stretched: 0 while held without effort, 1 at the most it reaches (more beyond).</summary>
    public double Strain(int fretA, int a, int fretB, int b)
    {
        if (a == b) return 0;
        double easy = Comfortable(a, b), over = Apart(fretA, fretB) - easy;
        return over <= 0 ? 0 : over / (Most(a, b) - easy);
    }

    /// <summary>How much the pair is crowded: 0 with room for the fingers between them, 1 with both at one place
    /// along the string (on one fret they sit on different strings, which is no crowding).</summary>
    public double Crowding(int fretA, int a, int fretB, int b)
    {
        if (a == b || fretA == fretB) return 0;
        var room = Crowded * Math.Abs(b - a) * Sized;
        return Math.Max(0, 1 - Apart(fretA, fretB) / room);
    }

    /// <summary>The highest fret finger <paramref name="b"/> reaches with finger <paramref name="a"/> on <paramref name="fret"/> (b above a).</summary>
    public int Highest(int fret, int a, int b)
    {
        var top = fret;
        while (top < fret + 12 && Fits(fret, a, top + 1, b)) top++;
        return top;
    }
}
