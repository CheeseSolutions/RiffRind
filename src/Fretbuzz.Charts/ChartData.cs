using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Charts.Hands;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

/// <summary>
/// A track prepared for playing it (built once when a track is chosen, never per frame): the notes sorted, look-ups by
/// time, chord frames, rhythm, the detection plan and the theory. The views draw from it; how they draw is theirs.
/// </summary>
public sealed class ChartData
{
    public Song Song { get; }
    public GuitarPart Track { get; }
    public GuitarNote[] Notes { get; }
    public Chord[] Chords { get; }
    /// <summary>The chart's own hand positions (Rocksmith anchors); empty when the format has none.</summary>
    public HandPosition[] HandPositions { get; }
    /// <summary>What <see cref="HandAt"/> answers from: the chart's hand positions, or the planned fingering's where
    /// the chart has none (Guitar Pro, MusicXML), a finger per fret wide.</summary>
    private readonly HandPosition[] _hands;
    public Beat[] Beats { get; }
    public Section[] Sections { get; }
    public IReadOnlyList<TimeSignature> TimeSignatures => Song.TimeSignatures;
    public int Strings { get; }
    /// <summary>Highest fret the chart uses, slides included (0 without notes).</summary>
    public int MaxFret { get; }
    public double LongestSustain { get; }
    /// <summary>Per chord: lowest and highest fretted fret, lowest and highest string (fret −1 if all open).</summary>
    public (int MinFret, int MaxFret, int MinString, int MaxString)[] ChordFrames { get; }
    /// <summary>Per chord: whether it repeats the previous chord's shape within 2.5 s (its name needn't be said again).</summary>
    public bool[] ChordRepeats { get; }
    /// <summary>Notes struck together and rests, with written values (empty when the song has no beat grid).</summary>
    public Onset[] Onsets { get; }
    /// <summary>Per note: the next note on the same string, or -1 (slides, hammer-ons and pull-offs connect to it).</summary>
    public int[] NextOnString { get; }
    /// <summary>Notes struck together that detection can verify by pitch (M9), in time order.</summary>
    public NoteGroup[] Groups { get; }
    /// <summary>Per note: its attack group in <see cref="Groups"/>, or -1 when it has none (tied, ignored, unknown harmonic).</summary>
    public int[] GroupOfNote { get; }
    /// <summary>Pitches that must sound after an attack (sustains, bends, slide ends, tied notes), in time order.</summary>
    public NoteHold[] Holds { get; }
    /// <summary>Per note: how many of <see cref="Holds"/> are its.</summary>
    public int[] HoldCount { get; }
    /// <summary>Chord names and degrees, keys, scales and progressions (<see cref="ChartTheory"/>).</summary>
    public ChartTheory Theory { get; }
    /// <summary>A finger per note and the fretting hand's positions (<see cref="FingeringPlanner"/>).</summary>
    public Fingering Fingering { get; }
    /// <summary>How the fretting hand moves through the chart.</summary>
    public HandMotion Hands { get; }
    /// <summary>How the picking hand plays the chart.</summary>
    public Picking Picking { get; }

    /// <summary>The hand the fingering is planned for: null for the classic rule (a finger per fret and one more,
    /// anywhere), else a real hand of that size on the part's instrument (<see cref="HandReach.RealHand"/>).</summary>
    public HandSize? Hand { get; }

