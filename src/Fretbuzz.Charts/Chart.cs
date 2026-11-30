using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

/// <summary>
/// A part prepared for playing it, whatever instrument plays it (built once when a part is chosen, never per frame):
/// its notes as they are heard, look-ups by time, the rhythm, what must be heard of it (attack groups and holds) and
/// its theory. An instrument's own chart adds what only it has (<see cref="Guitar.GuitarChart"/>: strings, frets, hands).
/// </summary>
public class Chart
{
    public Song Song { get; }
    public Part Part { get; }
    /// <summary>The part's notes as anything can hear them, in play order; an instrument's own notes share the indices.</summary>
    public PartNote[] Sounds { get; }
    public Beat[] Beats { get; }
    public Section[] Sections { get; }
    public IReadOnlyList<TimeSignature> TimeSignatures => Song.TimeSignatures;
    public double LongestSustain { get; }
    /// <summary>Notes struck together and rests, with written values (empty when the song has no beat grid).</summary>
    public Onset[] Onsets { get; }
    /// <summary>Notes struck together that can be verified by pitch (M9), in time order.</summary>
    public NoteGroup[] Groups { get; }
    /// <summary>Per note: its attack group in <see cref="Groups"/>, or -1 when it has none (tied, ignored, unknown harmonic).</summary>
    public int[] GroupOfNote { get; }
    /// <summary>Pitches that must sound after an attack (sustains, bends, slide ends, tied notes), in time order.</summary>
    public NoteHold[] Holds { get; }
    /// <summary>Per note: how many of <see cref="Holds"/> are its.</summary>
    public int[] HoldCount { get; }
    /// <summary>Chord names and degrees, keys, scales and progressions (<see cref="ChartTheory"/>).</summary>
    public ChartTheory Theory { get; }

    /// <summary>What of its player it was prepared for (<see cref="ChartFactory"/>).</summary>
    public PlayedBy PlayedBy { get; init; } = PlayedBy.Anyone;

    public Chart(Song song, Part part) : this(song, part, null) { }

    /// <param name="theory">The part's theory when the instrument has its own; null: worked out from the pitches.</param>
    protected Chart(Song song, Part part, ChartTheory? theory)
    {
        Song = song;
        Part = part;
        Sounds = part.PitchNotes();
        Beats = [.. song.Beats];
        Sections = [.. song.SectionsOf(part)];
        LongestSustain = Sounds.Length == 0 ? 0 : Sounds.Max(n => n.Length);
        Onsets = Rhythm.Build(Sounds, Beats, song.TimeSignatures);
        (Groups, GroupOfNote, Holds, HoldCount) = DetectionPlan.Build(Sounds);
        Theory = theory ?? new ChartTheory(song, part);
    }

    /// <summary>Index of the first note that may still be visible at <paramref name="time"/> (sustains included).</summary>
    public int FirstNote(double time) => LowerBound(Sounds, time - LongestSustain - 0.25, static n => n.Time);
    public int FirstOnset(double time) => LowerBound(Onsets, time, static o => o.Time);
    public int FirstBeat(double time) => LowerBound(Beats, time - 0.5, static b => b.Time);

    public int SectionAt(double time)
    {
        for (var i = Sections.Length - 1; i >= 0; i--) if (Sections[i].Start <= time) return i;
        return -1;
    }

    /// <summary>Notes this close (one's start to another's) are struck together: one chord, one event.</summary>
    public const double Together = 0.002;

    public static int LowerBound<T>(T[] items, double time, Func<T, double> key)
    {
        int lo = 0, hi = items.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (key(items[mid]) < time) lo = mid + 1; else hi = mid;
        }
        return lo;
    }
}

/// <summary>
/// Notes struck together: <see cref="Count"/> notes from <see cref="First"/> in <see cref="Chart.Sounds"/>, the distinct
/// pitches to verify (harmonics at the pitch they sound). <see cref="Unpitched"/>: dead notes or pinch harmonics only,
/// where any attack counts.
/// </summary>
public sealed record NoteGroup(double Time, int First, int Count, int[] Midis, bool Unpitched = false);
