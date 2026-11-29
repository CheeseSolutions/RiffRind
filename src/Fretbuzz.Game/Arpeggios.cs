using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Game;

/// <summary>
/// A chord picked string by string, held by the fretting hand as a whole from <see cref="Start"/> to
/// <see cref="End"/>: a fret per string (lowest first; −1 not played, 0 open) and a finger per string (−1 none).
/// <see cref="Chord"/>: what it sounds (null when no chord kind holds its notes); <see cref="FromChart"/>: the chart
/// marks it (a Rocksmith arpeggio handshape), else it was found in the notes (<see cref="Arpeggios.Find"/>).
/// </summary>
public sealed record HeldChord(double Start, double End, int[] Frets, int[] Fingers, ChordSymbol? Chord, bool FromChart)
{
    /// <summary>While finding: the fingers are the chart's own (not to be chosen anew).</summary>
    internal bool Own { get; init; }
}

/// <summary>
/// The arpeggios of a part: chords played one string at a time, which a player holds down as a whole (fewer moves,
/// the shape the hand knows) instead of fingering note by note. A chart may mark them (Rocksmith's arpeggio
/// handshapes); where it marks nothing (Guitar Pro, MusicXML, lessons), a run of notes is one when it plays every
/// string it touches at one fret, three strings or more, within a hand's span, and its notes make a chord.
/// </summary>
public static class Arpeggios
{
    /// <summary>Notes further apart than this (one's start to the next's) aren't one arpeggio.</summary>
    private const double Gap = 1.2;
    /// <summary>The frets a held shape spans at most (lowest to highest fretted).</summary>
    private const int Span = 3;
    private const double Simultaneous = 0.002;

