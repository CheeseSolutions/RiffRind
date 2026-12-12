namespace RiffRind.AppCore;

public enum ViewMode { Highway, Tab, TechnicalTab, HighwayAndTab }

/// <summary>What a keyboard player sees: the lanes, the staff (sheet music), or the staff as a strip over the lanes.</summary>
public enum KeyboardViewMode { Lane, Staff, LaneAndStaff }

/// <summary>
/// What the views say about the music: nothing, chord names and keys, or those and each chord's degree in the key
/// (Roman numerals), for learning what a progression is.
/// </summary>
public enum TheoryLabels { Off, Names, NamesAndNumerals }

/// <summary>Which way the highway's neck looks: away from the player (their own view, through the neck: the strings
/// beyond the fret wires, the fingers behind them) or toward the player (as in a mirror: strings and hands in front).</summary>
public enum NeckFacing { Away, Toward }

/// <summary>
/// How a player wants to see a chart, whatever they play (saved in their profile); what only an instrument's views
/// have is in a block of its own (<see cref="Guitar"/>). The screens turn it into the views' own options.
/// </summary>
public sealed record ViewSettings
{
    /// <summary>World units per second the notes travel; higher spreads them out.</summary>
    public float NoteSpeed { get; set; } = 9f;
    public TheoryLabels Theory { get; set; } = TheoryLabels.NamesAndNumerals;
    /// <summary>Notes throw light around themselves: near the line, while they sound, along their tails (off: a calmer picture, and less for the graphics card to do).</summary>
    public bool Glow { get; set; } = true;
    /// <summary>No notes, only the instrument and the beat (a lesson's transcribing by ear; never saved).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HideNotes { get; set; }
    /// <summary>The highway and the tab.</summary>
    public GuitarViewSettings Guitar { get; set; } = new();

    /// <summary>The keyboard's lanes and staff.</summary>
    public KeyboardViewSettings Keyboard { get; set; } = new();

    /// <summary>With the guitar's views changed by <paramref name="change"/>.</summary>
    public ViewSettings WithGuitar(Func<GuitarViewSettings, GuitarViewSettings> change) => this with { Guitar = change(Guitar) };
    /// <summary>With the keyboard's views changed by <paramref name="change"/>.</summary>
    public ViewSettings WithKeyboard(Func<KeyboardViewSettings, KeyboardViewSettings> change) => this with { Keyboard = change(Keyboard) };

    /// <summary>Repairs what a hand-edited file put out of range.</summary>
    internal ViewSettings Normalized() => this with
    {
        NoteSpeed = float.IsFinite(NoteSpeed) ? Math.Clamp(NoteSpeed, 4, 20) : 9,
        Theory = Enum.IsDefined(Theory) ? Theory : TheoryLabels.NamesAndNumerals,
        Guitar = (Guitar ?? new()).Normalized(),
        Keyboard = (Keyboard ?? new()).Normalized(),
    };
}

/// <summary>How a player wants to see a chart on a keyboard. The screens turn it into <c>RiffRind.Views.Keyboard.KeyboardViewOptions</c>.</summary>
public sealed record KeyboardViewSettings
{
    public KeyboardViewMode Mode { get; set; } = KeyboardViewMode.Lane;
    /// <summary>Staff scroll speed in pixels per second at a 10-pixel staff space (the staff scales with the view).</summary>
    public float StaffSpeed { get; set; } = 200f;
    /// <summary>The octave's number on every C.</summary>
    public bool OctaveNames { get; set; } = true;
    /// <summary>Played on the computer's keys: each key's letter on the key it plays.</summary>
    public bool KeyLetters { get; set; } = true;
    /// <summary>Translucent hands that play the chart with the fingering planned for it (docs/keyboard-hands.md).</summary>
    public bool GhostHands { get; set; } = true;
    /// <summary>Every note's finger (1 the thumb to 5) on its bar and over the ghost fingertips.</summary>
    public bool FingerNumbers { get; set; } = true;

    internal KeyboardViewSettings Normalized() => this with
    {
        StaffSpeed = float.IsFinite(StaffSpeed) ? Math.Clamp(StaffSpeed, 80, 600) : 200,
        Mode = Enum.IsDefined(Mode) ? Mode : KeyboardViewMode.Lane,
    };
}

/// <summary>
/// How a player wants to see a guitar or bass chart: the highway's switches, the tab's, and the split between the
/// two (<see cref="Mode"/>). The screens turn it into <c>RiffRind.Views.Guitar.ViewOptions</c>.
/// </summary>
public sealed record GuitarViewSettings
{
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
    /// <summary>Highway: the scale of the passage being played ghosted on the strings (needs <see cref="ViewSettings.Theory"/> on).</summary>
    public bool ScalePositions { get; set; } = true;
    /// <summary>Highway: the scale outlines carry their degree ("1", "♭3").</summary>
    public bool ScaleDegrees { get; set; }
    /// <summary>Highway: translucent hands showing how the notes are played.</summary>
    public bool GhostHands { get; set; } = true;
    /// <summary>Highway: which finger presses each note, a number on a white disc (at the ghost fingertip, else mid-fret).</summary>
    public bool FingerNumbers { get; set; } = true;
    /// <summary>Highway: how the picking hand sounds each note, at the ghost hand: a pick's stroke as an arrow, the
    /// plucking finger as its letter (p, i, m, a).</summary>
    public bool PluckMarks { get; set; }
    /// <summary>Highway: which way the neck looks; the board's curve, the strings over the frets and the ghost hands follow.</summary>
    public NeckFacing Facing { get; set; } = NeckFacing.Away;
    /// <summary>Highway: a string shimmers while its note sounds.</summary>
    public bool RingingStrings { get; set; } = true;
    /// <summary>Highway: bends and vibrato pull the string aside.</summary>
    public bool StringBends { get; set; } = true;
    /// <summary>Highway: a fretted string is pressed down to the board behind its fret wire.</summary>
    public bool StringPress { get; set; } = true;

    internal GuitarViewSettings Normalized() => this with
    {
        TabSpeed = float.IsFinite(TabSpeed) ? Math.Clamp(TabSpeed, 80, 600) : 220,
        Mode = Enum.IsDefined(Mode) ? Mode : ViewMode.Highway,
        Facing = Enum.IsDefined(Facing) ? Facing : NeckFacing.Away,
    };
}
