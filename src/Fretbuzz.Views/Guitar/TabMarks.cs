using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Charts;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// What the tab writes over a chart, worked out once per chart instead of while drawing: the notes struck together
/// (one onset gets one "P.M."), whether a palm-mute or let-ring span runs on to the next onset, which slides run into
/// the next note on their string, and the strings' names in the gutter.
/// </summary>
internal sealed class TabMarks
{
    /// <summary>A span (P.M., let ring) runs on to the next onset when that one has it too and comes within this long.</summary>
    private const double SpanGap = 1.5;
    /// <summary>A slide runs into the next note on its string when that one starts on the slide's fret this soon after.</summary>
    private const double SlideGap = 0.08;

    /// <summary>
    /// Notes struck together: [<see cref="First"/>, <see cref="End"/>) in the chart's notes, their techniques together,
    /// the largest bend and sustain, and the next onset's time.
    /// </summary>
    public readonly record struct MarkGroup(double Time, int First, int End, Technique Marks, double Bend, double Sustain, double NextTime,
        bool PalmMuteOn, bool LetRingOn, bool PalmMuteOpen, bool LetRingOpen);

    public GuitarChart Chart { get; }
    public MarkGroup[] Onsets { get; }
    /// <summary>Per note: its onset in <see cref="Onsets"/>.</summary>
    public int[] OnsetOfNote { get; }
    /// <summary>Per note: its slide ends on the next note of its string (drawn as one line into it).</summary>
    public bool[] SlideLinks { get; }
    /// <summary>Per string (0 = lowest-pitched): its open note's name, spelled for the song's key.</summary>
    public string[] StringNames { get; }

    public TabMarks(GuitarChart chart)
    {
        Chart = chart;
        var notes = chart.Notes;
        var onsets = new List<MarkGroup>();
        OnsetOfNote = new int[notes.Length];
        for (var i = 0; i < notes.Length;)
        {
            var end = i;
            Technique marks = Technique.None;
            double bend = 0, sustain = 0;
            for (; end < notes.Length && notes[end].Time == notes[i].Time; end++)
            {
                marks |= notes[end].Techniques;
                bend = Math.Max(bend, notes[end].MaxBend);
                sustain = Math.Max(sustain, notes[end].Sustain);
                OnsetOfNote[end] = onsets.Count;
            }
            onsets.Add(new MarkGroup(notes[i].Time, i, end, marks, bend, sustain, end < notes.Length ? notes[end].Time : notes[i].Time + 1, false, false, false, false));
            i = end;
        }
        for (var k = 0; k < onsets.Count; k++)
        {
            var o = onsets[k];
            var next = k + 1 < onsets.Count ? onsets[k + 1].Marks : Technique.None;
            var close = o.NextTime - o.Time < SpanGap;
            onsets[k] = o with
            {
                PalmMuteOn = (o.Marks & next & Technique.PalmMute) != 0 && close,
                LetRingOn = (o.Marks & next & Technique.LetRing) != 0 && close,
                PalmMuteOpen = k > 0 && onsets[k - 1].PalmMuteOn,
                LetRingOpen = k > 0 && onsets[k - 1].LetRingOn,
            };
        }
        Onsets = [.. onsets];

        SlideLinks = new bool[notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            var next = chart.NextOnString[i];
            ref readonly var note = ref notes[i];
            SlideLinks[i] = note.SlideTarget >= 0 && next >= 0 && notes[next].Time - (note.Time + note.Sustain) < SlideGap && notes[next].Fret == note.SlideTarget;
        }

        var flats = chart.Theory.Key?.PrefersFlats ?? false;
        StringNames = [.. chart.Track.Tuning.Select(midi => Notes.PitchClass(midi, flats, signs: true))];
    }
}