    /// <param name="hand">See <see cref="Hand"/>.</param>
    public ChartData(Song song, GuitarPart track, HandSize? hand = null)
    {
        Song = song;
        Track = track;
        Hand = hand;
        Notes = [.. track.Notes.OrderBy(n => n.Time).ThenBy(n => n.String)];
        Chords = [.. track.Chords];
        HandPositions = [.. track.HandPositions.OrderBy(h => h.Time)];
        Beats = [.. song.Beats];
        Sections = [.. song.SectionsOf(track)];
        Strings = Math.Max(1, track.StringCount);
        MaxFret = Notes.Length == 0 ? 0 : Notes.Max(n => Math.Max(n.Fret, Math.Max(n.SlideTo, n.UnpitchedSlideTo)));
        LongestSustain = Notes.Length == 0 ? 0 : Notes.Max(n => n.Sustain);
        Onsets = Rhythm.Build(Notes, Beats, song.TimeSignatures);
        NextOnString = Rhythm.NextOnString(Notes);
        (Groups, GroupOfNote, Holds, HoldCount) = DetectionPlan.Build(Notes, track);
        ChordFrames = new (int, int, int, int)[Chords.Length];
        ChordRepeats = new bool[Chords.Length];
        for (var c = 0; c < Chords.Length; c++)
        {
            var shape = Chords[c].Shape >= 0 && Chords[c].Shape < track.Shapes.Count ? track.Shapes[Chords[c].Shape] : null;
            int minF = int.MaxValue, maxF = -1, minS = int.MaxValue, maxS = -1;
            if (shape is not null)
                for (var s = 0; s < shape.Frets.Length; s++)
                {
                    var f = shape.Frets[s];
                    if (f < 0) continue;
                    minS = Math.Min(minS, s);
                    maxS = Math.Max(maxS, s);
                    if (f == 0) continue;
                    minF = Math.Min(minF, f);
                    maxF = Math.Max(maxF, f);
                }
            ChordFrames[c] = (maxF < 0 ? -1 : minF, maxF, minS == int.MaxValue ? 0 : minS, Math.Max(0, maxS));
            ChordRepeats[c] = c > 0 && Chords[c - 1].Shape == Chords[c].Shape && Chords[c].Time - Chords[c - 1].Time < 2.5;
        }

        Theory = new ChartTheory(song, track);
        Fingering = FingeringPlanner.Plan(Notes, Strings, HandPositions, NextOnString, track.Shapes, track.ShapeSpans, arpeggios: Theory.Arpeggios,
            reach: hand is { } size ? HandReach.RealHand(track.Instrument, size) : HandReach.Frets);
        _hands = HandPositions.Length > 0 ? HandPositions : [.. Fingering.PositionArray.Select(p => new HandPosition(p.Time, p.Fret, 4))];
        Picking = new Picking(Notes, Chords, Beats, NextOnString);
        Hands = new HandMotion(Notes, Fingering, NextOnString, Picking);
    }

    /// <summary>Index of the first note that may still be visible at <paramref name="time"/> (sustains included).</summary>
    public int FirstNote(double time) => LowerBound(Notes, time - LongestSustain - 0.25, static n => n.Time);
    public int FirstChord(double time) => LowerBound(Chords, time - LongestSustain - 0.25, static c => c.Time);
    public int FirstOnset(double time) => LowerBound(Onsets, time, static o => o.Time);
    public int FirstBeat(double time) => LowerBound(Beats, time - 0.5, static b => b.Time);

    /// <summary>The hand position in effect at <paramref name="time"/> (the chart's, or the planned fingering's where
    /// the chart has none), or null when nothing is fretted.</summary>
    public HandPosition? HandAt(double time)
    {
        var i = LowerBound(_hands, time + 1e-6, static h => h.Time) - 1;
        return i >= 0 ? _hands[i] : _hands.Length > 0 ? _hands[0] : null;
    }

    public int SectionAt(double time)
    {
        for (var i = Sections.Length - 1; i >= 0; i--) if (Sections[i].Start <= time) return i;
        return -1;
    }

    /// <summary>Notes this close (one's start to another's) are struck together: one chord, one event.</summary>
    public const double Together = 0.002;

    /// <summary>The end of the notes struck with note <paramref name="first"/> (<paramref name="notes"/> in time order):
    /// the index after the last that is within <see cref="Together"/> of it.</summary>
    public static int StruckWith(GuitarNote[] notes, int first)
    {
        var end = first + 1;
        while (end < notes.Length && notes[end].Time - notes[first].Time <= Together) end++;
        return end;
    }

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
/// Notes struck together: <see cref="Count"/> notes from <see cref="First"/> in <see cref="ChartData.Notes"/>, the distinct
/// pitches to verify (harmonics at the pitch they sound). <see cref="Unpitched"/>: dead notes or pinch harmonics only,
/// where any attack counts.
/// </summary>
public sealed record NoteGroup(double Time, int First, int Count, int[] Midis, bool Unpitched = false);
