using RiffRind.Charts.Hands;

using static RiffRind.Charts.Hands.HandTiming;

namespace RiffRind.Charts.Guitar.Hands;
/// <summary>How long a guitarist's fretting hand takes for its ways along and across the strings: the guitar's part
/// of <see cref="HandTiming"/>, which both the plan's intents (<see cref="HandIntent"/>) and the motion that carries
/// them out (<see cref="HandMotion"/>) count with. [EST] where no source is named (docs/fingering.md, section 3).</summary>
internal static class GuitarHandTiming
{
    /// <summary>A finger that comes from another string lands this much earlier (the upper end of the measured
    /// 35 to 65 ms: leads are longer after a string change, Heijink and Meulenbroek), where it has this long.</summary>
    public const double AcrossStrings = 0.03, AcrossNeeds = 0.25;

    /// <summary>When the hand moves from one position to the <paramref name="next"/>: a move like any other
    /// (<see cref="Move"/>), from when the hand is done where it is (<see cref="HandShift.Free"/>; never before the
    /// last note it plays there has been touched) to just before the first note there (or before a finger that comes
    /// down ahead of it: <see cref="HandShift.By"/>). With less time than it needs it arrives with the note
    /// (<see cref="Hurried"/>).</summary>
    public static (double From, double To) ShiftOver(in HandShift last, in HandShift next)
    {
        var free = Math.Max(last.Time, Math.Min(next.Free + Touch, next.Time));
        var quickest = Travel(next.Fret - last.Fret, 0);
        // (Wanted ahead of its first note (HandShift.By), it is there as early as it can be, by the note at the latest.)
        var by = Math.Max(next.By, Math.Min(free + quickest + Strike, next.Time));
        var due = Math.Max(by - Strike, Math.Min(free + quickest, by - Hurried));
        return Move(free, due, quickest);
    }

    /// <summary>How long before a position's first note the hand lets go of notes still ringing where it is: a
    /// little more than the quickest shift over so many frets takes (a ringing note is cut short for the shift, but
    /// not by much: it gives this many times the quickest travel). [EST]</summary>
    public static double ShiftRoom(int frets) => Strike + Touch + ShiftGive * Travel(frets, 0);
    private const double ShiftGive = 1.25;

    /// <summary>A fingertip rolls from a string to the one beside it at the same fret in this long, without leaving
    /// the strings (docs/fingering.md, section 4b, "Barres"). [EST]</summary>
    public const double RollOver = 0.06;
    /// <summary>Notes this far apart or more leave a finger the time to change string calmly: it lifts off in a full
    /// arc and is placed again (closer together the arc is lower, and to the string beside it at its fret it rolls). [EST]</summary>
    public const double CalmHop = 0.5;

    /// <summary>
    /// Whether a finger gets from <paramref name="on"/> to <paramref name="next"/> by rolling: one fret, the string
    /// beside it, standing on its tip on each (no barre, harmonic, dead note, slide or bend's helper, nor a hammered
    /// arrival), nothing lower wanting the string it leaves before it is on the other, and the two notes closer
    /// together than a calm change of string takes (<see cref="CalmHop"/>: with the time, it is placed anew).
    /// </summary>
    public static bool Rolls(in FingerHold on, in FingerHold next) =>
        next.Fret == on.EndFret && on.EndFret == on.Fret && next.EndFret == next.Fret
        && MathF.Abs(next.String - on.String) is > 0.5f and < 1.5f
        && on.Plain && next.Plain
        && !on.Supports && !next.Supports && !on.PullsOff && !next.Hammered && !on.Stopped && on.Cut >= on.End && next.Start - on.Start < CalmHop;

    /// <summary>How long a finger takes from one hold to its next at its quickest: a roll, or its travel.</summary>
    public static double Way(in FingerHold on, in FingerHold next) =>
        Rolls(on, next) ? RollOver : Travel(next.Fret - on.EndFret, next.String - on.String);

    /// <summary>How long a finger takes from one place to another: longer for further, as a hand moves.</summary>
    // (To another string a finger lifts off and comes down again: that takes longer than moving along one.)
    public static double Travel(float frets, float strings) =>
        Math.Clamp(0.05 + 0.03 * Math.Abs(frets) + 0.015 * Math.Abs(strings) + 0.07 * Math.Min(1, Math.Abs(strings)), 0.05, 0.45);
}
