namespace Fretbuzz.AppCore;

public enum ViewMode { Highway, Tab, TechnicalTab, HighwayAndTab }

/// <summary>
/// What the views say about the music: nothing, chord names and keys, or those and each chord's degree in the key
/// (Roman numerals), for learning what a progression is.
/// </summary>
public enum TheoryLabels { Off, Names, NamesAndNumerals }

/// <summary>Which way the highway's neck looks: away from the player (their own view, through the neck: the strings
/// beyond the fret wires, the fingers behind them) or toward the player (as in a mirror: strings and hands in front).</summary>
public enum NeckFacing { Away, Toward }

/// <summary>
/// How a player wants to see the chart (saved in their profile). The screens turn it into the views' own options
/// (<c>Fretbuzz.Views.ViewOptions</c>) and the split between highway and tab (<see cref="Mode"/>).
/// </summary>
public sealed record ViewSettings
{
    /// <summary>World units per second the notes travel; higher spreads them out.</summary>
    public float NoteSpeed { get; set; } = 9f;
    /// <summary>Mirror the neck: low frets on the right.</summary>
    public bool LeftHanded { get; set; }
    /// <summary>Draw the lowest-pitched string on top (as you look down at the guitar) instead of at the bottom.</summary>
    public bool LowStringOnTop { get; set; }
    public bool ShowFretNumbersOnNotes { get; set; } = true;
    public ViewMode Mode { get; set; } = ViewMode.Highway;
    /// <summary>Tab scroll speed in pixels per second at a 24-pixel string gap (the tab scales with the view).</summary>
    public float TabSpeed { get; set; } = 220f;
    /// <summary>Technical tab: show fretting fingers next to the fret numbers.</summary>
    public bool ShowFingers { get; set; } = true;
    public TheoryLabels Theory { get; set; } = TheoryLabels.NamesAndNumerals;
    /// <summary>Highway: the scale of the passage being played ghosted on the strings (needs <see cref="Theory"/> on).</summary>
    public bool ScalePositions { get; set; } = true;
    /// <summary>Highway: the scale outlines carry their degree ("1", "♭3").</summary>
    public bool ScaleDegrees { get; set; }
    /// <summary>Highway: no notes, only the neck and the beat (a lesson's transcribing by ear; never saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HideNotes { get; set; }
    /// <summary>Highway: translucent hands showing how the notes are played.</summary>
    public bool GhostHands { get; set; } = true;
    /// <summary>Highway: which finger presses each note, a number on a white disc (at the ghost fingertip, else mid-fret).</summary>
    public bool FingerNumbers { get; set; } = true;
    /// <summary>Highway: which way the neck looks; the board's curve, the strings over the frets and the ghost hands follow.</summary>
    public NeckFacing Facing { get; set; } = NeckFacing.Away;
    /// <summary>Highway: a string shimmers while its note sounds.</summary>
    public bool RingingStrings { get; set; } = true;
    /// <summary>Highway: bends and vibrato pull the string aside.</summary>
    public bool StringBends { get; set; } = true;
    /// <summary>Highway: a fretted string is pressed down to the board behind its fret wire.</summary>
    public bool StringPress { get; set; } = true;

    /// <summary>Repairs what a hand-edited file put out of range.</summary>
    internal ViewSettings Normalized() => this with
    {
        NoteSpeed = float.IsFinite(NoteSpeed) ? Math.Clamp(NoteSpeed, 4, 20) : 9,
        TabSpeed = float.IsFinite(TabSpeed) ? Math.Clamp(TabSpeed, 80, 600) : 220,
        Mode = Enum.IsDefined(Mode) ? Mode : ViewMode.Highway,
        Theory = Enum.IsDefined(Theory) ? Theory : TheoryLabels.NamesAndNumerals,
        Facing = Enum.IsDefined(Facing) ? Facing : NeckFacing.Away,
    };
}
