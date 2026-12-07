using System.Numerics;

namespace Fretbuzz.Views.Body;

/// <summary>
/// A ghost hand as it was drawn last, for the tools that measure hands (tools/Fretbuzz.Shots --check, --flicks):
/// what a hand on any instrument can be asked. Places are in the view's own units.
/// </summary>
public interface IHandProbe
{
    /// <summary>How many of the hand's digits play (a fretting hand's four fingers, a keyboard hand's five).</summary>
    int HandDigits { get; }
    /// <summary>How much of the hand is there (0: none).</summary>
    float HandPresence { get; }
    /// <summary>Where its knuckles were drawn, and the direction from its index to its little finger.</summary>
    Vector3 HandKnuckles { get; }
    Vector3 HandAcross { get; }
    /// <summary>Where its fingertips were drawn (one per digit that plays) and how much each pressed.</summary>
    ReadOnlySpan<Vector3> HandTips { get; }
    ReadOnlySpan<float> HandPresses { get; }
    /// <summary>Its joints (per digit: sideways, knuckle, middle, end; radians), then four numbers for the palm: its
    /// turn and its place, scaled so that a shift counts like a turn.</summary>
    ReadOnlySpan<float> HandBends { get; }
    /// <summary>The furthest a pressing fingertip was from where a finger bending only as fingers bend gets to (in
    /// finger lengths; 0: every finger was a real one).</summary>
    float HandStrain { get; }
    /// <summary>How far outside its place (its fret, its key) the worst pressing fingertip is drawn, in places
    /// (negative: inside). A finger drawn on another shows a wrong note.</summary>
    float HandOffPlace { get; }
    /// <summary>How far a finger that holds a guitar's tremolo bar while the hand plays is off it (millimetres of hand;
    /// NaN while none does).</summary>
    float BarOff => float.NaN;
    /// <summary>How far short of its place (millimetres of hand) a pressing finger is even with the palm where the
    /// moment's own fit puts it, and how far the palm was brought from its planned path toward that (0 to 1).</summary>
    float HandUnreached { get; }
    float HandCaughtUp { get; }
    /// <summary>Where the palm's fit of this very moment puts the knuckles, and what the fit leaves.</summary>
    Vector3 HandSolved { get; }
    float HandSolvedCost { get; }
    /// <summary>The plan's hand position (a fret, a key).</summary>
    float HandPosition { get; }
}
