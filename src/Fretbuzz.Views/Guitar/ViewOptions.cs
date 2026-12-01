using Fretbuzz.Charts.Guitar;
using Fretbuzz.Charts;
using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// How the views draw a chart, in drawing terms. The app fills it from the player's view settings; the views only
/// read it. One instance per view, changed in place (no allocation per frame).
/// </summary>
public sealed class ViewOptions
{
    /// <summary>World units per second the highway's notes travel; higher spreads them out.</summary>
    public float NoteSpeed { get; set; } = 9f;
    /// <summary>The neck's shape: how the strings fan out toward the bridge and the board's radius.</summary>
    public NeckShape Neck { get; set; } = NeckShape.LesPaul;
    /// <summary>How large the ghost hands are, in average hands (1: about 187 mm from the wrist to the middle fingertip).</summary>
    public float HandSize { get; set; } = 1f;
    /// <summary>How many frets the highway's neck has (a chart that goes higher gets more).</summary>
    public int Frets { get; set; } = Views.Guitar.Neck.DefaultFrets;
    /// <summary>Which way the neck looks: the player's own view through it, or facing the player as in a mirror.</summary>
    public NeckFacing Facing { get; set; }
    /// <summary>Mirror the neck: low frets on the right.</summary>
    public bool LeftHanded { get; set; }
    /// <summary>Draw the lowest-pitched string on top instead of at the bottom.</summary>
    public bool LowStringOnTop { get; set; }
    /// <summary>Fret numbers over the highway's approaching notes.</summary>
    public bool FretNumbersOnNotes { get; set; } = true;
    /// <summary>Tab scroll speed in pixels per second at a 24-pixel string gap (the tab scales with the view).</summary>
    public float TabSpeed { get; set; } = 220f;
    /// <summary>Technical tab: fretting fingers next to the fret numbers.</summary>
    public bool Fingers { get; set; } = true;
    /// <summary>Chord names, keys and scales (<see cref="Fretbuzz.Charts.ChartTheory"/>).</summary>
    public bool Theory { get; set; } = true;
    /// <summary>With <see cref="Theory"/>: each chord's degree in the key (Roman numerals).</summary>
    public bool Numerals { get; set; } = true;
    /// <summary>With <see cref="Theory"/>: the passage's scale ghosted on the highway's strings.</summary>
    public bool ScalePositions { get; set; } = true;
    /// <summary>The scale outlines carry their degree ("1", "♭3", "5"): lessons turn it on.</summary>
    public bool ScaleDegrees { get; set; }
    /// <summary>The notes are not drawn (nor the hands that would play them): transcribing by ear.</summary>
    public bool HideNotes { get; set; }
    /// <summary>Highway: translucent hands showing how the notes are played.</summary>
    public bool Hands { get; set; } = true;
    /// <summary>Highway: the finger pressing each note as a number on a white disc: at the ghost hand's fingertip, or
    /// without the hands in the middle of the note's fret.</summary>
    public bool FingerNumbers { get; set; } = true;
    /// <summary>Highway: at the picking hand, a pick's stroke as an arrow and the plucking finger as its letter (p, i, m, a).</summary>
    public bool PluckMarks { get; set; }
    /// <summary>Highway: a string shimmers while its note sounds.</summary>
    public bool Ringing { get; set; } = true;
    /// <summary>Highway: bends and vibrato pull the string aside.</summary>
    public bool StringBends { get; set; } = true;
    /// <summary>Highway: a fretted string is pressed down to the board behind its fret wire.</summary>
    public bool StringPress { get; set; } = true;
    /// <summary>
    /// The colour of string s (0 = lowest-pitched) of n: the theme's string palette, so a string looks the same in
    /// the views and the screens. Set it once, not per frame (a new delegate allocates).
    /// </summary>
    public Func<int, int, Vector4> StringColor { get; set; } = static (_, _) => new Vector4(0.85f, 0.85f, 0.9f, 1);
    /// <summary>The words the views write into the picture (the app's string table).</summary>
    public ViewTexts Texts { get; set; } = ViewTexts.English;
}

/// <summary>
/// The words the views write into the picture. The app builds them from its string table; <see cref="English"/> is
/// for the tools and tests that draw without one.
/// </summary>
public sealed record ViewTexts(string NextSection, string In, string Seconds, string FirstNoteIn, string Streak, string Of,
    string Miss, string Early, string Late, string DownTo, string UpTo, string To, string Fret, string Frets, string Arpeggio)
{
    public static ViewTexts English { get; } = new("next:", "in", "s", "first note in", "streak", "of", "MISS", "early", "late",
        "down to", "up to", "to", "fret", "frets", "arpeggio");

    /// <summary>Where a passage runs, in words: "A4 down to E3"; on a guitar's neck also "· frets 5–8".</summary>
    public string Describe(PhraseRange r, PhraseNeck? neck = null)
    {
        string Note(int midi) => Music.Notes.Name(midi, r.Flats, signs: true);
        var range = r.Last < r.First ? $"{Note(r.First)} {DownTo} {Note(r.Last)}"
            : r.Last > r.First ? $"{Note(r.First)} {UpTo} {Note(r.Last)}"
            : $"{Note(r.Low)} {To} {Note(r.High)}";
        if (neck is not { HandStays: true } n) return range;
        return n.LowFret == n.HighFret ? $"{range} · {Fret} {n.LowFret}" : $"{range} · {Frets} {n.LowFret}–{n.HighFret}";
    }
}
