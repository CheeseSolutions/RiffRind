namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>The times both the plan's intents (<see cref="HandIntent"/>) and the motion that carries them out
/// (<see cref="HandMotion"/>) count with. [EST] where no source is named (docs/fingering.md, section 3).</summary>
internal static class HandTiming
{
    /// <summary>A finger comes down this long before its note (35 to 65 ms measured: Heijink and Meulenbroek);
    /// a note is held at least this long.</summary>
    public const double Strike = 0.035, Touch = 0.04;
    /// <summary>A finger that comes from another string lands this much earlier (the upper end of the measured
    /// 35 to 65 ms: leads are longer after a string change, Heijink and Meulenbroek), where it has this long.</summary>
    public const double AcrossStrings = 0.03, AcrossNeeds = 0.25;
    /// <summary>A finger with nothing to play for this long relaxes, and goes to its next place this long before the note.</summary>
    public const double Idle = 1.0, Approach = 0.5;

    /// <summary>A move with time to spare is made calmly: over this many times the quickest it could be (at least and
    /// at most this long), and it is over its place this long before it is needed there. [EST]</summary>
    public const double CalmTravel = 2.2, CalmAtLeast = 0.12, CalmAtMost = 0.6, Prepared = 0.1;
    /// <summary>Of the time a move has, it takes this share where that is between its quickest and a calm move: the
    /// rest is for settling over its place. [EST]</summary>
    public const double MoveShare = 0.75;
    /// <summary>A note with no length written is held for this share of the time until its finger's next note:
    /// a finger doesn't leave a note it has only just played because it could. [EST]</summary>
    public const double Rings = 0.35;
    /// <summary>In a shift it has too little time for, a finger is down this long before its note. [EST]</summary>
    public const double Hurried = 0.01;

    /// <summary>
    /// When something moves that may leave at <paramref name="free"/> and has to be there at <paramref name="due"/>,
    /// the way taking <paramref name="quickest"/> at least: the one rule for every move of the hands. With time to
    /// spare it goes calmly (<see cref="Length"/>) and as late as that allows, to be there <paramref name="settle"/>
    /// before it is due: no dash at the last moment, and no dash and wait. With less time it is quicker, and there
    /// later; with less than its quickest it takes what there is.
    /// </summary>
    public static (double From, double To) Move(double free, double due, double quickest, double settle = Prepared)
    {
        var available = due - free;
        if (available <= quickest) return (Math.Min(free, due), due);
        var length = Length(available, quickest);
        var to = due - Math.Min(settle, available - length);
        return (to - length, to);
    }

    /// <summary>The same move made at once: what goes to where it will wait (a plucking finger to its next string,
    /// where it hovers; a pick to its next stroke's start) leaves as soon as it is <paramref name="free"/>, and takes
    /// as long as <see cref="Move"/> would.</summary>
    public static (double From, double To) MoveAtOnce(double free, double due, double quickest) =>
        (Math.Min(free, due), Math.Min(free, due) + Length(due - free, quickest));

    /// <summary>How long a move takes that has <paramref name="available"/> and could be made in
    /// <paramref name="quickest"/>: most of the time it has, a calm move's length (<see cref="Calm"/>) at most.</summary>
    public static double Length(double available, double quickest) =>
        Math.Min(Math.Max(available, 0), Math.Clamp(MoveShare * available, quickest, Calm(quickest)));

    /// <summary>How long a move is made over with all the time it wants, that could be made in <paramref name="quickest"/>.</summary>
    public static double Calm(double quickest) => Math.Max(quickest, Math.Clamp(CalmTravel * quickest, CalmAtLeast, CalmAtMost));

    /// <summary>How calm playing is with <paramref name="since"/> between two notes: 0 at <paramref name="quick"/>
    /// or less, 1 from <paramref name="calm"/>. What arcs and wind-ups are scaled by.</summary>
    public static double Calmness(double since, double quick, double calm) => Math.Clamp((since - quick) / (calm - quick), 0, 1);

    /// <summary>When the hand moves from one position to the <paramref name="next"/>: a move like any other
    /// (<see cref="Move"/>), from when the hand is done where it is (<see cref="HandShift.Free"/>; never before the
    /// last note it plays there has been touched) to just before the first note there. With less time than it needs
    /// it arrives with the note (<see cref="Hurried"/>).</summary>
    public static (double From, double To) ShiftOver(in HandShift last, in HandShift next)
    {
        var free = Math.Max(last.Time, Math.Min(next.Free + Touch, next.Time));
        var quickest = Travel(next.Fret - last.Fret, 0);
        var due = Math.Max(next.Time - Strike, Math.Min(free + quickest, next.Time - Hurried));
        return Move(free, due, quickest);
    }

    /// <summary>How long before a position's first note the hand lets go of notes still ringing where it is: a
    /// little more than the quickest shift over so many frets takes (a ringing note is cut short for the shift, but
    /// not by much: it gives this many times the quickest travel). [EST]</summary>
    public static double ShiftRoom(int frets) => Strike + Touch + ShiftGive * Travel(frets, 0);
    private const double ShiftGive = 1.25;

    /// <summary>How long a finger takes from one place to another: longer for further, as a hand moves.</summary>
    // (To another string a finger lifts off and comes down again: that takes longer than moving along one.)
    public static double Travel(float frets, float strings) =>
        Math.Clamp(0.05 + 0.03 * Math.Abs(frets) + 0.015 * Math.Abs(strings) + 0.07 * Math.Min(1, Math.Abs(strings)), 0.05, 0.45);
}
