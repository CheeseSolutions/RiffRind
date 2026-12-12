namespace RiffRind.Music.Guitar;

/// <summary>
/// One way to finger a chord: per string, lowest first, the fret (-1 not played, 0 open) and the finger (1–4 index
/// to pinky, -1 none). A finger on several strings is a barre. The same layout as a song's chord shape.
/// </summary>
public sealed record ChordFingering(int[] Frets, int[] Fingers)
{
    /// <summary>The lowest fret a finger is on (0: only open strings).</summary>
    public int Position
    {
        get
        {
            var lowest = int.MaxValue;
            foreach (var f in Frets)
                if (f > 0) lowest = Math.Min(lowest, f);
            return lowest == int.MaxValue ? 0 : lowest;
        }
    }

    /// <summary>"x32010"; frets above 9 in brackets.</summary>
    public override string ToString() => string.Concat(Frets.Select(f => f < 0 ? "x" : f > 9 ? $"({f})" : f.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    public bool Equals(ChordFingering? other) => other is not null && Frets.AsSpan().SequenceEqual(other.Frets) && Fingers.AsSpan().SequenceEqual(other.Fingers);
    public override int GetHashCode() => Frets.Length == 0 ? 0 : HashCode.Combine(Frets.Length, Frets[0], Frets[^1]);
}

/// <summary>
/// Works out how a chord is fingered in a tuning (instruments are data: any string count, any tuning), instead of
/// looking shapes up in a table: every shape within four frets (plus open strings) that sounds exactly the chord's
/// notes with the bass lowest and that four fingers can hold, cheapest first. Cheap is what a chord book shows:
/// near the nut, all strings ringing, few fingers, no stretch. In standard tuning the first answers are the
/// well-known open and barre shapes. Allocates; call it when the chord changes, not per frame.
/// </summary>
public static class ChordFingerings
{
    private const int HighestPosition = 12;

    /// <summary>What a fret of span costs low on a guitar's neck, as a length (millimetres): a shape's span is
    /// counted in these, so four frets weigh less where they are closer together.</summary>
    private const double SpanUnit = 33;
    /// <summary>What a shape costs for its most stretched pair of fingers at their limit (<see cref="HandReach.Strain"/> 1). [EST]</summary>
    private const double Stretched = 1.5;
    /// <summary>The ring and the little finger, which move least freely apart: this many strings between them are no
    /// effort, each string further costs this much (the ring finger on the lowest string with the little finger on
    /// the highest splays the hand, whatever the frets). [EST]</summary>
    private const int SplayFree = 3;
    private const double Splayed = 0.5;
    /// <summary>A chord's fingers reach this much further than a pair does in passing (<see cref="HandReach.Fits"/>'s
    /// slack): a shape is set and held, and the barre chords with the middle finger two frets from the index near
    /// the nut (B♭ as x13331, B as x24442) are a millimetre or five past the pair's table. [EST]</summary>
    private const double HeldSlack = 1.1;

    /// <summary>
    /// Up to <paramref name="count"/> fingerings, the easiest first, the others at other places on the neck.
    /// <paramref name="reach"/>: the hand and the neck they are for (a medium hand on the tuning's instrument unless
    /// said): what the fingering plan of a song counts with too, so a lesson's chord is held as a song's is.
    /// </summary>
    public static IReadOnlyList<ChordFingering> For(ChordSymbol chord, Tuning tuning, int count = 3, HandReach? reach = null)
    {
        reach ??= HandReach.Of(tuning.Instrument);
        var n = tuning.StringCount;
        if (n == 0 || count <= 0) return [];
        var found = new List<(double Cost, ChordFingering Fingering)>();
        var frets = new int[n];
        var fingers = new int[n];
        for (var position = 1; position <= HighestPosition; position++) Search(chord, tuning, reach, position, 0, frets, fingers, found);
        found.Sort((a, b) => a.Cost.CompareTo(b.Cost));

        var result = new List<ChordFingering>(count);
        foreach (var (cost, fingering) in found)
        {
            if (result.Count == count || cost > found[0].Cost + 9) break;
            var apart = true;
            foreach (var taken in result) apart &= Math.Abs(taken.Position - fingering.Position) >= 2;
            if (apart) result.Add(fingering);
        }
        return result;
    }

    private static void Search(ChordSymbol chord, Tuning tuning, HandReach reach, int position, int s, int[] frets, int[] fingers, List<(double, ChordFingering)> found)
    {
        if (s == frets.Length)
        {
            if (Cost(chord, tuning, reach, position, frets, fingers) is { } cost) found.Add((cost, new ChordFingering([.. frets], [.. fingers])));
            return;
        }
        frets[s] = -1;
        Search(chord, tuning, reach, position, s + 1, frets, fingers, found);
        var open = tuning.Strings[s];
        if (chord.Has(open))
        {
            frets[s] = 0;
            Search(chord, tuning, reach, position, s + 1, frets, fingers, found);
        }
        for (var f = position; f < position + FretHand.Frets; f++)
        {
            if (!chord.Has(open + f)) continue;
            frets[s] = f;
            Search(chord, tuning, reach, position, s + 1, frets, fingers, found);
        }
    }

    /// <summary>What the shape costs to play, or null when it isn't the chord or can't be held. Fills <paramref name="fingers"/>.</summary>
    private static double? Cost(ChordSymbol chord, Tuning tuning, HandReach reach, int position, int[] frets, int[] fingers)
    {
        var n = frets.Length;
        int first = -1, last = -1, played = 0, fretted = 0, opens = 0, lowest = int.MaxValue, highest = 0;
        for (var s = 0; s < n; s++)
        {
            if (frets[s] < 0) continue;
            if (first < 0) first = s;
            last = s;
            played++;
            if (frets[s] == 0) { opens++; continue; }
            fretted++;
            lowest = Math.Min(lowest, frets[s]);
            highest = Math.Max(highest, frets[s]);
        }
        // Each shape once: at the position of its lowest finger (open strings only: at the first).
        if (fretted == 0 ? position != 1 : lowest != position) return null;
        // A muted string between sounding ones is for players who know what they are doing.
        if (played < 2 || last - first + 1 != played) return null;
        // The bass is the lowest note; a string below it at the same pitch or higher can't be.
        var bass = tuning.Strings[first] + frets[first];
        if ((bass - chord.Bass) % 12 != 0) return null;
        for (var s = first + 1; s <= last; s++)
            if (tuning.Strings[s] + frets[s] < bass) return null;
        // Every note of the chord sounds; of four, the fifth may be left out (C7 as x32310), of six the notes a player
        // leaves out too (the 9 and 11 of a 13, the 3 and 9 of an 11); each costs a little.
        var leftOut = 0;
        foreach (var tone in chord.Quality.Tones)
        {
            var sounds = false;
            for (var s = first; s <= last && !sounds; s++) sounds = (tuning.Strings[s] + frets[s] - chord.Root - tone) % 12 == 0;
            if (sounds) continue;
            if (!MayLeaveOut(chord.Quality, tone)) return null;
            leftOut++;
        }
        var power = chord.Quality.Tones.Length == 2;
        if (power && played > 3) return null; // root, fifth, octave: more strings is another sound
        if (!Finger(frets, fingers, out var used, out var barre)) return null;
        // The hand has to reach it: every pair of fingers no further apart than that pair stretches, on this neck.
        var (strain, splay) = (0.0, 0);
        for (var s = first; s <= last; s++)
        {
            for (var t = s + 1; t <= last; t++)
            {
                if (frets[s] <= 0 || frets[t] <= 0 || fingers[s] == fingers[t]) continue;
                if (!reach.Fits(frets[s], fingers[s], frets[t], fingers[t], HeldSlack)) return null;
                strain = Math.Max(strain, reach.Strain(frets[s], fingers[s], frets[t], fingers[t]));
                if (Math.Min(fingers[s], fingers[t]) == 3) splay = Math.Max(splay, t - s - SplayFree);
            }
        }

        double cost = Math.Max(0, lowest == int.MaxValue ? 0 : lowest - 1);
        cost += 2.0 * first;
        cost += power ? 1.0 * (Math.Min(3, n) - played) : 4.0 * (n - 1 - last);
        if (fretted > 0) cost += 0.7 * reach.Apart(lowest, highest) / SpanUnit + Stretched * strain + Splayed * splay;
        cost += 0.3 * used + (barre ? 1.5 : 0);
        cost += 1.0 * leftOut;
        // Open strings ring against notes further up the neck: possible, seldom meant.
        if (highest > 3) cost += 2.0 * opens;
        return cost;
    }

    /// <summary>Whether a fingering may leave out the note <paramref name="tone"/> half steps above the root of <paramref name="quality"/>.</summary>
    public static bool MayLeaveOut(ChordQuality quality, int tone) =>
        (tone == 7 && quality.Tones.Length >= 4)
        || (quality.Tones.Length >= 6 && (Array.IndexOf(quality.Tones, 9) >= 0 ? tone is 2 or 5 : tone is 4 or 2));

    /// <summary>
    /// Fingers for a shape given by its frets per string (lowest string first; −1 not played, 0 open), as
    /// <see cref="For"/> fingers the shapes it finds: into <paramref name="fingers"/> (1–4, −1 none). False when four
    /// fingers can't hold it.
    /// </summary>
    public static bool Assign(int[] frets, int[] fingers) => Finger(frets, fingers, out _, out _);

    /// <summary>
    /// Fingers for the fretted notes: lower frets get lower fingers, on one fret the lower string does. The index
    /// finger lies across (a barre) when there are more notes than fingers, or when the lowest fret is held on
    /// neighbouring strings under higher notes. False when four fingers can't hold it.
    /// </summary>
    private static bool Finger(int[] frets, int[] fingers, out int used, out bool barre)
    {
        var n = frets.Length;
        Array.Fill(fingers, -1);
        used = 0;
        barre = false;
        int fretted = 0, lowest = int.MaxValue;
        foreach (var f in frets)
        {
            if (f <= 0) continue;
            fretted++;
            lowest = Math.Min(lowest, f);
        }
        if (fretted == 0) return true;

        int atLowest = 0, barreFrom = -1, barreTo = -1;
        for (var s = 0; s < n; s++)
        {
            if (frets[s] != lowest) continue;
            atLowest++;
            if (barreFrom < 0) barreFrom = s;
            barreTo = s;
        }
        var neighbours = atLowest >= 2 && barreTo - barreFrom + 1 == atLowest;
        var possible = atLowest >= 2;
        // Under a barre no string rings open (the barre is the lowest fret: nothing else sounds lower).
        for (var s = barreFrom; s <= barreTo && possible; s++) possible = !FretHand.Stops(lowest, frets[s]);
        barre = possible && (fretted > 4 || (neighbours && fretted > atLowest));
        if (!barre && fretted > 4) return false;

        var next = 1;
        if (barre)
        {
            for (var s = 0; s < n; s++)
                if (frets[s] == lowest) fingers[s] = 1;
            next = 2;
        }
        // A finger per fret where there are enough (a power chord is 1-3-4), closer together where there aren't.
        var left = fretted - (barre ? atLowest : 0);
        if (left > 5 - next) return false;
        for (var fret = barre ? lowest + 1 : lowest; fret < lowest + FretHand.Frets; fret++)
        {
            for (var s = 0; s < n; s++)
            {
                if (frets[s] != fret) continue;
                next = Math.Min(Math.Max(next, 1 + fret - lowest), 5 - left);
                fingers[s] = next++;
                left--;
            }
        }

        used = next - 1;
        return true;
    }

    /// <summary>
    /// Every way four fingers can hold a shape (frets per string, lowest first; −1 not played, 0 open), the chord
    /// book's (<see cref="Assign"/>) first: fingers in fret order, on one fret the lower string's finger lower or the
    /// same one lying across (no string under it sounding lower), no wider than a finger per fret and one stretch.
    /// Each with what it costs beyond the book's: a little per note fingered otherwise, more for the little finger.
    /// </summary>
    public static IReadOnlyList<(int[] Fingers, double Cost)> Ways(int[] frets, HandReach? reach = null)
    {
        reach ??= HandReach.Guitar;
        var book = new int[frets.Length];
        var ways = new List<(int[], double)>();
        if (!Assign(frets, book)) return ways;
        ways.Add((book, 0));
        var notes = Enumerable.Range(0, frets.Length).Where(s => frets[s] > 0).ToArray();
        if (notes.Length is 0 or > 5) return ways;
        var assigned = new int[notes.Length];
        void Next(int k)
        {
            if (k == notes.Length)
            {
                var fingers = new int[frets.Length];
                Array.Fill(fingers, -1);
                for (var m = 0; m < notes.Length; m++) fingers[notes[m]] = assigned[m];
                if (fingers.AsSpan().SequenceEqual(book)) return;
                var cost = 0.0;
                for (var m = 0; m < notes.Length; m++)
                {
                    cost += (assigned[m] != book[notes[m]] ? 0.3 : 0) + (assigned[m] == 4 && book[notes[m]] != 4 ? 0.5 : 0);
                    // (A finger lying across strings the book doesn't lay: the index now and then, the others hardly.)
                    if (m > 0 && Array.IndexOf(assigned, assigned[m], 0, m) >= 0 && book[notes[m]] != book[notes[Array.IndexOf(assigned, assigned[m], 0, m)]])
                        cost += assigned[m] == 1 ? 1.5 : 3;
                }
                ways.Add((fingers, cost));
                return;
            }
            for (var finger = 1; finger <= 4; finger++)
            {
                var ok = true;
                for (var m = 0; m < k && ok; m++)
                {
                    int fa = frets[notes[m]], fb = frets[notes[k]], ga = assigned[m];
                    if (ga == finger)
                    {
                        // One finger on two strings: across one fret, nothing under it sounding lower (nor, as the
                        // book wouldn't, anything fretted higher: other fingers reaching over it).
                        ok = fa == fb;
                        for (var on = notes[m] + 1; on < notes[k] && ok; on++) ok = !FretHand.Stops(fa, frets[on]) && frets[on] <= fa;
                        continue;
                    }
                    // In fret order, within reach; on one fret the lower string's finger is the lower.
                    ok = reach.Fits(fa, ga, fb, finger, HeldSlack) && !(fa == fb && finger < ga);
                }
                if (!ok) continue;
                assigned[k] = finger;
                Next(k + 1);
            }
        }
        Next(0);
        return ways;
    }

    /// <summary>
    /// Fingers the shapes of <paramref name="sequences"/> (frets per string, each sequence in the order it is played:
    /// a part's chords, an exercise) as one hand plays them (<see cref="Together"/>): every change from one shape to
    /// another counts once, either way, however often it is played. Returns the fingers per distinct shape, looked up
    /// by its frets (<see cref="ByFrets"/>).
    /// </summary>
    public static Dictionary<int[], int[]> Settle(IEnumerable<IEnumerable<int[]>> sequences, HandReach? reach = null)
    {
        var shapes = new List<int[]>();
        var index = new Dictionary<int[], int>(ByFrets);
        var changes = new List<(int From, int To, double Weight)>();
        var counted = new HashSet<(int, int)>();
        foreach (var sequence in sequences)
        {
            var last = -1;
            foreach (var frets in sequence)
            {
                if (!index.TryGetValue(frets, out var at))
                {
                    index[frets] = at = shapes.Count;
                    shapes.Add(frets);
                }
                if (last >= 0 && last != at && counted.Add((Math.Min(last, at), Math.Max(last, at)))) changes.Add((Math.Min(last, at), Math.Max(last, at), 1.0));
                last = at;
            }
        }
        var fingers = Together(shapes, changes, reach);
        var result = new Dictionary<int[], int[]>(ByFrets);
        for (var i = 0; i < shapes.Count; i++) result[shapes[i]] = fingers[i];
        return result;
    }

    /// <summary>Shapes (frets per string) compared by their frets.</summary>
    public static IEqualityComparer<int[]> ByFrets { get; } = new FretsComparer();

    private sealed class FretsComparer : IEqualityComparer<int[]>
    {
        public bool Equals(int[]? a, int[]? b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.AsSpan().SequenceEqual(b));

        public int GetHashCode(int[] frets)
        {
            var hash = new HashCode();
            foreach (var f in frets) hash.Add(f);
            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// Fingers several shapes (<paramref name="shapes"/>: frets per string each) as one hand plays them one after the
    /// other: <paramref name="changes"/> are which shape follows which and how often. Each shape takes one of its
    /// <see cref="Ways"/>, chosen so that the changes move as few fingers as possible (a finger on the same string and
    /// fret in both stays down, a pivot), against what a way costs beyond the chord book's: E to Em lifts the index
    /// (Em under the middle and ring finger), A to Am moves one finger (A under the middle, ring and little finger).
    /// Returns a finger per string for each shape (−1 none).
    /// </summary>
    public static int[][] Together(IReadOnlyList<int[]> shapes, IReadOnlyList<(int From, int To, double Weight)> changes, HandReach? reach = null)
    {
        var ways = shapes.Select(shape => Ways(shape, reach)).ToArray();
        var chosen = new int[shapes.Count];
        // Per string: a note kept under the same finger costs nothing, one under another finger or at another fret
        // a move, a note only one of the two has half of one (a finger put down or lifted).
        double Change(int a, int[] fa, int b, int[] fb)
        {
            var cost = 0.0;
            for (var s = 0; s < Math.Max(fa.Length, fb.Length); s++)
            {
                bool inA = s < fa.Length && fa[s] >= 1, inB = s < fb.Length && fb[s] >= 1;
                if (inA && inB) cost += fa[s] == fb[s] && shapes[a][s] == shapes[b][s] ? 0 : 1;
                else if (inA || inB) cost += 0.5;
            }
            return cost;
        }
        for (var round = 0; round < 8; round++)
        {
            var moved = false;
            for (var i = 0; i < shapes.Count; i++)
            {
                if (ways[i].Count == 0) continue;
                var best = chosen[i];
                var bestCost = double.MaxValue;
                for (var w = 0; w < ways[i].Count; w++)
                {
                    var cost = ways[i][w].Cost;
                    foreach (var (from, to, weight) in changes)
                    {
                        if (from == to) continue;
                        if (from == i && ways[to].Count > 0) cost += weight * Change(i, ways[i][w].Fingers, to, ways[to][chosen[to]].Fingers);
                        else if (to == i && ways[from].Count > 0) cost += weight * Change(from, ways[from][chosen[from]].Fingers, i, ways[i][w].Fingers);
                    }
                    if (cost < bestCost - 1e-9) (bestCost, best) = (cost, w);
                }
                if (best != chosen[i]) (chosen[i], moved) = (best, true);
            }
            if (!moved) break;
        }
        return [.. shapes.Select((shape, i) => ways[i].Count > 0 ? ways[i][chosen[i]].Fingers : [.. shape.Select(_ => -1)])];
    }
}
