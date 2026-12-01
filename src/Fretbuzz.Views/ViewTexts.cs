using Fretbuzz.Charts;
using Fretbuzz.Charts.Guitar;

namespace Fretbuzz.Views;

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
