namespace Fretbuzz.Music.Guitar;

/// <summary>
/// The frame of a fretting hand in frets, the rules the chord book (<see cref="ChordFingerings"/>) and the planner of a
/// whole chart (<c>FingeringPlanner</c>, <c>HandMotion</c>) share; how far fingers reach on a real neck is <see cref="HandReach"/>'s. Fingers are 1–4, index to little finger;
/// frets count from the nut. What each of them makes of a rule (forbidden, or allowed at a price) is theirs.
/// </summary>
public static class FretHand
{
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

    /// <summary>The index finger's fret when <paramref name="finger"/> is on <paramref name="fret"/> (a finger per fret).</summary>
    public static int Position(int fret, int finger) => fret - (finger - 1);

    /// <summary>
    /// Of two fretted notes, whether (<paramref name="fretA"/>, <paramref name="a"/>) is the one that places the hand:
    /// the lower fret, on one fret the lower finger.
    /// </summary>
    public static bool Places(int fretA, int a, int fretB, int b) => fretA < fretB || (fretA == fretB && a < b);
}
