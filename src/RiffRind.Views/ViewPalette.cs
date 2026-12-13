using System.Numerics;

namespace RiffRind.Views;

/// <summary>
/// The colours a view draws in, so a mark, a bend or a verdict looks the same on the highway and the tab. The highway
/// and the keyboard are a dark stage in every theme (<see cref="Stage"/>; High contrast brightens it,
/// <see cref="StageHighContrast"/>); the tab and the staff are paper that follows the theme (<see cref="Stage"/> in
/// Dark, <see cref="LightPaper"/>, <see cref="HighContrastPaper"/>). The defaults are the dark stage's.
/// </summary>
public sealed class ViewPalette
{
    /// <summary>The dark stage: the highway and keyboard in every theme, and the tab and staff in Dark.</summary>
    public static ViewPalette Stage { get; } = new();

    /// <summary>The stage in High contrast: black, its lines, words and string colours brighter.</summary>
    public static ViewPalette StageHighContrast { get; } = new()
    {
        Background = Vector3.Zero,
        Dim = new(0.85f, 0.85f, 0.9f, 1),
        Muted = new(0.78f, 0.78f, 0.82f, 1),
        Lane = new(0.05f, 0.05f, 0.065f, 1),
        LaneRail = new(0.8f, 0.8f, 0.9f, 1),
        KeyLane = new(0.05f, 0.05f, 0.06f, 1),
        BlackKeyLane = new(0, 0, 0, 1),
        OctaveLine = new(0.5f, 0.5f, 0.6f, 1),
        Downbeat = new(0.8f, 0.8f, 0.9f, 1),
        Beat = new(0.42f, 0.42f, 0.5f, 1),
        BarNumber = new(0.92f, 0.92f, 0.96f, 1),
        FretLane = new(0.55f, 0.55f, 0.65f, 1),
        MarkerLane = new(0.09f, 0.09f, 0.12f, 1),
        FretNumber = new(0.92f, 0.9f, 0.88f, 1),
        HandZoneEdge = new(0.6f, 0.75f, 1f, 0.85f),
        KeyLaneLine = new(0.35f, 0.35f, 0.42f, 1),
        KeyLaneOctave = new(0.07f, 0.07f, 0.09f, 1),
        HudDim = new(0.9f, 0.9f, 0.95f, 1),
        HudScore = new(0.95f, 0.95f, 0.98f, 1),
        NowLine = new(1, 1, 1, 1),
        InkContrast = 7,
    };

    /// <summary>The tab and the staff in Light: dark ink on paper.</summary>
    public static ViewPalette LightPaper { get; } = new()
    {
        Background = new(0.965f, 0.955f, 0.935f),
        Text = new(0.1f, 0.1f, 0.12f, 1),
        Strong = new(0, 0, 0, 1),
        Dim = new(0.36f, 0.36f, 0.42f, 1),
        Mark = new(0.56f, 0.34f, 0, 1),
        Bend = new(0.04f, 0.38f, 0.62f, 1),
        Bar = new(0, 0.45f, 0.4f, 1),
        Hit = new(0.08f, 0.5f, 0.18f, 1),
        Miss = new(0.78f, 0.1f, 0.08f, 1),
        Wrong = new(0.64f, 0.34f, 0, 1),
        Muted = new(0.42f, 0.42f, 0.46f, 1),
        TabLine = new(0.6f, 0.6f, 0.64f, 1),
        StaffLine = new(0.42f, 0.42f, 0.46f, 1),
        NowLine = new(0, 0, 0, 0.7f),
        Fingering = new(0.12f, 0.32f, 0.72f, 1),
        InkContrast = 4.5f,
    };

    /// <summary>The tab and the staff in High contrast: white and bright ink on black.</summary>
    public static ViewPalette HighContrastPaper { get; } = new()
    {
        Background = Vector3.Zero,
        Text = new(1, 1, 1, 1),
        Dim = new(0.85f, 0.85f, 0.9f, 1),
        Mark = new(1f, 0.88f, 0.3f, 1),
        Bend = new(0.62f, 0.9f, 1f, 1),
        Miss = new(1f, 0.45f, 0.4f, 1),
        Muted = new(0.78f, 0.78f, 0.82f, 1),
        TabLine = new(0.75f, 0.75f, 0.8f, 1),
        StaffLine = new(0.8f, 0.8f, 0.85f, 1),
        NowLine = new(1, 1, 1, 1),
        Fingering = new(0.62f, 0.8f, 1f, 1),
        InkContrast = 7,
    };

