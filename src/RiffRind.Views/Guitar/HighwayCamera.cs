using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Songs;

namespace RiffRind.Views.Guitar;

/// <summary>
/// Which frets the highway shows, planned once for the whole chart (a path in chart time, so seeks, pauses, waiting
/// for a note and practice speeds need nothing of their own). The chart is cut into stretches whose notes stay in one
/// place on the neck; the picture frames such a stretch tightly and keeps still while it lasts, however often the
/// chords change inside it. Where the notes wander (the picture would stand still on a
/// stretch for less than <see cref="MinSteady"/> between moving there and moving on), neighbouring stretches are
/// merged and the picture pulls back to hold them all. A narrower picture inside a wider one is zoomed into only when
/// it would stand still there for <see cref="NarrowSteady"/>: a picture that breathes in and out is tiring to watch.
/// <para>
/// A move goes through what both pictures hold: the edges that open up move first, so the frets of the coming notes
/// are in the picture <see cref="Ready"/> seconds before the first of them reaches the strings; the edges that close
/// in move only once the old stretch's last note is over. No note is ever outside the picture while it is played,
/// and every edge moves one way only (no overshoot, no swinging back).
/// </para>
/// Positions are fret wires: 0 is the nut, fret n lies between n − 1 and n. Only <see cref="Update"/> with a new chart
/// allocates (the plan); a frame doesn't.
/// </summary>
internal sealed class HighwayCamera
{
    /// <summary>The fewest frets framed.</summary>
    public const float MinWidth = 4;
    /// <summary>Stretches are the same picture (merged without further ado) only up to this many frets.</summary>
    public const float MaxKept = 7;
    /// <summary>A stretch the picture would stand still on for less than this (seconds, between its moves) isn't worth the moves: it is merged into a neighbour.</summary>
    public const double MinSteady = 1.5;
    /// <summary>A narrower picture inside a neighbour's is zoomed into only when it would stand still there this long (seconds).</summary>
    public const double NarrowSteady = 3;
    /// <summary>Two stretches whose pictures together are at most this much wider (frets) than the wider one are the same picture.</summary>
    public const float Slack = 1;
    /// <summary>The frets of the next stretch are in the picture this long before its first note reaches the strings.</summary>
    public const double Ready = 0.6;
    /// <summary>How long a phase of a move takes: a base and a little more per fret an edge travels, up to a limit (seconds).</summary>
    private const double MoveBase = 0.55, MovePerFret = 0.04, MoveMax = 1.2, MoveMin = 0.3;

    /// <summary>A framed picture at a time: <see cref="Time"/>'s frame is (<see cref="Low"/>, <see cref="High"/>), eased edge by edge to the next key.</summary>
    internal readonly record struct Key(double Time, float Low, float High);

    private GuitarChart? _chart;
    private int _frets;
    private Key[] _keys = [];
    private float _low, _high;

    /// <summary>The frets shown now: the lower and upper fret wire, the middle and the span.</summary>
    public float Low => _low;
    public float High => _high;
    public float Center => (_low + _high) / 2;
    public float Width => _high - _low;
    /// <summary>The planned path (for tests).</summary>
    internal ReadOnlySpan<Key> Keys => _keys;

    /// <summary>Every frame: <paramref name="time"/> is the chart time drawn.</summary>
    public void Update(GuitarChart chart, double time, int frets = Neck.DefaultFrets)
    {
        if (!ReferenceEquals(chart, _chart) || frets != _frets)
        {
            _chart = chart;
            _frets = frets;
            _keys = Plan(chart, frets);
        }
        (_low, _high) = At(_keys, time);
    }

