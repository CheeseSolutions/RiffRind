using System.Numerics;

namespace Fretbuzz.Views;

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
}
