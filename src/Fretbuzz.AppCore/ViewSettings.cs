namespace Fretbuzz.AppCore;

public enum ViewMode { Highway, Tab, TechnicalTab, HighwayAndTab }

/// <summary>
/// What the views say about the music: nothing, chord names and keys, or those and each chord's degree in the key
/// (Roman numerals), for learning what a progression is.
/// </summary>
public enum TheoryLabels { Off, Names, NamesAndNumerals }

/// <summary>Which way the highway's curved fretboard bends: its edges toward the player (the middle further away),
/// or its middle toward the player, as on a guitar you look down at.</summary>
public enum FretboardCurve { EdgesForward, MiddleForward }

/// <summary>Where the highway's fretting hand comes from: over the strings from above, its fingertips toward the player,
/// or from the player's side, its fingertips away.</summary>
public enum HandDirection { FromAbove, FromBelow }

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
    /// <summary>Highway: translucent hands showing how the notes are played.</summary>
    public bool GhostHands { get; set; } = true;
    /// <summary>Highway: which way the fretting ghost hand reaches over the strings.</summary>
    public HandDirection HandDirection { get; set; } = HandDirection.FromAbove;
    /// <summary>Highway: the neck's frets (a chart that goes higher gets more).</summary>
    public int Frets { get; set; } = 22;
    /// <summary>Highway: which way the fretboard's radius bends.</summary>
    public FretboardCurve Curve { get; set; } = FretboardCurve.EdgesForward;
}
