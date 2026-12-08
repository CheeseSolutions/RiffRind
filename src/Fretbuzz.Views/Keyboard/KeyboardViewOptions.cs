using System.Numerics;
using Fretbuzz.Play.Keyboard;

namespace Fretbuzz.Views.Keyboard;

/// <summary>
/// How the keyboard view draws a chart, in drawing terms. The app fills it from the player's view settings; the view
/// only reads it. One instance per view, changed in place (no allocation per frame).
/// </summary>
public sealed class KeyboardViewOptions
{
    /// <summary>World units per second the notes travel; higher spreads them out.</summary>
    public float NoteSpeed { get; set; } = 9f;
    /// <summary>The staff's scroll speed: pixels per second at a staff space of 10 pixels (the staff scales with the view).</summary>
    public float StaffSpeed { get; set; } = 200f;
    /// <summary>Scales by name under the section.</summary>
    public bool Theory { get; set; } = true;
    /// <summary>The notes aren't drawn (an exercise by ear): the keyboard, the beats and the verdicts stay.</summary>
    public bool HideNotes { get; set; }
    /// <summary>The keys the player holds down; null: none are shown.</summary>
    public KeyState? Pressed { get; set; }
    /// <summary>Keys shown besides those the part plays (the stretch the player's device reaches); null: only the part's.</summary>
    public (int Lowest, int Highest)? Include { get; set; }
    /// <summary>A short word on a key (the computer key that plays it); null: none.</summary>
    public Func<int, string?>? KeyLabel { get; set; }
    /// <summary>The octave's number on every C.</summary>
    public bool OctaveNames { get; set; } = true;
    /// <summary>Translucent hands that play the chart with the fingering planned for it.</summary>
    public bool Hands { get; set; } = true;
    /// <summary>The hands' size against an average hand's (<see cref="Fretbuzz.Body.HandAnatomy"/>).</summary>
    public float HandSize { get; set; } = 1f;
    /// <summary>Every note's finger (1 the thumb to 5) on its bar and over the ghost fingertips.</summary>
    public bool FingerNumbers { get; set; } = true;
    /// <summary>Notes throw light around themselves (on their keys and the lane while they sound).</summary>
    public bool Glow { get; set; } = true;
    /// <summary>A note's colour by its hand (0: none in particular, 1: left, 2: right).</summary>
    public Func<int, Vector4> NoteColor { get; set; } = static _ => new Vector4(0.36f, 0.80f, 0.62f, 1);
    public Vector4 White { get; set; } = new(0.92f, 0.91f, 0.87f, 1);
    public Vector4 Black { get; set; } = new(0.10f, 0.10f, 0.12f, 1);
    /// <summary>A key held down.</summary>
    public Vector4 Held { get; set; } = new(0.98f, 0.86f, 0.36f, 1);
    /// <summary>The words the views write into the picture (the app's string table).</summary>
    public ViewTexts Texts { get; set; } = ViewTexts.English;
}
