using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>What kind of note a fingered note is, for saying where a plan agrees with a chart's own fingers.</summary>
public enum FingeredKind { Single, Chord, Bend, Legato }

/// <summary>
/// The measures of a fingering (docs/fingering.md): how often it has the chart's own fingers, by kind of note, and
/// what the research says a good fingering does whatever a chart says: it moves the hand seldom, and then with a
/// finger staying on its string or while nothing is held; its fingers travel little; a figure that comes again is
/// fingered as before; what a technique needs is there (a lower finger under a hammer-on, one finger through a slide).
/// Counts, so that reports of several parts add up (<see cref="Add"/>).
/// </summary>
public sealed record FingeringReport
{
    /// <summary>Fretted notes with a finger in the plan.</summary>
    public int Notes { get; init; }
    /// <summary>Per <see cref="FingeredKind"/>: notes the chart gives a finger for, and how many the plan fingers alike.</summary>
    public int[] Charted { get; init; } = new int[4];
    public int[] Agreed { get; init; } = new int[4];
    /// <summary>Notes the chart gives no finger for but a hand position, inside its four frets (most single notes of
    /// a Rocksmith chart: fingers are marked on chords), and how many the plan fingers a finger per fret from there.
    /// A convention, not what a player was seen to do: read it beside <see cref="Charted"/>.</summary>
    public int Implied { get; init; }
    public int AsImplied { get; init; }
    /// <summary>Notes with a hand position in the chart, and how many the plan's hand is within a fret of.</summary>
    public int Placed { get; init; }
    public int Near { get; init; }
    /// <summary>Times the hand moves to another position; how many of them keep a finger on its string through the
    /// move (a guide finger); how many of the others happen over an open string or a pause.</summary>
    public int Shifts { get; init; }
    public int Guided { get; init; }
    public int Free { get; init; }
    /// <summary>How far the fingers travel from each of their notes to their next, in all (millimetres on a real neck).</summary>
    public double Travel { get; init; }
    /// <summary>Times a finger goes from one string to another fret of another string within <see cref="Quick"/> (a hop).</summary>
    public int Hops { get; init; }
    /// <summary>Figures that come more than once (<see cref="Figure"/> notes in a row, the same steps in string and
    /// fret), counted per coming, and how many of those have the fingers the figure most often has.</summary>
    public int Repeats { get; init; }
    public int Alike { get; init; }
    /// <summary>What a technique needs and the plan doesn't give: a hammer-on by a finger not above the one before on
    /// its string, a pull-off to a finger not below it, a slide or a tie that changes finger.</summary>
    public int Violations { get; init; }

    /// <summary>Notes of a figure, and how close in time its notes are to each other at most (seconds).</summary>
    public const int Figure = 4;
    public const double FigureGap = 0.6;
    /// <summary>What counts as quick for a hop, and as a pause for a shift (seconds).</summary>
    public const double Quick = 0.25, Pause = 0.4;

    public double Agreement => Share(Agreed.Sum(), Charted.Sum());
    public double AgreementOf(FingeredKind kind) => Share(Agreed[(int)kind], Charted[(int)kind]);
    public static double Share(int part, int whole) => whole > 0 ? 100.0 * part / whole : double.NaN;

    public FingeringReport Add(FingeringReport other) => new()
    {
        Notes = Notes + other.Notes,
        Charted = [.. Charted.Zip(other.Charted, (a, b) => a + b)],
        Agreed = [.. Agreed.Zip(other.Agreed, (a, b) => a + b)],
        Implied = Implied + other.Implied,
        AsImplied = AsImplied + other.AsImplied,
        Placed = Placed + other.Placed,
        Near = Near + other.Near,
        Shifts = Shifts + other.Shifts,
        Guided = Guided + other.Guided,
        Free = Free + other.Free,
        Travel = Travel + other.Travel,
        Hops = Hops + other.Hops,
        Repeats = Repeats + other.Repeats,
        Alike = Alike + other.Alike,
        Violations = Violations + other.Violations,
    };

