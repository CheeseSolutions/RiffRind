using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Views.Guitar;

/// <summary>
/// How the views write a note's techniques. The highway draws them as symbols on the gem (HighwayView.GemFace); the tab writes them
/// as tab notation in the lane above the staff (P.M., P.H.). Bends are said the same way in both.
/// </summary>
internal static class NoteMarks
{
    /// <summary>A bend in the guitarist's words: semitones (the model's unit, Rocksmith's and Guitar Pro's) as steps, a full bend being 2.</summary>
    public static string BendSteps(double semitones) => semitones switch
    {
        <= 0 => "",
        < 0.75 => "¼",
        < 1.5 => "½",
        < 2.5 => "full",
        < 3.5 => "1½",
        < 4.5 => "2",
        _ => "2½",
    };

    /// <summary>
    /// How far the tremolo bar goes, in the guitarist's words: steps with their sign, as tab writes it (-½, -1, -6,
    /// +1). Rounded to half steps; "" at rest.
    /// </summary>
    public static string BarSteps(double semitones)
    {
        var halves = (int)Math.Round(Math.Abs(semitones));
        if (halves == 0) return "";
        var sign = semitones < 0 ? "-" : "+";
        var (whole, half) = (halves / 2, halves % 2 == 1);
        return sign + (whole == 0 ? "½" : half ? $"{whole}½" : whole.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The tab's mark for an onset's techniques other than the spans (P.M., let ring), bends, vibrato and tremolo,
    /// which it draws itself.
    /// </summary>
    public static string TabMark(Technique t) =>
        (t & Technique.Tap) != 0 ? "T" : (t & Technique.PinchHarmonic) != 0 ? "P.H." : (t & Technique.Slap) != 0 ? "S" :
        (t & Technique.Pop) != 0 ? "P" : (t & Technique.Accent) != 0 ? ">" : (t & Technique.Staccato) != 0 ? "•" : "";

    /// <summary>A bend that comes back down before the note ends (the tab draws the release).</summary>
    public static bool Released(in GuitarNote note) =>
        note.Bend is { Length: > 1 } bend && bend[^1].Semitones < note.MaxBend - 0.25;
}
