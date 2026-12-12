namespace RiffRind.Music.Guitar;

/// <summary>A note of a scale shape: where it is played and how far above the scale's root it is (0–11).</summary>
public readonly record struct ShapeNote(int String, int Fret, int Interval);

/// <summary>
/// One of a scale's five shapes in a position on the neck (docs/learn.md T5.4, T5.8, T5.9): a pentatonic "box" (two
/// notes on each string) or, for a seven-note scale, its CAGED shape (the box plus the two other notes, two or three a
/// string). <see cref="Index"/>: 0 is the shape starting on the root on the lowest string, then up the neck.
/// </summary>
public sealed record ScaleShape(int Index, IReadOnlyList<ShapeNote> Notes)
{
    public int LowFret => Notes.Min(n => n.Fret);
    public int HighFret => Notes.Max(n => n.Fret);

    /// <summary>
    /// The CAGED letter of a major scale shape (E, D, C, A, G from the root on the lowest string up), on a standard six-string
    /// guitar where the letters mean something; null otherwise.
    /// </summary>
    public string? Caged(int[] tuning, int majorOffset = 0) =>
        ScaleShapes.IsStandardSix(tuning) ? "EDCAG"[(Index + majorOffset) % 5].ToString() : null;
}

/// <summary>Works out a scale's five shapes for any tuning, as <see cref="ChordFingerings"/> works out chord shapes.</summary>
public static class ScaleShapes
{
    /// <summary>Whether the strings are tuned in standard's intervals (fourths with a third between the 3rd and 2nd strings).</summary>
    public static bool IsStandardSix(int[] tuning) =>
        tuning.Length == 6 && tuning.Zip(tuning.Skip(1), (a, b) => b - a).SequenceEqual([5, 5, 5, 4, 5]);

    /// <summary>
    /// The pentatonic inside a scale: the five notes a box is made of (minor pentatonic in a minor scale, the blues
    /// scale included, major pentatonic otherwise); a five-note scale is its own.
    /// </summary>
    public static int[] PentatonicOf(IReadOnlyList<int> intervals)
    {
        if (intervals.Count == 5) return [.. intervals];
        var penta = Scale.SoundsMinor(intervals) ? Scale.MinorPentatonic.Intervals : Scale.MajorPentatonic.Intervals;
        if (penta.All(intervals.Contains)) return [.. penta];
        // A scale that holds neither pentatonic (locrian's ♭5, harmonic minor's 7, phrygian dominant's ♭2): its own five
        // notes nearest to a pentatonic's places, root, third, fourth, fifth, seventh.
        int[][] places = [[0], [3, 4, 2, 1], [5, 6, 4], [7, 6, 8], [10, 11, 9, 8]];
        var own = new List<int>();
        foreach (var place in places)
            if (place.FirstOrDefault(i => intervals.Contains(i) && !own.Contains(i), -1) is var i and >= 0) own.Add(i);
        return [.. own.Order()];
    }

    /// <summary>
    /// The five shapes of the scale <paramref name="intervals"/> on <paramref name="root"/> (a pitch class) for
    /// <paramref name="tuning"/>, up the neck from the root's first place on the lowest string. A five- or six-note
    /// scale gets two (the blues scale's blue note: three) notes a string; a seven-note scale its CAGED shapes.
    /// </summary>
    public static IReadOnlyList<ScaleShape> For(int[] tuning, int root, IReadOnlyList<int> intervals)
    {
        var penta = PentatonicOf(intervals);
        var extra = intervals.Where(i => Array.IndexOf(penta, i) < 0).ToArray();
        var rootFret = ((root - tuning[0]) % 12 + 12) % 12;
        var shapes = new List<ScaleShape>();
        for (var k = 0; k < penta.Length; k++)
        {
            var notes = Box(tuning, tuning[0] + rootFret + penta[k], root, penta);
            if (extra.Length > 0) notes = Fill(tuning, notes, root, extra);
            shapes.Add(new ScaleShape(k, notes));
        }
        return shapes;
    }

    private static int Interval(int pitch, int root) => ((pitch - root) % 12 + 12) % 12;

    /// <summary>Two notes a string, starting at <paramref name="start"/> on the lowest string, each string carrying on above the last.</summary>
    private static List<ShapeNote> Box(int[] tuning, int start, int root, int[] penta)
    {
        // The scale's pitches upward from start.
        IEnumerable<int> Upward(int from)
        {
            for (var p = from; ; p++)
                if (Array.IndexOf(penta, Interval(p, root)) >= 0) yield return p;
        }
        var notes = new List<ShapeNote>();
        using var pitches = Upward(start).GetEnumerator();
        var lift = 0;
        for (var s = 0; s < tuning.Length; s++)
        {
            for (var k = 0; k < 2; k++)
            {
                pitches.MoveNext();
                var p = pitches.Current;
                notes.Add(new ShapeNote(s, p - tuning[s], Interval(p, root)));
            }
        }
        // A string tuned far down (a drop tuning's low string) can put a note below the nut: move the box up an octave.
        if (notes.Min(n => n.Fret) < 0) lift = 12;
        return lift == 0 ? notes : [.. notes.Select(n => n with { Fret = n.Fret + lift })];
    }

