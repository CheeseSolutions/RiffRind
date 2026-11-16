using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// A track prepared for drawing (built once when a track is chosen, never per frame): sorted arrays, look-up
/// bounds and chord frames.
/// </summary>
public sealed class ChartData
{
    public Song Song { get; }
    public Track Track { get; }
    public Note[] Notes { get; }
    public Chord[] Chords { get; }
    public HandPosition[] HandPositions { get; }
    public Beat[] Beats { get; }
    public Section[] Sections { get; }
    public int Strings { get; }
    /// <summary>Highest fret the chart uses (at least 12), so the neck is drawn wide enough.</summary>
    public int MaxFret { get; }
    public double LongestSustain { get; }
    /// <summary>Per chord: lowest and highest fretted fret, lowest and highest string (fret −1 if all open).</summary>
    public (int MinFret, int MaxFret, int MinString, int MaxString)[] ChordFrames { get; }
    /// <summary>Per chord: whether it repeats the previous chord's shape (drawn without its name).</summary>
    public bool[] ChordRepeats { get; }
    /// <summary>Notes struck together and rests, with written values (empty when the song has no beat grid).</summary>
    public Onset[] Onsets { get; }
    /// <summary>Per note: the next note on the same string, or -1 (slides, hammer-ons and pull-offs connect to it).</summary>
    public int[] NextOnString { get; }
    /// <summary>Notes struck together that detection can verify by pitch (M9), in time order.</summary>
    public NoteGroup[] Groups { get; }
    /// <summary>Per note: its group in <see cref="Groups"/>, or -1 when it isn't verified (dead notes, harmonics, ignored).</summary>
    public int[] GroupOfNote { get; }

    public ChartData(Song song, Track track)
    {
        Song = song;
        Track = track;
        Notes = [.. track.Notes.OrderBy(n => n.Time).ThenBy(n => n.String)];
        Chords = [.. track.Chords];
        HandPositions = [.. track.HandPositions.OrderBy(h => h.Time)];
        Beats = [.. song.Beats];
        Sections = [.. song.Sections];
        Strings = Math.Max(1, track.StringCount);
        MaxFret = Math.Max(12, Notes.Length == 0 ? 0 : Notes.Max(n => Math.Max(n.Fret, Math.Max(n.SlideTo, n.UnpitchedSlideTo))));
        LongestSustain = Notes.Length == 0 ? 0 : Notes.Max(n => n.Sustain);
        Onsets = Rhythm.Build(Notes, Beats, song.TimeSignatures);
        NextOnString = Rhythm.NextOnString(Notes);
        (Groups, GroupOfNote) = BuildGroups(Notes, track);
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
    }

    /// <summary>Whether detection checks this note's pitch now (stage 4 adds the techniques left out here).</summary>
    public static bool Verifiable(in Note n) =>
        !n.Has(Technique.Mute) && !n.Has(Technique.Harmonic) && !n.Has(Technique.PinchHarmonic) && !n.Has(Technique.Ignore);

    private static (NoteGroup[], int[]) BuildGroups(Note[] notes, Track track)
    {
        var groups = new List<NoteGroup>();
        var of = new int[notes.Length];
        Array.Fill(of, -1);
        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time < 0.002) j++;
            var midis = new List<int>();
            for (var k = i; k < j; k++)
            {
                if (!Verifiable(notes[k]) || notes[k].String >= track.Tuning.Length) continue;
                var midi = track.Pitch(notes[k]);
                if (!midis.Contains(midi)) midis.Add(midi);
                of[k] = groups.Count;
            }
            if (midis.Count > 0) groups.Add(new NoteGroup(notes[i].Time, i, j - i, [.. midis]));
            i = j;
        }
        return ([.. groups], of);
    }

    public string ShapeName(int chord) => Chords[chord].Shape >= 0 && Chords[chord].Shape < Track.Shapes.Count ? Track.Shapes[Chords[chord].Shape].Name : "";

    /// <summary>Index of the first note that may still be visible at <paramref name="time"/> (sustains included).</summary>
    public int FirstNote(double time) => LowerBound(Notes, time - LongestSustain - 0.25, static n => n.Time);
    public int FirstChord(double time) => LowerBound(Chords, time - LongestSustain - 0.25, static c => c.Time);
    public int FirstOnset(double time) => LowerBound(Onsets, time, static o => o.Time);
    public int FirstBeat(double time) => LowerBound(Beats, time - 0.5, static b => b.Time);

    /// <summary>The hand position in effect at <paramref name="time"/>, or null.</summary>
    public HandPosition? HandAt(double time)
    {
        var i = LowerBound(HandPositions, time + 1e-6, static h => h.Time) - 1;
        return i >= 0 ? HandPositions[i] : HandPositions.Length > 0 ? HandPositions[0] : null;
    }

    public int SectionAt(double time)
    {
        for (var i = Sections.Length - 1; i >= 0; i--) if (Sections[i].Start <= time) return i;
        return -1;
    }

    internal static int LowerBound<T>(T[] items, double time, Func<T, double> key)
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

/// <summary>Notes struck together: <see cref="Count"/> notes from <see cref="First"/> in <see cref="ChartData.Notes"/>, the distinct pitches to verify.</summary>
public sealed record NoteGroup(double Time, int First, int Count, int[] Midis);