    /// <summary>
    /// Measures <paramref name="plan"/> over <paramref name="notes"/> (in time order, as a chart has them).
    /// <paramref name="chartHand"/>: the chart's own hand position at a time, where it has one.
    /// </summary>
    public static FingeringReport Of(GuitarNote[] notes, Fingering plan, double scaleLength, Func<double, int?>? chartHand = null)
    {
        int[] charted = new int[4], agreed = new int[4];
        int count = 0, placed = 0, near = 0, hops = 0, violations = 0, implied = 0, asImplied = 0;
        double travel = 0;
        // Each finger's note before, and each string's.
        Span<int> lastOf = [-1, -1, -1, -1, -1];
        var onString = new Dictionary<int, int>();
        var single = new List<int>();
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var n = ref notes[i];
            var finger = plan.Fingers[i];
            var before = onString.GetValueOrDefault(n.String, -1);
            onString[n.String] = i;
            if (n.Fret <= 0 || plan.Tapped[i] || n.Has(Technique.Tap)) continue;
            if (finger < 0) continue;
            count++;
            var together = (i > 0 && Together(notes[i - 1], n)) || (i + 1 < notes.Length && Together(n, notes[i + 1]));
            var kind = n.MaxBend > 0 ? FingeredKind.Bend
                : n.Has(Technique.HammerOn | Technique.PullOff) ? FingeredKind.Legato
                : together ? FingeredKind.Chord : FingeredKind.Single;
            if (n.Finger >= 1)
            {
                charted[(int)kind]++;
                if (finger == n.Finger) agreed[(int)kind]++;
            }
            if (chartHand?.Invoke(n.Time) is { } hand)
            {
                placed++;
                if (Math.Abs(plan.PositionAt(n.Time) - hand) <= 1) near++;
                if (n.Finger < 0 && n.Fret >= hand && n.Fret < hand + FretHand.Frets)
                {
                    implied++;
                    if (finger == n.Fret - hand + 1) asImplied++;
                }
            }
            if (!together) single.Add(i);

            // What the technique needs of the note before on the string.
            if (before >= 0 && plan.Fingers[before] is var was && notes[before] is var prior)
            {
                var linked = prior.Has(Technique.LinkNext) && prior.Time + prior.Sustain >= n.Time - 0.05;
                if (linked && was >= 1 && was != finger)
                {
                    violations++;
                }
                else if (!linked && n.Time - prior.Time < 2)
                {
                    if (n.Has(Technique.HammerOn) && prior.Fret > 0 && was >= 1 && prior.Fret < n.Fret && finger <= was) violations++;
                    if (n.Has(Technique.PullOff) && prior.Fret > n.Fret && was >= 1 && finger >= was) violations++;
                }
            }

            // How far the finger came.
            if (finger <= 4 && lastOf[finger] is >= 0 and var from)
            {
                ref readonly var o = ref notes[from];
                var arrived = o.Slides ? o.SlideTarget : o.Fret;
                double along = HandReach.Wire(scaleLength, n.Fret) - HandReach.Wire(scaleLength, arrived), across = (n.String - o.String) * HandReach.StringGap;
                if (n.Time - o.Time < 2) travel += Math.Sqrt(along * along + across * across);
                if (n.Time - (o.Time + o.Sustain) < Quick && n.Time > o.Time + 0.002 && o.String != n.String && arrived != n.Fret) hops++;
            }
            if (finger <= 4) lastOf[finger] = i;
        }

        // The hand's moves: guided when the notes around the move share a string and a finger, free over an open
        // string or a pause.
        int shifts = 0, guided = 0, free = 0;
        var positions = plan.Positions;
        for (var p = 1; p < positions.Length; p++)
        {
            if (positions[p].Fret == positions[p - 1].Fret) continue;
            shifts++;
            var at = positions[p].Time;
            int next = GuitarChart.LowerBound(notes, at - 1e-6, static n => n.Time), prev = next - 1;
            while (next < notes.Length && (notes[next].Fret <= 0 || plan.Fingers[next] < 1)) next++;
            var open = prev >= 0 && notes[prev].Fret <= 0;
            while (prev >= 0 && (notes[prev].Fret <= 0 || plan.Fingers[prev] < 1)) prev--;
            if (prev < 0 || next >= notes.Length) { free++; continue; }
            var guide = false;
            for (var a = prev; a >= 0 && notes[a].Time > notes[prev].Time - 0.002 && !guide; a--)
            {
                for (var b = next; b < notes.Length && notes[b].Time < notes[next].Time + 0.002 && !guide; b++)
                    guide = notes[a].String == notes[b].String && plan.Fingers[a] == plan.Fingers[b] && plan.Fingers[a] >= 1;
            }

            if (guide) guided++;
            else if (open || notes[next].Time - (notes[prev].Time + notes[prev].Sustain) >= Pause) free++;
        }