    /// <summary>The frame at <paramref name="time"/> on a planned path.</summary>
    internal static (float Low, float High) At(ReadOnlySpan<Key> keys, double time)
    {
        if (keys.Length == 0) return (0, MinWidth);
        if (time <= keys[0].Time) return (keys[0].Low, keys[0].High);
        if (time >= keys[^1].Time) return (keys[^1].Low, keys[^1].High);
        int lo = 0, hi = keys.Length - 1; // keys[lo].Time < time <= keys[hi].Time
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (keys[mid].Time < time) lo = mid; else hi = mid;
        }
        var a = keys[lo];
        var b = keys[hi];
        var u = (float)Easing.Smoother((time - a.Time) / (b.Time - a.Time));
        return (a.Low + (b.Low - a.Low) * u, a.High + (b.High - a.High) * u);
    }

    // ---------------- the plan ----------------

    /// <summary>A stretch of the chart: its notes' first time and last end, and the frets they need.</summary>
    internal struct Stretch
    {
        public double Start, End;
        public float Low, High;
        public float Width => High - Low;
    }

    internal static Key[] Plan(GuitarChart chart, int frets = Neck.DefaultFrets)
    {
        var stretches = Stretches(chart);
        if (stretches.Count == 0) return [new Key(0, 0, MinWidth)];
        Merge(stretches);
        var neck = Neck.Frets(chart, frets);
        for (var i = 0; i < stretches.Count; i++) stretches[i] = Padded(stretches[i], neck);

        var keys = new List<Key>(stretches.Count * 4);
        var first = stretches[0];
        keys.Add(new Key(first.Start - Ready, first.Low, first.High));
        for (var i = 1; i < stretches.Count; i++)
        {
            var a = stretches[i - 1];
            var b = stretches[i];
            float uLow = Math.Min(a.Low, b.Low), uHigh = Math.Max(a.High, b.High);
            // Opening: the edges that move out, done by Ready before the stretch's first note; it starts no earlier
            // than the picture got here.
            var open = Duration(Math.Max(a.Low - uLow, uHigh - a.High));
            var openEnd = Math.Max(b.Start - Ready, keys[^1].Time + MoveMin);
            var openStart = Math.Max(keys[^1].Time, openEnd - open);
            // Closing: the edges that move in, once the old stretch's notes are over (and not before the opening is done).
            var close = Duration(Math.Max(b.Low - uLow, uHigh - b.High));
            var closeStart = Math.Max(openEnd, a.End);
            var opens = uLow < a.Low || uHigh > a.High;
            var closes = uLow < b.Low || uHigh > b.High;
            if (opens)
            {
                keys.Add(new Key(openStart, a.Low, a.High));
                keys.Add(new Key(openEnd, uLow, uHigh));
            }
            if (closes)
            {
                keys.Add(new Key(closeStart, uLow, uHigh));
                keys.Add(new Key(closeStart + close, b.Low, b.High));
            }
        }
        return [.. keys];
    }

    private static double Duration(float frets) => Math.Clamp(MoveBase + MovePerFret * frets, MoveMin, MoveMax);

    /// <summary>
    /// Every note as a stretch of its own, in time order (<see cref="Merge"/> makes passages of them). A note needs
    /// its fret and where it slides to, and the hand position at it, since open strings and chord frames are drawn
    /// across that.
    /// </summary>
    internal static List<Stretch> Stretches(GuitarChart chart)
    {
        var list = new List<Stretch>();
        foreach (ref readonly var note in chart.Notes.AsSpan())
        {
            if (Needs(chart, note, out var low, out var high))
                list.Add(new Stretch { Start = note.Time, End = note.Time + note.Sustain, Low = low, High = high });
        }

        return list;
    }

    /// <summary>The frets one note needs; false when it needs none (an open string without a hand position).</summary>
    private static bool Needs(GuitarChart chart, in RiffRind.Songs.Guitar.GuitarNote note, out float low, out float high)
    {
        low = float.MaxValue;
        high = float.MinValue;
        if (note.Fret > 0)
        {
            low = note.Fret - 1;
            high = note.Fret;
            var slide = note.SlideTarget;
            if (slide > 0)
            {
                low = Math.Min(low, slide - 1);
                high = Math.Max(high, slide);
            }
        }
        if (chart.HandAt(note.Time) is { } hand)
        {
            low = Math.Min(low, hand.Fret - 1);
            // Open strings are drawn across at least Neck.OpenWidth frets of the hand.
            high = Math.Max(high, hand.Fret - 1 + Math.Max(note.Fret == 0 ? Neck.OpenWidth : 1, hand.Width));
        }
        return low <= high;
    }

    /// <summary>
    /// Merges stretches until every one is worth its moves: nearly the same picture as a neighbour (within
    /// <see cref="Slack"/>, up to <see cref="MaxKept"/>), too short a stand (<see cref="MinSteady"/>), or a short zoom
    /// into a neighbour's picture (<see cref="NarrowSteady"/>). The worst offender goes first, into the neighbour
    /// where it costs the least (<see cref="Cost"/>).
    /// </summary>
    internal static void Merge(List<Stretch> s)
    {
        SamePictures(s, 0);
        while (s.Count > 1)
        {
            var worst = -1;
            var worstRatio = 1.0;
            for (var i = 0; i < s.Count; i++)
            {
                var needed = (i > 0 && Inside(s[i], s[i - 1])) || (i + 1 < s.Count && Inside(s[i], s[i + 1])) ? NarrowSteady : MinSteady;
                var ratio = Steady(s, i) / needed;
                if (ratio < worstRatio)
                {
                    worstRatio = ratio;
                    worst = i;
                }
            }
            if (worst < 0) break;
            var into = worst == 0 ? 1 : worst == s.Count - 1 ? worst - 1
                : Cost(s, worst, worst - 1) <= Cost(s, worst, worst + 1) ? worst - 1 : worst + 1;
            var (first, second) = into < worst ? (into, worst) : (worst, into);
            s[first] = Union(s[first], s[second]);
            s.RemoveAt(second);
            // A merge can make a stretch the same picture as the next one.
            SamePictures(s, Math.Max(0, first - 1));
        }
    }

    /// <summary>Merges neighbours from <paramref name="from"/> on that are the same picture: together hardly wider than either alone.</summary>
    private static void SamePictures(List<Stretch> s, int from)
    {
        for (var i = from; i + 1 < s.Count;)
        {
            var union = Union(s[i], s[i + 1]);
            if (union.Width <= Math.Max(MaxKept, Math.Max(s[i].Width, s[i + 1].Width)) && union.Width <= Math.Min(s[i].Width, s[i + 1].Width) + Slack)
            {
                s[i] = union;
                s.RemoveAt(i + 1);
                if (i > from) i--;
            }
            else
            {
                i++;
            }
        }
    }

    /// <summary>How long stretch <paramref name="i"/> is in the picture: up to the next one's first note, the last one a while after its notes.</summary>
    private static double Held(List<Stretch> s, int i) => i + 1 < s.Count ? s[i + 1].Start - s[i].Start : s[i].End - s[i].Start + MinSteady;

    /// <summary>
    /// How long the picture would stand still on stretch <paramref name="i"/>, as <see cref="Plan"/> moves it: from
    /// closing in on it (after the previous stretch's notes) to opening up for the next one (<see cref="Ready"/>
    /// before its first note). The first stretch is in the picture from the song's start, the last to its end.
    /// </summary>
    private static double Steady(List<Stretch> s, int i)
    {
        var arrive = s[i].Start - NarrowSteady;
        if (i > 0)
        {
            var union = Union(s[i - 1], s[i]);
            arrive = Math.Max(s[i].Start - Ready, s[i - 1].End) + Travel(union, s[i]);
        }
        var leave = s[i].End + MinSteady;
        if (i + 1 < s.Count)
        {
            var union = Union(s[i], s[i + 1]);
            leave = s[i + 1].Start - Ready - Travel(union, s[i]);
        }
        return leave - arrive;
    }

    /// <summary>How long it takes the picture's edges to move between <paramref name="s"/> and a wider <paramref name="union"/> (0 when they don't).</summary>
    private static double Travel(Stretch union, Stretch s)
    {
        var frets = Math.Max(s.Low - union.Low, union.High - s.High);
        return frets > 0 ? Duration(frets) : 0;
    }

    /// <summary>
    /// What merging stretch <paramref name="i"/> into <paramref name="n"/> costs: the frets each of them is shown
    /// wider than it needs, times how long. A short wander goes with its short neighbours, not into a long, steady
    /// passage, which would be shown wide all along.
    /// </summary>
    private static double Cost(List<Stretch> s, int i, int n)
    {
        var union = Union(s[i], s[n]).Width;
        return (union - s[i].Width) * Held(s, i) + (union - s[n].Width) * Held(s, n);
    }

    /// <summary>Whether <paramref name="s"/>'s picture lies within <paramref name="other"/>'s (give or take <see cref="Slack"/>).</summary>
    private static bool Inside(Stretch s, Stretch o) => s.Low >= o.Low - Slack && s.High <= o.High + Slack && s.Width < o.Width;

    private static Stretch Union(Stretch a, Stretch b) => new()
    {
        Start = Math.Min(a.Start, b.Start),
        End = Math.Max(a.End, b.End),
        Low = Math.Min(a.Low, b.Low),
        High = Math.Max(a.High, b.High),
    };

    /// <summary>At least <see cref="MinWidth"/> frets around what is needed, on the neck.</summary>
    private static Stretch Padded(Stretch s, int neck)
    {
        var missing = MinWidth - s.Width;
        if (missing > 0)
        {
            s.Low -= missing / 2;
            s.High += missing / 2;
        }
        if (s.Low < 0) (s.Low, s.High) = (0, s.High - s.Low);
        if (s.High > neck) (s.Low, s.High) = (Math.Max(0, s.Low - (s.High - neck)), neck);
        return s;
    }
}