    /// <summary>
    /// Adds a seven-note scale's other notes to a box: each between the box's lowest and highest pitch, on the string
    /// that keeps it inside (or nearest) the box's frets, a string that has only two notes first.
    /// </summary>
    private static List<ShapeNote> Fill(int[] tuning, List<ShapeNote> box, int root, int[] extra)
    {
        var lo = box.Min(n => n.Fret);
        var hi = box.Max(n => n.Fret);
        var low = box.Min(n => tuning[n.String] + n.Fret);
        var high = box.Max(n => tuning[n.String] + n.Fret);
        var notes = new List<ShapeNote>(box);
        for (var p = low; p <= high; p++)
        {
            if (Array.IndexOf(extra, Interval(p, root)) < 0) continue;
            ShapeNote? best = null;
            var bestCost = double.MaxValue;
            for (var s = 0; s < tuning.Length; s++)
            {
                var f = p - tuning[s];
                if (f < 0 || f < lo - 1 || f > hi + 1) continue;
                // On this string, the note must lie between the string's own notes and the next string's (pitch order).
                var own = notes.Where(n => n.String == s).Select(n => tuning[s] + n.Fret).ToArray();
                var next = notes.Where(n => n.String == s + 1).Select(n => tuning[s + 1] + n.Fret).DefaultIfEmpty(int.MaxValue).Min();
                var prev = notes.Where(n => n.String == s - 1).Select(n => tuning[s - 1] + n.Fret).DefaultIfEmpty(int.MinValue).Max();
                if (own.Length == 0 || p >= next || p <= prev) continue;
                var cost = (f < lo ? lo - f : f > hi ? f - hi : 0) * 2 + (own.Length >= 3 ? 3 : 0) + s * 0.01;
                if (cost < bestCost) { bestCost = cost; best = new ShapeNote(s, f, Interval(p, root)); }
            }
            if (best is { } b) notes.Add(b);
        }
        return [.. notes.OrderBy(n => n.String).ThenBy(n => n.Fret)];
    }

    /// <summary>Every place on the neck (frets 0 to <paramref name="frets"/>) where the scale has a note.</summary>
    public static IReadOnlyList<ShapeNote> Everywhere(int[] tuning, int root, IReadOnlyList<int> intervals, int frets = 15)
    {
        var notes = new List<ShapeNote>();
        for (var s = 0; s < tuning.Length; s++)
        {
            for (var f = 0; f <= frets; f++)
                if (intervals.Contains(Interval(tuning[s] + f, root))) notes.Add(new ShapeNote(s, f, Interval(tuning[s] + f, root)));
        }

        return notes;
    }

    /// <summary>
    /// A seven-note scale's three-notes-per-string shape: from the scale's <paramref name="degree"/>-th note (0 the
    /// root) at the first fret from <paramref name="fromFret"/> on the lowest string, then the scale upward, three notes
    /// a string. Notes in pitch order.
    /// </summary>
    public static List<ShapeNote> ThreePerString(int[] tuning, int root, IReadOnlyList<int> scale, int degree, int fromFret)
    {
        int Interval(int p) => ((p - root) % 12 + 12) % 12;
        var p = tuning[0] + fromFret;
        while (Interval(p) != scale[degree]) p++;
        var notes = new List<ShapeNote>();
        for (var s = 0; s < tuning.Length; s++)
        {
            for (var k = 0; k < 3; k++)
            {
                notes.Add(new ShapeNote(s, p - tuning[s], Interval(p)));
                do p++; while (!scale.Contains(Interval(p)));
            }
        }
        // A string tuned far down (drop tunings) can put a note below the nut: up an octave.
        if (notes.Min(n => n.Fret) < 0) notes = [.. notes.Select(n => n with { Fret = n.Fret + 12 })];
        return notes;
    }

    /// <summary>
    /// The fretting finger of each note of a shape: per string, one finger per fret from the string's first note
    /// (three notes a string: 1-2-4 for whole-whole and half-whole, 1-3-4 for whole-half); open strings none.
    /// </summary>
    public static int FingerOf(IReadOnlyList<ShapeNote> shape, ShapeNote note)
    {
        if (note.Fret == 0) return -1;
        var frets = shape.Where(n => n.String == note.String).Select(n => n.Fret).Order().ToArray();
        if (frets[0] == 0) return Math.Clamp(note.Fret, 1, 4);
        var low = frets[0];
        if (frets.Length != 3) return Math.Clamp(note.Fret - low + 1, 1, 4);
        var span = frets[2] - low;
        if (note.Fret == low) return 1;
        if (note.Fret == frets[2]) return span >= 3 ? 4 : 3;
        return note.Fret - low == 1 ? 2 : span >= 4 ? 2 : 3;
    }

    private static readonly string[] DegreeNames = ["1", "♭2", "2", "♭3", "3", "4", "♭5", "5", "♭6", "6", "♭7", "7"];

    /// <summary>A note's degree as written over a scale: "1", "♭3", "5" (a ♯4 in lydian is written ♯4).</summary>
    public static string Degree(int interval, IReadOnlyList<int>? scale = null)
    {
        var i = (interval % 12 + 12) % 12;
        if (i == 6 && scale is not null && scale.Contains(6) && !scale.Contains(5)) return "♯4";
        return DegreeNames[i];
    }
}
