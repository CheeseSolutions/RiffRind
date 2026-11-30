using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

/// <summary>
/// The key of a song and of each of its sections, worked out from the notes of all its parts together (the key is
/// the song's, not a part's: every seat sees the same). A section keeps the song's key unless its own notes clearly
/// say otherwise (a key change for the last chorus: notes outside the song's scale that the new key explains), and never moves to the relative key: a verse that leans on vi
/// is still in the song's key for someone learning what I, IV and vi are.
/// </summary>
public static class SongKeys
{
    /// <summary>How much better a section's own key must fit than the song's before it counts as a key change.</summary>
    private const double ChangeMargin = 0.15;
    /// <summary>Seconds of weighted notes a section needs before its own key is trusted.</summary>
    private const double SectionMinimum = 6;
    /// <summary>The share of a section's notes outside the song's scale before it can be in another key.</summary>
    private const double OutsideMinimum = 0.05;
    /// <summary>How close the relative key may fit and still win when the song starts or ends on its tonic.</summary>
    private const double RelativeMargin = 0.12;

    /// <summary>
    /// The song's key and one per section (same length as <paramref name="marks"/>, the song's by default); null
    /// keys when nothing sounds.
    /// </summary>
    public static (MusicalKey? Song, MusicalKey?[] Sections) Find(Song song, IReadOnlyList<Section>? marks = null)
    {
        marks ??= song.Sections;
        var tracks = song.Parts.OfType<GuitarPart>().Where(t => !t.IsAlternate && t.Tuning.Length > 0).ToList();
        if (tracks.Count == 0) tracks = [.. song.Parts.OfType<GuitarPart>().Where(t => t.Tuning.Length > 0)];

        var total = new double[12];
        var sections = new double[marks.Count][];
        for (var i = 0; i < sections.Length; i++) sections[i] = new double[12];
        var amounts = new double[sections.Length];
        (double Time, int Pitch) first = (double.MaxValue, 0), last = (double.MinValue, 0);

        foreach (var track in tracks)
        {
            var notes = track.Notes.Where(Pitched).OrderBy(n => n.Time).ToArray();
            for (var i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                // How long the note is heard: its sustain, or up to the next attack, at most 1.5 s.
                var next = i + 1;
                while (next < notes.Length && notes[next].Time <= note.Time + 1e-4) next++;
                var gap = next < notes.Length ? notes[next].Time - note.Time : note.Sustain;
                var weight = Math.Clamp(Math.Max(note.Sustain, gap), 0.05, 1.5);
                var pitch = track.Pitch(note);
                var pc = (pitch % 12 + 12) % 12;
                total[pc] += weight;
                var s = SectionOf(marks, note.Time);
                if (s >= 0) { sections[s][pc] += weight; amounts[s] += weight; }
                if (note.Time < first.Time - 1e-4 || (Math.Abs(note.Time - first.Time) <= 1e-4 && pitch < first.Pitch)) first = (note.Time, pitch);
                if (note.Time > last.Time + 1e-4 || (Math.Abs(note.Time - last.Time) <= 1e-4 && pitch < last.Pitch)) last = (note.Time, pitch);
            }
        }

        if (KeyFinder.Best(total) is not { } found) return (null, new MusicalKey?[sections.Length]);
        var key = found.Key;
        // Relative major and minor share their notes; the profiles tell them apart only by a little. Songs nearly
        // always end (and often start) on their tonic, so that decides a close call.
        var relative = key.Relative;
        if (found.Fit - KeyFinder.Fit(total, relative) < RelativeMargin)
        {
            var end = (last.Pitch % 12 + 12) % 12;
            var start = (first.Pitch % 12 + 12) % 12;
            if (end == relative.Tonic || (end != key.Tonic && start == relative.Tonic)) key = relative;
        }

        var keys = new MusicalKey?[sections.Length];
        for (var s = 0; s < sections.Length; s++)
        {
            keys[s] = key;
            if (amounts[s] < SectionMinimum || KeyFinder.Best(sections[s]) is not { } own) continue;
            if (own.Key == key || own.Key == key.Relative) continue;
            if (own.Fit - KeyFinder.Fit(sections[s], key) <= ChangeMargin) continue;
            // A riff that centres on another note of the same scale is still in the song's key: the section must
            // play notes the song's key doesn't have, and the new key must have most of them.
            var outside = Outside(sections[s], key) / amounts[s];
            if (outside >= OutsideMinimum && Outside(sections[s], own.Key) / amounts[s] <= outside / 3) keys[s] = own.Key;
        }
        return (key, keys);
    }

    /// <summary>How much of <paramref name="weights"/> lies outside the key's scale (minor: natural, with the raised seventh of V).</summary>
    private static double Outside(double[] weights, MusicalKey key)
    {
        ReadOnlySpan<int> scale = key.Minor ? [0, 2, 3, 5, 7, 8, 10, 11] : [0, 2, 4, 5, 7, 9, 11];
        double outside = 0;
        for (var pc = 0; pc < 12; pc++)
            if (!scale.Contains((pc - key.Tonic + 12) % 12)) outside += weights[pc];
        return outside;
    }

    /// <summary>Notes with a pitch that belongs to the harmony: no dead notes, harmonics (they sound elsewhere) or ignored notes.</summary>
    private static bool Pitched(GuitarNote n) =>
        !n.Has(Technique.Mute) && !n.Has(Technique.Harmonic) && !n.Has(Technique.PinchHarmonic) && !n.Has(Technique.Ignore);

    private static int SectionOf(IReadOnlyList<Section> sections, double time)
    {
        for (var i = sections.Count - 1; i >= 0; i--)
            if (sections[i].Start <= time + 1e-6) return i;
        return sections.Count > 0 ? 0 : -1;
    }
}
