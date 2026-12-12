namespace RiffRind.Charts.Hands;

/// <summary>The times a hand's plan and the motion that carries it out count with, on any instrument: when a finger
/// comes down, how long a move takes and when it is made. An instrument adds how long its own ways take (a guitar's:
/// <see cref="Guitar.Hands.GuitarHandTiming"/>). [EST] where no source is named (docs/fingering.md, section 3).</summary>
internal static class HandTiming
{
    /// <summary>A finger comes down this long before its note (35 to 65 ms measured: Heijink and Meulenbroek);
    /// a note is held at least this long.</summary>
    public const double Strike = 0.035, Touch = 0.04;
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
}
