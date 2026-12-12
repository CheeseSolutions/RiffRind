using System.Numerics;

namespace RiffRind.Views;

/// <summary>The colours every view shares, so a mark, a bend or a verdict looks the same on the highway and the tab.</summary>
public static class ViewColors
{
    public static readonly Vector3 Background = new(0.045f, 0.045f, 0.06f);
    public static readonly Vector4 Text = new(0.95f, 0.95f, 0.97f, 1), Dim = new(0.6f, 0.6f, 0.68f, 1);
    /// <summary>Technique marks, section names and chord degrees.</summary>
    public static readonly Vector4 Mark = new(1f, 0.85f, 0.4f, 1);
    /// <summary>Bends and scales.</summary>
    public static readonly Vector4 Bend = new(0.6f, 0.88f, 1f, 1);
    /// <summary>The tremolo bar's line and its depth (highway and tab): a teal no string has.</summary>
    public static readonly Vector4 Bar = new(0.25f, 0.95f, 0.85f, 1);
    /// <summary>The tremolo bar itself, a ghost like the hands: its metal arm and its tip.</summary>
    public static readonly Vector4 BarArm = new(0.78f, 0.8f, 0.86f, 1f), BarTip = new(0.93f, 0.91f, 0.85f, 1f), BarPlate = new(0.42f, 0.44f, 0.5f, 0.5f);
    public static readonly Vector4 Hit = new(0.5f, 1f, 0.55f, 1);
    /// <summary>A miss as it happens (flash, word, number); <see cref="Missed"/> is the dimmed note it leaves.</summary>
    public static readonly Vector4 Miss = new(1f, 0.25f, 0.2f, 1), Missed = new(0.55f, 0.16f, 0.15f, 1);
    /// <summary>A wrong attack on the note to play.</summary>
    public static readonly Vector4 Wrong = new(1f, 0.7f, 0.2f, 1);
    /// <summary>The ghost hands' body (faint: the notes show through) and the pick.</summary>
    public static readonly Vector4 Hand = new(0.78f, 0.86f, 1f, 0.34f), Pick = new(1f, 0.85f, 0.4f, 0.95f),
        PickEdge = new(0.45f, 0.3f, 0.05f, 0.95f), PalmMute = new(1f, 1f, 1f, 0.45f);
    /// <summary>Where a ghost finger presses: a white disc (a bar for a barre) with a dark rim and the finger's number.</summary>
    public static readonly Vector4 FingerLabel = new(1f, 1f, 1f, 0.97f), FingerLabelEdge = new(0.05f, 0.05f, 0.08f, 0.8f),
        FingerDigit = new(0.04f, 0.04f, 0.06f, 1f);
    /// <summary>Muted (dead) notes.</summary>
    public static readonly Vector4 Muted = new(0.55f, 0.55f, 0.6f, 1);

    // ---------------- the scene: what the notes travel over and arrive at ----------------

    /// <summary>The lane the notes travel down (both instruments) and the rails along its two edges, a keyboard's black
    /// keys' lanes and the line between two octaves.</summary>
    public static readonly Vector4 Lane = new(0.085f, 0.085f, 0.11f, 1), LaneRail = new(0.3f, 0.3f, 0.4f, 1), KeyLane = new(0.085f, 0.085f, 0.105f, 1),
        BlackKeyLane = new(0.06f, 0.06f, 0.075f, 1), OctaveLine = new(0.2f, 0.2f, 0.26f, 1);
    /// <summary>A bar's first beat and its other beats across the lane, and the bar's number beside it.</summary>
    public static readonly Vector4 Downbeat = new(0.42f, 0.42f, 0.52f, 1), Beat = new(0.22f, 0.22f, 0.28f, 1), BarNumber = new(0.6f, 0.6f, 0.7f, 0.9f);
    /// <summary>The frets' lines down the lane: the nut's, an octave's, any other; and the lanes of the frets with markers.</summary>
    public static readonly Vector4 NutLane = new(0.75f, 0.72f, 0.62f, 1), OctaveFretLane = new(0.6f, 0.6f, 0.7f, 1), FretLane = new(0.32f, 0.32f, 0.4f, 1),
        MarkerLane = new(0.11f, 0.11f, 0.145f, 1);
    /// <summary>The neck: its board, fret wires, nut, inlays, headstock and tuner posts.</summary>
    public static readonly Vector4 Wood = new(0.2f, 0.125f, 0.085f, 1), Wire = new(0.78f, 0.78f, 0.82f, 1), Bone = new(0.9f, 0.87f, 0.76f, 1),
        Inlay = new(0.86f, 0.86f, 0.9f, 1), Headstock = new(0.13f, 0.11f, 0.11f, 1), Metal = new(0.74f, 0.74f, 0.78f, 1),
        Binding = new(0.82f, 0.78f, 0.66f, 1);
    /// <summary>A shadow where one thing stands on or hangs over another (its alpha: how dark).</summary>
    public static readonly Vector4 Shadow = new(0, 0, 0, 0.45f);
    /// <summary>Where the hand is to be on the neck, down the lane; the fret numbers under the board (the hand's own frets in <see cref="Text"/>).</summary>
    public static readonly Vector4 HandZone = new(0.35f, 0.55f, 1f, 0.13f), HandZoneEdge = new(0.45f, 0.65f, 1f, 0.55f), FretNumber = new(0.72f, 0.7f, 0.68f, 1);
    /// <summary>A chord's frame: its pane (a strummed-again chord's is denser) and its edge.</summary>
    public static readonly Vector4 ChordPane = new(0.9f, 0.9f, 1f, 0.08f), ChordPaneDense = new(0.85f, 0.85f, 1f, 0.2f), ChordEdge = new(0.92f, 0.92f, 1f, 0.9f);
    /// <summary>The line the notes arrive at on a keyboard, the keyboard's case, and the words on white and on black keys.</summary>
    public static readonly Vector4 HitLine = new(0.82f, 0.82f, 0.9f, 1), KeyCase = new(0.045f, 0.045f, 0.055f, 1),
        InkOnWhite = new(0.08f, 0.08f, 0.1f, 1), InkOnBlack = new(0.9f, 0.9f, 0.92f, 1);
    /// <summary>The felt behind a keyboard's keys, the lines between its white keys' lanes, and every other octave's lanes (a shade lighter).</summary>
    public static readonly Vector4 Felt = new(0.42f, 0.07f, 0.08f, 1), KeyLaneLine = new(0.115f, 0.115f, 0.145f, 1), KeyLaneOctave = new(0.095f, 0.095f, 0.118f, 1);
    /// <summary>The words over the picture that aren't the title: details, what comes next, the score's small print.</summary>
    public static readonly Vector4 HudDim = new(0.7f, 0.7f, 0.78f, 1), HudScore = new(0.75f, 0.75f, 0.82f, 1);
}
