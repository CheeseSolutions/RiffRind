namespace Fretbuzz.Music.Guitar;

/// <summary>
/// The frame of a fretting hand in frets, the rules the chord book (<see cref="ChordFingerings"/>) and the planner of a
/// whole chart (<c>FingeringPlanner</c>, <c>HandMotion</c>) share; how far fingers reach on a real neck is <see cref="HandReach"/>'s. Fingers are 1–4, index to little finger;
/// frets count from the nut. What each of them makes of a rule (forbidden, or allowed at a price) is theirs.
/// </summary>
public static class FretHand
{
    /// <summary>
    /// Which way a string is bent (and shaken): 1 toward the higher strings (pulled toward the floor), −1 toward the
    /// lower ones (pushed toward the ceiling). A string goes where the board has room: the lowest strings are pulled,
    /// the others pushed (Guitar Player's masterclass: low E and A down, the rest up; docs/fingering.md, section 4b).
    /// [EST]: a third of the strings counts as the lowest (two of six, one of four).
    /// </summary>
    public static int BendToward(int s, int strings) => s < Math.Max(1, strings / 3) ? 1 : -1;

    /// <summary>A finger per fret: the frets the four fingers cover without stretching (index to little finger).</summary>
    public const int Frets = 4;

    /// <summary>
    /// How many frets finger <paramref name="b"/> at <paramref name="fretB"/> is ahead of finger <paramref name="a"/>
    /// at <paramref name="fretA"/>, counted the way the fingers go (toward the bridge for a higher finger): negative
    /// when they cross (a higher finger on a lower fret), 0 on one fret.
    /// </summary>
    public static int Spread(int fretA, int a, int fretB, int b) => (fretB - fretA) * Math.Sign(b - a);

    /// <summary>
    /// The most frets two fingers <paramref name="apart"/> fingers apart reach: a fret each, and one more by
    /// stretching (index to little finger: three apart, four frets).
    /// </summary>
    public static int Reach(int apart) => apart + 1;

    /// <summary>Whether two different fingers can hold their frets by the chord book's rule: in fret order and within
    /// <see cref="Reach"/> (a real hand on a real neck: <see cref="HandReach.Fits"/>).</summary>
    public static bool Fits(int fretA, int a, int fretB, int b) => Spread(fretA, a, fretB, b) is >= 0 and var spread && spread <= Reach(Math.Abs(b - a));

    /// <summary>
    /// Whether a finger lying across strings at <paramref name="barre"/> would stop a string under it that sounds
    /// <paramref name="fret"/> (−1: not played): an open string or a lower fret would no longer sound.
    /// </summary>
    public static bool Stops(int barre, int fret) => fret >= 0 && fret < barre;

    /// <summary>
    /// How far behind its fret wire <paramref name="finger"/>'s tip comes down, millimetres: the index finger furthest
    /// back, the little finger nearest the wire (Heijink and Meulenbroek 2002 measured 4 to 16 mm and that order;
    /// each finger's own figure is [EST] within it).
    /// </summary>
    public static float BehindWire(int finger) => finger switch { <= 1 => 13, 2 => 10, 3 => 8, _ => 6 };

    /// <summary>Where in a fret <paramref name="fretWidth"/> millimetres wide the finger comes down, as the share of
    /// the way from the wire before it to its own (never in the half nearer the wire before: the note would buzz).</summary>
    public static float PlaceInFret(int finger, double fretWidth) => (float)Math.Clamp(1 - BehindWire(finger) / fretWidth, 0.5, 0.9);

    /// <summary>The index finger's fret when <paramref name="finger"/> is on <paramref name="fret"/> (a finger per fret).</summary>
    public static int Position(int fret, int finger) => fret - (finger - 1);
    /// <summary>The fret finger <paramref name="finger"/> (1 to 4) has under it with the hand at <paramref name="position"/>:
    /// a finger per fret (the inverse of <see cref="Position"/>).</summary>
    public static int Home(int position, int finger) => position + (finger - 1);
    public static float Home(float position, int finger) => position + (finger - 1);

    /// <summary>
    /// Of two fretted notes, whether (<paramref name="fretA"/>, <paramref name="a"/>) is the one that places the hand:
    /// the lower fret, on one fret the lower finger.
    /// </summary>
    public static bool Places(int fretA, int a, int fretB, int b) => fretA < fretB || (fretA == fretB && a < b);
}