    public Vector3 Background { get; init; } = new(0.045f, 0.045f, 0.06f);
    public Vector4 Text { get; init; } = new(0.95f, 0.95f, 0.97f, 1);
    public Vector4 Dim { get; init; } = new(0.6f, 0.6f, 0.68f, 1);
    /// <summary>The strongest ink: a highlighted label, a played note's frame.</summary>
    public Vector4 Strong { get; init; } = new(1, 1, 1, 1);
    /// <summary>Technique marks, section names and chord degrees.</summary>
    public Vector4 Mark { get; init; } = new(1f, 0.85f, 0.4f, 1);
    /// <summary>Bends and scales.</summary>
    public Vector4 Bend { get; init; } = new(0.6f, 0.88f, 1f, 1);
    /// <summary>The tremolo bar's line and its depth (highway and tab): a teal no string has.</summary>
    public Vector4 Bar { get; init; } = new(0.25f, 0.95f, 0.85f, 1);
    /// <summary>The tremolo bar itself, a ghost like the hands: its metal arm and its tip.</summary>
    public Vector4 BarArm { get; init; } = new(0.78f, 0.8f, 0.86f, 1f);
    public Vector4 BarTip { get; init; } = new(0.93f, 0.91f, 0.85f, 1f);
    public Vector4 BarPlate { get; init; } = new(0.42f, 0.44f, 0.5f, 0.5f);
    public Vector4 Hit { get; init; } = new(0.5f, 1f, 0.55f, 1);
    /// <summary>A miss as it happens (flash, word, number); <see cref="Missed"/> is the dimmed note it leaves.</summary>
    public Vector4 Miss { get; init; } = new(1f, 0.25f, 0.2f, 1);
    public Vector4 Missed { get; init; } = new(0.55f, 0.16f, 0.15f, 1);
    /// <summary>A wrong attack on the note to play.</summary>
    public Vector4 Wrong { get; init; } = new(1f, 0.7f, 0.2f, 1);
    /// <summary>The ghost hands' body (faint: the notes show through) and the pick.</summary>
    public Vector4 Hand { get; init; } = new(0.78f, 0.86f, 1f, 0.34f);
    public Vector4 Pick { get; init; } = new(1f, 0.85f, 0.4f, 0.95f);
    public Vector4 PickEdge { get; init; } = new(0.45f, 0.3f, 0.05f, 0.95f);
    public Vector4 PalmMute { get; init; } = new(1f, 1f, 1f, 0.45f);
    /// <summary>Where a ghost finger presses: a white disc (a bar for a barre) with a dark rim and the finger's number.</summary>
    public Vector4 FingerLabel { get; init; } = new(1f, 1f, 1f, 0.97f);
    public Vector4 FingerLabelEdge { get; init; } = new(0.05f, 0.05f, 0.08f, 0.8f);
    public Vector4 FingerDigit { get; init; } = new(0.04f, 0.04f, 0.06f, 1f);
    /// <summary>Muted (dead) notes.</summary>
    public Vector4 Muted { get; init; } = new(0.55f, 0.55f, 0.6f, 1);

    // ---------------- the tab and the staff ----------------

    /// <summary>The tab's string lines and the staff's lines.</summary>
    public Vector4 TabLine { get; init; } = new(0.42f, 0.42f, 0.5f, 1);
    public Vector4 StaffLine { get; init; } = new(0.5f, 0.5f, 0.58f, 1);
    /// <summary>The line at now, across a scrolling tab or staff.</summary>
    public Vector4 NowLine { get; init; } = new(1f, 1f, 1f, 0.8f);
    /// <summary>A note's left-hand finger in the tab.</summary>
    public Vector4 Fingering { get; init; } = new(0.55f, 0.75f, 1f, 1);

    // ---------------- the scene: what the notes travel over and arrive at ----------------

