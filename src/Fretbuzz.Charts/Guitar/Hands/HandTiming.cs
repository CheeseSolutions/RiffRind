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

    /// <summary>When the hand moves from one position to the <paramref name="next"/>: with time to spare it is there
    /// before its fingers go to their places; else it arrives with the note. It doesn't leave before the last note
    /// it plays where it is has been touched.</summary>
    public static (double From, double To) ShiftOver(in HandShift last, in HandShift next)
    {
        var gap = next.Time - Math.Max(last.Time, Math.Min(next.Free + Touch, next.Time));
        var span = Math.Min(ShiftSpan(next.Fret - last.Fret), gap);
        var early = Math.Clamp(gap - span - 0.3, 0, Approach + 0.1);
        return (next.Time - early - span, next.Time - early);
    }

    /// <summary>How long the hand takes over so many frets when it has the time.</summary>
    public static double ShiftSpan(int frets) => Math.Clamp(0.1 + 0.05 * Math.Abs(frets), 0.15, 0.6);

    /// <summary>How long a finger takes from one place to another: longer for further, as a hand moves.</summary>
    // (To another string a finger lifts off and comes down again: that takes longer than moving along one.)
    public static double Travel(float frets, float strings) =>
        Math.Clamp(0.05 + 0.03 * Math.Abs(frets) + 0.015 * Math.Abs(strings) + 0.07 * Math.Min(1, Math.Abs(strings)), 0.05, 0.45);
}
