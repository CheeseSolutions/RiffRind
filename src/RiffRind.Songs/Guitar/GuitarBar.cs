namespace RiffRind.Songs.Guitar;

/// <summary>What a use of the bar does, read from its curve (never from a file's own word for it: Guitar Pro 4's
/// type byte often contradicts its points).</summary>
public enum BarShape : byte
{
    /// <summary>Down and back.</summary>
    Dip,
    /// <summary>Down, and back only after a while (<see cref="GuitarBar.DipLongest"/>, or at the next pick).</summary>
    Dive,
    /// <summary>Pulled up (and back).</summary>
    Pull,
    /// <summary>Down before the note is struck, then released.</summary>
    Predive,
    /// <summary>Shaken: the pitch swings more than twice.</summary>
    Vibrato,
}

/// <summary>
/// One use of the bar: from where it leaves rest to where it is back (points <see cref="First"/> to <see cref="Last"/>
/// of <see cref="GuitarBar.Points"/>, both at 0).
/// </summary>
public readonly record struct BarUse(double Start, double End, int First, int Last, double Lowest, double Highest, BarShape Shape)
{
    /// <summary>The deepest it goes either way, semitones (negative: down).</summary>
    public double Depth => -Lowest >= Highest ? Lowest : Highest;
}

/// <summary>
/// A guitar's tremolo bar (whammy bar) over a part: how far it moves every ringing string's pitch, semitones (negative
/// down, positive pulled up). The bar moves the bridge, so it is the part's, not a note's: whatever rings, open
/// strings too, follows it. The one model of the bar: what is drawn, heard, judged and played by the ghost hand reads
/// <see cref="At"/>. Empty for parts whose source has no bar (Rocksmith has none).
/// <para>
/// The written curves (a Guitar Pro beat's each) are joined once, when the bar is made: it is at rest (0) between
/// them. A curve that starts where the last one ended goes on from it, or snaps over <see cref="Snap"/> when the
/// value jumps there (a held dive and a beat that starts again from rest: the bar let go at the next pick). One that
/// ends away from rest comes back over <see cref="Return"/> (or by the next curve). One that starts away from rest
/// (a pre-dive: the bar is down when the note is struck) is pushed there over <see cref="Set"/> before.
/// </para>
/// </summary>
public sealed class GuitarBar
{
    /// <summary>A jump in the written curve is played over this, seconds (the bar let go springs back; pushed, it takes as long).</summary>
    public const double Snap = 0.04;
    /// <summary>A pre-dive is pushed this long before its note, seconds.</summary>
    public const double Set = 0.12;
    /// <summary>A curve that ends away from rest comes back over this, seconds.</summary>
    public const double Return = 0.1;
    /// <summary>Below this the bar is at rest, semitones.</summary>
    public const double Rest = 0.02;

    public static readonly GuitarBar None = new([], []);

    /// <summary>The tidied curve, in time order: absolute song seconds, semitones.</summary>
    public BendPoint[] Points { get; }
    /// <summary>Every use, in time order.</summary>
    public BarUse[] Uses { get; }
    public bool Any => Uses.Length > 0;

    /// <param name="curves">The written curves (each in time order, at song seconds), in any order.</param>
    public GuitarBar(IEnumerable<BendPoint[]> curves)
    {
        (Points, var marks) = Join([.. curves.Where(c => c.Length > 0).OrderBy(c => c[0].Time)]);
        Uses = UsesOf(Points, marks);
    }

    private GuitarBar(BendPoint[] points, BarUse[] uses) => (Points, Uses) = (points, uses);

    /// <summary>The bar's pitch offset at <paramref name="time"/>, semitones: eased between the points (a bridge
    /// settles, it doesn't move in straight lines), 0 outside the curve.</summary>
    public double At(double time) => Points.Length == 0 || time <= Points[0].Time || time >= Points[^1].Time ? 0 : Along(Points, time);

    /// <summary>
    /// A stretch of the bar's curve (<see cref="Points"/>, or <see cref="Over"/>'s copy of it) at
    /// <paramref name="time"/>: eased between its points, held at its ends. The one way the bar goes from point to point.
    /// </summary>
    public static double Along(BendPoint[] points, double time)
    {
        if (points.Length == 0) return 0;
        if (time <= points[0].Time) return points[0].Semitones;
        if (time >= points[^1].Time) return points[^1].Semitones;
        int lo = 1, hi = points.Length;
        while (lo < hi) { var mid = (lo + hi) / 2; if (points[mid].Time <= time) lo = mid + 1; else hi = mid; }
        var (a, b) = (points[lo - 1], points[lo]);
        return a.Semitones + (b.Semitones - a.Semitones) * Easing.Smooth((time - a.Time) / Math.Max(1e-6, b.Time - a.Time));
    }

    /// <summary>The lowest and highest the bar is over [<paramref name="from"/>, <paramref name="to"/>], semitones
    /// (0 counts: the bar is at rest somewhere unless it is held through).</summary>
    public (double Low, double High) Range(double from, double to)
    {
        double low = Math.Min(0, At(from)), high = Math.Max(0, At(from));
        var end = At(to);
        (low, high) = (Math.Min(low, end), Math.Max(high, end));
        if (Points.Length == 0) return (low, high);
        for (var i = After(from); i < Points.Length && Points[i].Time < to; i++)
            (low, high) = (Math.Min(low, Points[i].Semitones), Math.Max(high, Points[i].Semitones));
        return (low, high);
    }