    /// <summary>The lane the notes travel down (both instruments) and the rails along its two edges, a keyboard's black
    /// keys' lanes and the line between two octaves.</summary>
    public Vector4 Lane { get; init; } = new(0.085f, 0.085f, 0.11f, 1);
    public Vector4 LaneRail { get; init; } = new(0.3f, 0.3f, 0.4f, 1);
    public Vector4 KeyLane { get; init; } = new(0.085f, 0.085f, 0.105f, 1);
    public Vector4 BlackKeyLane { get; init; } = new(0.06f, 0.06f, 0.075f, 1);
    public Vector4 OctaveLine { get; init; } = new(0.2f, 0.2f, 0.26f, 1);
    /// <summary>A bar's first beat and its other beats across the lane, and the bar's number beside it.</summary>
    public Vector4 Downbeat { get; init; } = new(0.42f, 0.42f, 0.52f, 1);
    public Vector4 Beat { get; init; } = new(0.22f, 0.22f, 0.28f, 1);
    public Vector4 BarNumber { get; init; } = new(0.6f, 0.6f, 0.7f, 0.9f);
    /// <summary>The frets' lines down the lane: the nut's, an octave's, any other; and the lanes of the frets with markers.</summary>
    public Vector4 NutLane { get; init; } = new(0.75f, 0.72f, 0.62f, 1);
    public Vector4 OctaveFretLane { get; init; } = new(0.6f, 0.6f, 0.7f, 1);
    public Vector4 FretLane { get; init; } = new(0.32f, 0.32f, 0.4f, 1);
    public Vector4 MarkerLane { get; init; } = new(0.11f, 0.11f, 0.145f, 1);
    /// <summary>The neck: its board, fret wires, nut, inlays, headstock and tuner posts.</summary>
    public Vector4 Wood { get; init; } = new(0.2f, 0.125f, 0.085f, 1);
    public Vector4 Wire { get; init; } = new(0.78f, 0.78f, 0.82f, 1);
    public Vector4 Bone { get; init; } = new(0.9f, 0.87f, 0.76f, 1);
    public Vector4 Inlay { get; init; } = new(0.86f, 0.86f, 0.9f, 1);
    public Vector4 Headstock { get; init; } = new(0.13f, 0.11f, 0.11f, 1);
    public Vector4 Metal { get; init; } = new(0.74f, 0.74f, 0.78f, 1);
    public Vector4 Binding { get; init; } = new(0.82f, 0.78f, 0.66f, 1);
    /// <summary>A shadow where one thing stands on or hangs over another (its alpha: how dark).</summary>
    public Vector4 Shadow { get; init; } = new(0, 0, 0, 0.45f);
    /// <summary>Where the hand is to be on the neck, down the lane; the fret numbers under the board (the hand's own frets in <see cref="Text"/>).</summary>
    public Vector4 HandZone { get; init; } = new(0.35f, 0.55f, 1f, 0.13f);
    public Vector4 HandZoneEdge { get; init; } = new(0.45f, 0.65f, 1f, 0.55f);
    public Vector4 FretNumber { get; init; } = new(0.72f, 0.7f, 0.68f, 1);
    /// <summary>A chord's frame: its pane (a strummed-again chord's is denser) and its edge.</summary>
    public Vector4 ChordPane { get; init; } = new(0.9f, 0.9f, 1f, 0.08f);
    public Vector4 ChordPaneDense { get; init; } = new(0.85f, 0.85f, 1f, 0.2f);
    public Vector4 ChordEdge { get; init; } = new(0.92f, 0.92f, 1f, 0.9f);
    /// <summary>The line the notes arrive at on a keyboard, the keyboard's case, and the words on white and on black keys.</summary>
    public Vector4 HitLine { get; init; } = new(0.82f, 0.82f, 0.9f, 1);
    public Vector4 KeyCase { get; init; } = new(0.045f, 0.045f, 0.055f, 1);
    public Vector4 InkOnWhite { get; init; } = new(0.08f, 0.08f, 0.1f, 1);
    public Vector4 InkOnBlack { get; init; } = new(0.9f, 0.9f, 0.92f, 1);
    /// <summary>The felt behind a keyboard's keys, the lines between its white keys' lanes, and every other octave's lanes (a shade lighter).</summary>
    public Vector4 Felt { get; init; } = new(0.42f, 0.07f, 0.08f, 1);
    public Vector4 KeyLaneLine { get; init; } = new(0.115f, 0.115f, 0.145f, 1);
    public Vector4 KeyLaneOctave { get; init; } = new(0.095f, 0.095f, 0.118f, 1);
    /// <summary>The words over the picture that aren't the title: details, what comes next, the score's small print.</summary>
    public Vector4 HudDim { get; init; } = new(0.7f, 0.7f, 0.78f, 1);
    public Vector4 HudScore { get; init; } = new(0.75f, 0.75f, 0.82f, 1);

    /// <summary>The contrast a player's colour (a string's, a hand's) is brought to against <see cref="Background"/> by <see cref="Ink"/>; 0 leaves it as it is.</summary>
    public float InkContrast { get; init; }

    /// <summary>
    /// A player's colour (a string's, a hand's) as this palette draws it: darkened on light paper, brightened on a
    /// black ground, until it stands out from <see cref="Background"/> by <see cref="InkContrast"/>; the hue stays.
    /// </summary>
    public Vector4 Ink(Vector4 color)
    {
        if (InkContrast <= 0) return color;
        var ground = Luminance(Background);
        var light = ground > 0.5f;
        var rgb = new Vector3(color.X, color.Y, color.Z);
        for (var i = 0; i < 16 && Contrast(Luminance(rgb), ground) < InkContrast; i++)
            rgb = light ? rgb * 0.85f : Vector3.Lerp(rgb, Vector3.One, 0.2f);
        return new Vector4(rgb, color.W);
    }

    /// <summary>The WCAG contrast ratio between two colours.</summary>
    public static float Contrast(Vector3 a, Vector3 b) => Contrast(Luminance(a), Luminance(b));

    private static float Contrast(float a, float b) => (MathF.Max(a, b) + 0.05f) / (MathF.Min(a, b) + 0.05f);

    private static float Luminance(Vector3 c) => 0.2126f * Linear(c.X) + 0.7152f * Linear(c.Y) + 0.0722f * Linear(c.Z);

    private static float Linear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
}
