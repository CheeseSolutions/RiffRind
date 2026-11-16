namespace Fretbuzz.Views;

public enum ViewMode { Highway, Tab, TechnicalTab, HighwayAndTab }

/// <summary>How a player wants to see the chart (saved per player in the app's settings).</summary>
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
}
