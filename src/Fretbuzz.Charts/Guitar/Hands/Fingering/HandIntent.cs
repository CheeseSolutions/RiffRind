using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

using static Fretbuzz.Charts.Hands.HandTiming;
using static GuitarHandTiming;

/// <summary>
/// A finger on the neck for a while: on <see cref="String"/> (and <see cref="Across"/> more strings toward the
/// hand's side: a barre) at <see cref="Fret"/>, sliding to <see cref="EndFret"/>. Down at <see cref="Start"/>, wanted
/// until <see cref="End"/> (its note sounds, or the plan keeps it), off the string by <see cref="Cut"/> at the latest
/// (a lower note on its string, a place another finger takes that it can't stay behind, the hand leaving).
/// </summary>
/// <param name="Note">The chart note it is down for (its first).</param>
/// <param name="Wire">1: over the fret wire, where a natural harmonic is touched.</param>
/// <param name="Pick">The picking hand's taps: 1 the pick's edge (a scrape).</param>
/// <param name="Leave">When the hand it belongs to leaves for a new position (the finger goes then, not before); none: <see cref="double.MinValue"/>.</param>
/// <param name="Land">With <paramref name="Leave"/>: when the hand is at its new position (the finger is over its next place by then, where it can be).</param>
/// <param name="Light">1: laid on the string, not pressed (a dead note).</param>
/// <param name="PullsOff">It plucks the string as it lets go.</param>
/// <param name="Hammered">It sounds its note by falling on it.</param>
/// <param name="Guide">Through the shift after it the finger stays on its string and glides to its next note (a guide
/// finger: Niedt), while the hand moves: from <paramref name="GlideFrom"/> to <paramref name="GlideTo"/>.</param>
/// <param name="Early">It lands this long ahead of the others of its chord (the landing order); less than nothing: that
/// much later than a finger does, in a hurried shift.</param>
/// <param name="Supports">It only stands behind another finger's bend.</param>
/// <param name="Fades">Its slide ends nowhere (an unpitched slide): it lets the string up along the way.</param>
/// <param name="Stopped">It lets the string up at <paramref name="End"/> and keeps touching it (a staccato note).</param>
public readonly record struct FingerHold(double Start, double End, double Cut, float String, int Fret, int EndFret, int Note, float Across = 0, float Wire = 0, float Pick = 0,
    double Leave = double.MinValue, float Light = 0, bool PullsOff = false, bool Hammered = false, bool Guide = false, double GlideFrom = 0, double GlideTo = 0, double Early = 0, bool Supports = false, bool Stopped = false, bool Fades = false, double Land = double.MinValue)
{
    /// <summary>When it is off its string: once it isn't wanted any more, or cut short before.</summary>
    public double Until => Math.Min(End, Cut);
    /// <summary>The hand shifts away under it (<see cref="Leave"/> and <see cref="Land"/> say when).</summary>
    public bool Shifts => Leave != double.MinValue;
    /// <summary>It touches the string over the fret wire (a natural harmonic).</summary>
    public bool OnWire => Wire > 0;
    /// <summary>It lies on the string without pressing it (a dead note).</summary>
    public bool Laid => Light > 0;
    /// <summary>One fingertip pressing one string behind its fret: no barre, harmonic or dead note.</summary>
    public bool Plain => Across == 0 && !OnWire && !Laid;
}

/// <summary>How the fretting hand holds the neck (docs/fingering.md, section 3, "The thumb and the grip").</summary>
public enum Grip
{
    /// <summary>The thumb behind the neck, opposite the first two fingers.</summary>
    Behind,
    /// <summary>The thumb hooked over the top of the neck: the fulcrum of bends and of a rock vibrato.</summary>
    Over,
    /// <summary>The thumb low behind the neck and the wrist dropped, for a barre.</summary>
    Barre,
    /// <summary>Past the neck's heel: the thumb stays at the heel and the hand reaches on from there.</summary>
    High,
}

/// <summary>The hand holds the neck by <see cref="Grip"/> from <see cref="From"/> to <see cref="To"/>
/// (<see cref="Grip.Behind"/> wherever no span says otherwise).</summary>
/// <param name="Degree">How much of the grip: a thumb hooked over the neck comes as far over as the push needs it.</param>
public readonly record struct GripSpan(double From, double To, Grip Grip, float Degree = 1);

/// <summary>
/// What the fretting hand does with a <see cref="Fingering"/>, decided once, here (the plan's last pass; the motion
/// carries it out and the views draw it, neither decides again): every finger's holds in time order, with fingers
/// kept down under later notes, planted ahead of a pull-off, standing behind a bend, lying across strings, letting
/// go together when the hand shifts and gliding through the shift where they guide it, landing in order in a chord;
/// and the grip the hand has on the neck.
/// </summary>
public sealed partial class HandIntent
{
    /// <summary>Per finger (0 index to 3 little finger): its holds in time order.</summary>
    public FingerHold[][] Holds { get; }
    /// <summary>The picking hand's taps on the neck, in time order.</summary>
    public FingerHold[] Taps { get; }
    /// <summary>The grips other than <see cref="Grip.Behind"/>, per kind in time order, none of a kind overlapping.</summary>
    public GripSpan[] Grips { get; }
    /// <summary>When the thumb hooked over the neck braces a push (the bends that need it, each by itself: spans of
    /// <see cref="Grip.Over"/> with how far over, in time order, none overlapping).</summary>
    public GripSpan[] Braces { get; }
    /// <summary>Per note: from when its string may rise for a pre-bend, its finger being down (NaN: not pre-bent).</summary>
    public double[] PreBendFrom { get; }

    public static HandIntent None { get; } = new([[], [], [], []], [], [], [], []);

    private HandIntent(FingerHold[][] holds, FingerHold[] taps, GripSpan[] grips, GripSpan[] braces, double[] preBendFrom) =>
        (Holds, Taps, Grips, Braces, PreBendFrom) = (holds, taps, grips, braces, preBendFrom);

    public static HandIntent Of(GuitarNote[] notes, Fingering fingering, int[] nextOnString, int strings)
    {
        var preBendFrom = new double[notes.Length];
        Array.Fill(preBendFrom, double.NaN);
        var (holds, taps) = CollectHolds(notes, fingering, nextOnString, preBendFrom);
        PlantAhead(holds, notes, fingering, nextOnString);
        AddHelpers(holds, notes, fingering.Reach, fingering.Load);
        LetGoBehindOthers(holds, fingering.Reach);
        LetGoWhenDone(holds, notes);
        ShiftTogether(holds, notes, fingering);
        LandInOrder(holds);
        LandEarlyAcrossStrings(holds);
        LandWithAHurriedShift(holds, notes, fingering);
        fingering.Bends(BendDirections(notes, fingering, strings));
        var grips = GripsOf(holds, notes, fingering, out var braces);
        return new HandIntent([.. holds.Select(h => h.ToArray())], [.. taps], grips, braces, preBendFrom);
    }
}
