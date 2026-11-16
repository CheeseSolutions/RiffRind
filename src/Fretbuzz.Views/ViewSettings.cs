namespace Fretbuzz.Views;

/// <summary>How a player wants to see the chart (saved per player in the app's settings).</summary>
public sealed record ViewSettings
{
    /// <summary>World units per second the notes travel; higher spreads them out.</summary>
    public float NoteSpeed { get; init; } = 9f;
    /// <summary>Mirror the neck: low frets on the right.</summary>
    public bool LeftHanded { get; init; }
    /// <summary>Draw the lowest-pitched string on top (as you look down at the guitar) instead of at the bottom.</summary>
    public bool LowStringOnTop { get; init; }
    public bool ShowFretNumbersOnNotes { get; init; } = true;
}