    /// <summary>The curve over [<paramref name="from"/>, <paramref name="to"/>]: its value at both ends and the points
    /// between; null when the bar rests throughout.</summary>
    public BendPoint[]? Over(double from, double to)
    {
        if (!Any || to <= from) return null;
        var (low, high) = Range(from, to);
        if (high - low < Rest) return null;
        var list = new List<BendPoint> { new(from, At(from)) };
        for (var i = After(from); i < Points.Length && Points[i].Time < to; i++) list.Add(Points[i]);
        list.Add(new(to, At(to)));
        return [.. list];
    }

    /// <summary>The use under way at <paramref name="time"/>, or -1.</summary>
    public int UseAt(double time)
    {
        int lo = 0, hi = Uses.Length;
        while (lo < hi) { var mid = (lo + hi) / 2; if (Uses[mid].Start <= time) lo = mid + 1; else hi = mid; }
        return lo > 0 && time <= Uses[lo - 1].End ? lo - 1 : -1;
    }

    /// <summary>The bar with every time moved by <paramref name="time"/>.</summary>
    public GuitarBar Retimed(Func<double, double> time) => Any
        ? new([.. Points.Select(p => p with { Time = time(p.Time) })], [.. Uses.Select(u => u with { Start = time(u.Start), End = time(u.End) })])
        : this;

    /// <summary>The first point after <paramref name="time"/> (<see cref="Points"/>' length: none).</summary>
    private int After(double time)
    {
        int lo = 0, hi = Points.Length;
        while (lo < hi) { var mid = (lo + hi) / 2; if (Points[mid].Time <= time) lo = mid + 1; else hi = mid; }
        return lo;
    }

    /// <summary>What joining put a rest point in for: a pre-dive pushed from it, a written curve that ended away from rest.</summary>
    [Flags]
    private enum Mark : byte { None, Predive = 1, Returned = 2 }

    private static (BendPoint[], Mark[]) Join(BendPoint[][] curves)
    {
        var points = new List<(BendPoint P, Mark M)>();
        BendPoint Last() => points[^1].P;
        void Add(BendPoint p, Mark m = Mark.None)
        {
            // (Later points of a curve whose start was moved on by a snap come after it.)
            if (points.Count > 0 && p.Time <= Last().Time) p = p with { Time = Last().Time + 1e-3 };
            points.Add((p, m));
        }
        foreach (var written in curves)
        {
            var curve = Array.ConvertAll(written, p => Math.Abs(p.Semitones) < Rest ? p with { Semitones = 0 } : p);
            var first = curve[0];
            if (points.Count > 0 && first.Time - Last().Time < Snap)
            {
                // Where the last ended: on from it, or a snap when the value jumps (back to rest: the last let go).
                if (Math.Abs(first.Semitones - Last().Semitones) < Rest)
                {
                    curve = curve[1..];
                }
                else
                {
                    Add(first with { Time = Math.Max(first.Time, Last().Time) + Snap }, first.Semitones == 0 ? Mark.Returned : Mark.None);
                    curve = curve[1..];
                }
            }
            else
            {
                // Apart from the last: that one comes back to rest, by this one's start at the latest.
                var start = first.Time - (first.Semitones != 0 ? Set : 0);
                if (points.Count > 0 && Last().Semitones != 0)
                    Add(new(Math.Max(Last().Time + 1e-3, Math.Min(Last().Time + Return, start)), 0), Mark.Returned);
                if (first.Semitones != 0)
                {
                    if (points.Count == 0 || Last().Time < start) Add(new(start, 0));
                    points[^1] = (Last(), points[^1].M | Mark.Predive);
                }
            }
            foreach (var p in curve) Add(p);
        }
        if (points.Count > 0 && Last().Semitones != 0) Add(new(Last().Time + Return, 0), Mark.Returned);
        // Rest within rest says nothing: keep the rest points that border a use.
        var kept = points.Where((x, i) => !(x.P.Semitones == 0 && (i == 0 || points[i - 1].P.Semitones == 0)
            && (i + 1 == points.Count || points[i + 1].P.Semitones == 0))).ToArray();
        return ([.. kept.Select(x => x.P)], [.. kept.Select(x => x.M)]);
    }

    private static BarUse[] UsesOf(BendPoint[] points, Mark[] marks)
    {
        var uses = new List<BarUse>();
        for (var i = 0; i < points.Length; i++)
        {
            if (points[i].Semitones != 0) continue;
            var j = i + 1;
            while (j < points.Length && points[j].Semitones != 0) j++;
            if (j >= points.Length) break;
            if (j > i + 1) uses.Add(Use(points, i, j, marks[i].HasFlag(Mark.Predive), marks[j].HasFlag(Mark.Returned)));
            i = j - 1;
        }
        return [.. uses];
    }

    /// <summary>The longest a dip lasts, down and back (s); a longer use is a dive. [EST: a dip is a hiccup on the
    /// beat; Eruption's and Surfing's dips last 0.1-0.4 s, their dives 1-3 s.]</summary>
    public const double DipLongest = 1.0;

    private static BarUse Use(BendPoint[] points, int first, int last, bool predive, bool returned)
    {
        double low = 0, high = 0;
        var swings = 0;
        var direction = 0;
        for (var k = first + 1; k <= last; k++)
        {
            (low, high) = (Math.Min(low, points[k].Semitones), Math.Max(high, points[k].Semitones));
            var d = Math.Sign(points[k].Semitones - points[k - 1].Semitones);
            if (d != 0 && d != direction) { swings++; direction = d; }
        }
        var shape = swings > 3 ? BarShape.Vibrato
            : predive ? BarShape.Predive
            : high > -low ? BarShape.Pull
            : returned || points[last].Time - points[first].Time > DipLongest ? BarShape.Dive
            : BarShape.Dip;
        return new BarUse(points[first].Time, points[last].Time, first, last, low, high, shape);
    }
}