        // Figures of single notes that come again.
        var figures = new Dictionary<(long Steps, int Low), Dictionary<int, int>>();
        for (var s = 0; s + Figure <= single.Count; s++)
        {
            long steps = 0;
            int fingers = 0, low = int.MaxValue;
            var whole = true;
            for (var k = 0; k < Figure && whole; k++)
            {
                ref readonly var n = ref notes[single[s + k]];
                fingers = fingers * 8 + plan.Fingers[single[s + k]];
                low = Math.Min(low, n.Fret);
                if (k == 0) continue;
                ref readonly var o = ref notes[single[s + k - 1]];
                whole = n.Time - o.Time <= FigureGap;
                steps = steps * 4096 + (n.String - o.String + 8) * 64 + (n.Fret - o.Fret + 32);
            }
            if (!whole) continue;
            // (High on the neck the frets are narrower and other fingers fit: a figure is the same in the same third of the neck.)
            var key = (steps, low / 5);
            if (!figures.TryGetValue(key, out var ways)) figures[key] = ways = [];
            ways[fingers] = ways.GetValueOrDefault(fingers) + 1;
        }
        int repeats = 0, alike = 0;
        foreach (var ways in figures.Values)
        {
            var all = ways.Values.Sum();
            if (all < 2) continue;
            repeats += all;
            alike += ways.Values.Max();
        }

        return new()
        {
            Notes = count,
            Charted = charted,
            Agreed = agreed,
            Implied = implied,
            AsImplied = asImplied,
            Placed = placed,
            Near = near,
            Shifts = shifts,
            Guided = guided,
            Free = free,
            Travel = travel,
            Hops = hops,
            Repeats = repeats,
            Alike = alike,
            Violations = violations,
        };
    }

    private static bool Together(in GuitarNote a, in GuitarNote b) => Math.Abs(a.Time - b.Time) <= Chart.Together && a.Fret > 0 && b.Fret > 0;

    /// <summary>The report in lines, for the tools.</summary>
    public string Describe()
    {
        string Kind(FingeredKind k) => Charted[(int)k] > 0 ? $"{k.ToString().ToLowerInvariant()} {AgreementOf(k):0.0} % of {Charted[(int)k]}" : $"{k.ToString().ToLowerInvariant()} -";
        return $"fingers {(Charted.Sum() > 0 ? $"{Agreement:0.00} % of {Charted.Sum()}" : "none in the chart")}"
            + $" ({Kind(FingeredKind.Single)}, {Kind(FingeredKind.Chord)}, {Kind(FingeredKind.Bend)}, {Kind(FingeredKind.Legato)})\n"
            + $"  a finger per fret from the chart's hand position, where it marks no finger {(Implied > 0 ? $"{Share(AsImplied, Implied):0.00} % of {Implied}" : "n/a")}\n"
            + $"  hand within a fret of the chart's {(Placed > 0 ? $"{Share(Near, Placed):0.00} % of {Placed}" : "n/a (no hand positions in the chart)")}\n"
            + $"  shifts {(Notes > 0 ? 100.0 * Shifts / Notes : 0):0.0} per 100 notes ({Shifts}): {Share(Guided, Shifts):0.0} % with a guide finger, {Share(Free, Shifts):0.0} % over an open string or a pause\n"
            + $"  finger travel {(Notes > 0 ? Travel / Notes : 0):0.0} mm a note, {(Notes > 0 ? 100.0 * Hops / Notes : 0):0.00} hops per 100 notes ({Hops})\n"
            + $"  repeated figures fingered alike {Share(Alike, Repeats):0.0} % of {Repeats}\n"
            + $"  technique violations {Violations}";
    }
}
