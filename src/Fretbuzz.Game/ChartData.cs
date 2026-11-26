using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Game;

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
    /// <summary>Per note: its attack group in <see cref="Groups"/>, or -1 when it has none (tied, ignored, unknown harmonic).</summary>
    public int[] GroupOfNote { get; }
    /// <summary>Pitches that must sound after an attack (sustains, bends, slide ends, tied notes), in time order.</summary>
    public NoteHold[] Holds { get; }
    /// <summary>Per note: how many of <see cref="Holds"/> are its.</summary>
    public int[] HoldCount { get; }
    /// <summary>The song's key (all its parts together, <see cref="SongKeys"/>); null when nothing sounds.</summary>
    public MusicalKey? Key { get; }
    /// <summary>Per section: its key (the song's unless the section changes key).</summary>
    public MusicalKey?[] SectionKeys { get; }
    /// <summary>Per section: "Verse · G major" (the name alone when there is no key).</summary>
    public string[] SectionTitles { get; }
    /// <summary>Per section: whether its key differs from the section before it (the first section's always does).</summary>
    public bool[] KeyChanges { get; }
    /// <summary>
    /// Per chord: its name as shown ("Em", "D/F♯"): the chart's own when it fits the frets, else worked out from
    /// them (<see cref="ChordNamer"/>), spelt in the key; "" when it has none.
    /// </summary>
    public string[] ChordNames { get; }
    /// <summary>Per chord: its degree in the key at its time ("vi", "♭VII", "V7"); "" when it has no chord or key.</summary>
    public string[] ChordNumerals { get; }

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

        (Key, SectionKeys) = SongKeys.Find(song);
        SectionTitles = new string[Sections.Length];
        KeyChanges = new bool[Sections.Length];
        for (var i = 0; i < Sections.Length; i++)
        {
            SectionTitles[i] = SectionKeys[i] is { } k ? $"{Sections[i].Name} · {k.Name()}" : Sections[i].Name;
            KeyChanges[i] = SectionKeys[i] is not null && (i == 0 || SectionKeys[i] != SectionKeys[i - 1]);
        }
        ChordNames = new string[Chords.Length];
        ChordNumerals = new string[Chords.Length];
        var pitches = new List<int>(8);
        for (var c = 0; c < Chords.Length; c++)
            (ChordNames[c], ChordNumerals[c]) = Label(track, Chords[c], KeyAt(Chords[c].Time), pitches);
    }

    /// <summary>The name and numeral of one chord (see <see cref="ChordNames"/>).</summary>
    private static (string Name, string Numeral) Label(Track track, Chord chord, MusicalKey? key, List<int> pitches)
    {
        if (chord.Shape < 0 || chord.Shape >= track.Shapes.Count) return ("", "");
        var shape = track.Shapes[chord.Shape];
        pitches.Clear();
        for (var s = 0; s < shape.Frets.Length && s < track.Tuning.Length; s++)
            if (shape.Frets[s] >= 0) pitches.Add(track.Tuning[s] + shape.Frets[s]);
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pitches);
        // A muted strum has no harmony to name; the chart may still call it something.
        var muted = (chord.Style & ChordStyle.Mute) != 0;
        ChordSymbol? symbol = ChordSymbol.Parse(shape.Name) is { } written && ChordNamer.Fits(written, span) ? written : null;
        if (symbol is null && !muted) symbol = ChordNamer.FromPitches(span);
        if (symbol is not { } chordSymbol) return (shape.Name.Trim(), "");
        var name = chordSymbol.Name(key?.PrefersFlats ?? false);
        return (name, key is { } k && !muted ? k.Numeral(chordSymbol) : "");
    }

    /// <summary>The key at <paramref name="time"/>: its section's, else the song's.</summary>
    public MusicalKey? KeyAt(double time)
    {
        var s = SectionAt(time);
        return s >= 0 ? SectionKeys[s] : SectionKeys.Length > 0 ? SectionKeys[0] : Key;
    }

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