    /// <summary>
    /// The held chords of <paramref name="notes"/> (in time order, then string), in time order. With
    /// <paramref name="useChart"/>: the chart's arpeggio shapes (<paramref name="shapes"/>, <paramref name="spans"/>),
    /// and the notes' own fingers for those found; else (as a chart without such marks is planned) only what is
    /// found, fingered as a chord book fingers it.
    /// </summary>
    /// <paramref name="look"/>: look for arpeggios in the notes (not on a bass, whose lines are no held chords).
    /// <paramref name="chords"/>: the chords struck around them (<see cref="Track.Chords"/>, shapes from
    /// <paramref name="shapes"/>): what is found is fingered together with them, so that a change moves as few fingers
    /// as it can (<see cref="ChordFingerings.Together"/>: Dsus2 under index and ring before a D).
    public static HeldChord[] Find(Note[] notes, IReadOnlyList<int> tuning, IReadOnlyList<ChordShape> shapes, IReadOnlyList<ShapeSpan> spans, bool useChart = true, bool look = true,
        IReadOnlyList<Chord>? chords = null)
    {
        var found = new List<HeldChord>();
        var strings = tuning.Count;
        // What the chart holds already (chords and arpeggios alike): nothing is looked for under it.
        var covered = new bool[notes.Length];
        if (useChart)
            foreach (var span in spans)
            {
                if (span.Shape < 0 || span.Shape >= shapes.Count) continue;
                var shape = shapes[span.Shape];
                if (span.IsArpeggio || shape.IsArpeggio)
                    found.Add(new HeldChord(span.Start, span.End, shape.Frets, shape.Fingers, Name(shape.Frets, tuning, shape.Name), true));
                for (var i = 0; i < notes.Length; i++)
                    if (notes[i].Time >= span.Start - 0.005 && notes[i].Time <= span.End + 0.005) covered[i] = true;
            }

        var book = new Dictionary<ChordSymbol, IReadOnlyList<ChordFingering>>();
        // The run being gathered: from note `first`, a fret per string (−2: not played yet).
        var frets = new int[strings];
        int first = -1, onsets = 0, singles = 0;
        double last = double.MinValue;
        void Restart(int at)
        {
            Array.Fill(frets, -2);
            first = at;
            onsets = singles = 0;
            last = double.MinValue;
        }
        void Close(int end)
        {
            if (first >= 0 && end > first) Consider(notes, first, end, frets, onsets, singles, tuning, useChart, found, book);
            first = -1;
        }
        Restart(-1);
        for (var i = 0; i < notes.Length && look;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time <= Simultaneous) j++;
            // An event that can't be part of a held shape ends the run (and starts none).
            var fits = true;
            for (var k = i; k < j && fits; k++)
            {
                ref readonly var n = ref notes[k];
                fits = !covered[k] && (uint)n.String < (uint)strings && n.Fret >= 0 && n.SlideTarget <= 0 && n.MaxBend <= 0
                    && !n.Has(Technique.Tap) && !n.Has(Technique.Harmonic) && !n.Has(Technique.Mute);
            }
            if (!fits) { Close(i); i = j; continue; }
            if (first < 0) Restart(i);
            // Does it go on the run: no string at another fret, not long after, still within a hand's span?
            var goesOn = notes[i].Time - last <= Gap;
            if (goesOn)
            {
                int low = int.MaxValue, high = 0;
                for (var s = 0; s < strings; s++)
                    if (frets[s] > 0) (low, high) = (Math.Min(low, frets[s]), Math.Max(high, frets[s]));
                for (var k = i; k < j && goesOn; k++)
                {
                    var had = frets[notes[k].String];
                    goesOn = had == -2 || had == notes[k].Fret;
                    if (notes[k].Fret > 0) (low, high) = (Math.Min(low, notes[k].Fret), Math.Max(high, notes[k].Fret));
                }
                goesOn &= high == 0 || high - low <= Span;
                // A run that is an arpeggio already ends where a note comes on a lower string than any it played: a new
                // bass starts the next chord (else the chord after would lose its first note to this one).
                if (goesOn && onsets >= 4)
                {
                    var lowest = Array.FindIndex(frets, f => f != -2);
                    for (var k = i; k < j && goesOn; k++) goesOn = lowest < 0 || notes[k].String >= lowest;
                }
            }
            if (!goesOn && last != double.MinValue)
            {
                Close(i);
                Restart(i);
            }
            for (var k = i; k < j; k++) frets[notes[k].String] = notes[k].Fret;
            onsets++;
            if (j - i == 1) singles++;
            last = notes[i].Time;
            i = j;
        }
        Close(notes.Length);
        found.Sort((a, b) => a.Start.CompareTo(b.Start));
        return Together(found, notes, shapes, chords ?? []);
    }

    /// <summary>
    /// The found arpeggios fingered as one hand plays them with the chords around them (the order the part plays them
    /// in); a shape with the chart's own fingers (a lesson's) keeps them, and so do the chart's.
    /// </summary>
    private static HeldChord[] Together(List<HeldChord> found, Note[] notes, IReadOnlyList<ChordShape> shapes, IReadOnlyList<Chord> chords)
    {
        if (!found.Exists(a => !a.FromChart && !a.Own)) return [.. found.Select(a => a with { Own = false })];
        var played = found.Select(a => (a.Start, a.Frets, Arpeggio: found.IndexOf(a)))
            .Concat(chords.Where(c => c.Shape >= 0 && c.Shape < shapes.Count).Select(c => (Start: c.Time, shapes[c.Shape].Frets, Arpeggio: -1)))
            .OrderBy(p => p.Start).ToList();
        var keys = new List<string>();
        var shapesOf = new List<int[]>();
        var order = new List<int>();
        foreach (var (_, frets, _) in played)
        {
            var key = string.Join(',', frets);
            var at = keys.IndexOf(key);
            if (at < 0) { at = keys.Count; keys.Add(key); shapesOf.Add(frets); }
            if (order.Count == 0 || order[^1] != at) order.Add(at);
        }
        var changes = new HashSet<(int, int)>();
        for (var k = 1; k < order.Count; k++) changes.Add((Math.Min(order[k - 1], order[k]), Math.Max(order[k - 1], order[k])));
        var fingers = ChordFingerings.Together(shapesOf, [.. changes.Select(c => (c.Item1, c.Item2, 1.0))]);
        return [.. found.Select(a => a.FromChart || a.Own ? a with { Own = false } : a with { Fingers = fingers[keys.IndexOf(string.Join(',', a.Frets))] })];
    }

    /// <summary>A run of notes from <paramref name="first"/> to before <paramref name="end"/>: is it an arpeggio?</summary>
    /// <paramref name="book"/>: the chord book's shapes per chord, as far as they were needed.
    private static void Consider(Note[] notes, int first, int end, int[] frets, int onsets, int singles, IReadOnlyList<int> tuning, bool useChart, List<HeldChord> found,
        Dictionary<ChordSymbol, IReadOnlyList<ChordFingering>> book)
    {
        var played = 0;
        foreach (var f in frets) if (f >= 0) played++;
        // Three strings or more, mostly one at a time (a chord strummed again and again is a chord), more than a
        // single pass over three strings.
        if (played < 3 || singles < Math.Max(2, (onsets + 1) / 2) || onsets < 4) return;
        var shape = new int[frets.Length];
        for (var s = 0; s < frets.Length; s++) shape[s] = frets[s] >= 0 ? frets[s] : -1;
        if (Name(shape, tuning, "") is not { } chord) return;
        // A chord the hand knows: its notes lie on a shape of the chord book's (an open chord, a barre shape, a power
        // chord), and are held with that shape's fingers. (Notes that merely make a chord together, a run of sixths
        // over an open string, are a line, not a held shape.)
        var known = Known(chord, shape, tuning, book) ?? Known(new ChordSymbol(chord.Root, chord.Quality), shape, tuning, book);
        if (known is null) return;
        var fingers = new int[shape.Length];
        var ownFingers = false;
        for (var s = 0; s < shape.Length; s++) fingers[s] = shape[s] > 0 ? known.Fingers[s] : -1;
        // The chart's own fingers where it gives one for every fretted string (a lesson's).
        if (useChart)
        {
            var own = new int[shape.Length];
            Array.Fill(own, -1);
            var all = true;
            for (var s = 0; s < shape.Length && all; s++)
            {
                if (shape[s] <= 0) continue;
                for (var k = first; k < end; k++)
                    if (notes[k].String == s && notes[k].Finger is >= 1 and <= 4) own[s] = notes[k].Finger;
                all = own[s] >= 1;
            }
            if (all) (fingers, ownFingers) = (own, true);
        }
        double start = notes[first].Time, stop = start;
        for (var k = first; k < end; k++) stop = Math.Max(stop, notes[k].Time + Math.Max(notes[k].Sustain, 0.1));
        found.Add(new HeldChord(start, stop, shape, fingers, chord, false) { Own = ownFingers });
    }

    /// <summary>The chord book's easiest shape of <paramref name="chord"/> that plays every note of <paramref name="shape"/> (null: none).</summary>
    private static ChordFingering? Known(ChordSymbol chord, int[] shape, IReadOnlyList<int> tuning, Dictionary<ChordSymbol, IReadOnlyList<ChordFingering>> book)
    {
        if (!book.TryGetValue(chord, out var shapes))
            book[chord] = shapes = ChordFingerings.For(chord, new Tuning("", Instrument.Guitar, [.. tuning]), 12);
        foreach (var known in shapes)
        {
            var all = true;
            for (var s = 0; s < shape.Length && all; s++) all = shape[s] < 0 || (s < known.Frets.Length && known.Frets[s] == shape[s]);
            if (all) return known;
        }
        return null;
    }

    /// <summary>What a shape sounds: the chart's name when it fits, else worked out from the frets.</summary>
    private static ChordSymbol? Name(int[] frets, IReadOnlyList<int> tuning, string written)
    {
        var pitches = new List<int>();
        for (var s = 0; s < frets.Length && s < tuning.Count; s++)
            if (frets[s] >= 0) pitches.Add(tuning[s] + frets[s]);
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pitches);
        return ChordSymbol.Parse(written) is { } chord && ChordNamer.Fits(chord, span) ? chord : ChordNamer.FromPitches(span);
    }
}
