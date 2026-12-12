using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;

/// <summary>
/// --motion's count of moves made late although there was time: a move is measured from the pose (the middle
/// eighty percent of its way, which an eased move covers in half its time) and set against the time its finger had (from when what it
/// held was done to when it is needed again). Hurried: it took less than half of the time it had, of at most
/// <see cref="Calm"/>. At the note: it still arrived within <see cref="AtNote"/> of its note with
/// <see cref="Roomy"/> to spare.
/// </summary>
internal static class Hurry
{
    private const double Step = 0.002, Calm = 0.4, Roomy = 0.3, AtNote = 0.06, Touch = 0.04, Look = 1.5;

    private readonly record struct Move(double Time, string What, double Had, double Took, double Before);

    public static void Report(GuitarChart chart, double from, double to, bool list)
    {
        var moves = new List<Move>();
        var pose = new HandPose();
        var holds = chart.Fingering.Intent.Holds;
        for (var f = 0; f < holds.Length; f++)
        {
            for (var i = 1; i < holds[f].Length; i++)
            {
                var (a, b) = (holds[f][i - 1], holds[f][i]);
                if (b.Start < from || b.Start > to || a.Guide) continue;
                float df = b.Fret - a.EndFret, ds = b.String - a.String;
                if (Math.Abs(df) < 0.5f && Math.Abs(ds) < 0.5f) continue;
                var free = Math.Min(b.Start, Math.Max(a.Start + Touch, a.Until));
                // (Not a finger that rode a slide there, nor one that hung relaxed between the two and is faded in over
                // its next place: neither is a move of its own.)
                if (a.EndFret != a.Fret) continue;
                var finger = f;
                var relaxed = false;
                var (t10, t90) = Span(Math.Max(a.Start, b.Start - Look), b.Start, t =>
                {
                    chart.Hands.At(t, ref pose);
                    relaxed |= pose[finger].Placed < 0.5f;
                    return ((pose[finger].Fret - a.EndFret) * df + (pose[finger].String - a.String) * ds) / (df * df + ds * ds);
                });
                if (relaxed) continue;
                moves.Add(new(b.Start, $"finger {f + 1}: fret {a.EndFret} string {a.String:0} -> fret {b.Fret} string {b.String:0}", b.Start - free, Whole(t10, t90), b.Start - Arrived(t10, t90)));
            }
        }

        Summary("finger moves", moves, list);

        moves.Clear();
        var shifts = chart.Fingering.Positions;
        for (var i = 1; i < shifts.Length; i++)
        {
            var (a, b) = (shifts[i - 1], shifts[i]);
            if (b.Time < from || b.Time > to || a.Fret == b.Fret) continue;
            var free = Math.Min(b.Time, Math.Max(a.Time, b.Free + Touch));
            var (t10, t90) = Span(Math.Max(a.Time, b.Time - Look), b.Time, t =>
            {
                chart.Hands.At(t, ref pose);
                return (pose.Position - a.Fret) / (b.Fret - a.Fret);
            });
            moves.Add(new(b.Time, $"shift: fret {a.Fret} -> {b.Fret}", b.Time - free, Whole(t10, t90), b.Time - Arrived(t10, t90)));
        }
        Summary("shifts", moves, list);

        // The plucking fingers: string changes the same way, and how a finger comes onto its string before a note
        // (how long before the note it is on it, and over how long it got there).
        moves.Clear();
        var pluck = new PluckPose();
        List<double> leads = [], rises = [];
        var snapped = 0;
        for (var f = 0; f < 4; f++)
        {
            var attacks = chart.Plucking.Attacks.Where(x => Plucking.FingerOf(x.With) == f).ToArray();
            for (var i = 1; i < attacks.Length; i++)
            {
                var (a, b) = (attacks[i - 1], attacks[i]);
                if (b.Time < from || b.Time > to || b.With is PluckWith.Slap or PluckWith.Pop) continue;
                var finger = f;
                float s0 = a.Up ? a.LowString : a.HighString, s1 = b.Up ? b.HighString : b.LowString;
                var start = Math.Max(a.Time + a.Spread + 0.01, b.Time - Look);
                if (start >= b.Time) continue;
                if (Math.Abs(s1 - s0) >= 0.5f)
                {
                    var (t10, t90) = Span(start, b.Time, t => { chart.Plucking.At(t, ref pluck); return (pluck[finger].String - s0) / (s1 - s0); });
                    moves.Add(new(b.Time, $"{"pima"[f]}: string {s0:0} -> {s1:0}", b.Time - a.Time, Whole(t10, t90), b.Time - Arrived(t10, t90)));
                }
                if (b.Time - a.Time < Roomy) continue;
                // (From the touch's lowest point between the notes: the finger is still on the string just after its last.)
                var (low, lowAt) = (2f, start);
                for (var t = start; t < b.Time; t += Step) { chart.Plucking.At(t, ref pluck); if (pluck[finger].Touch < low) (low, lowAt) = (pluck[finger].Touch, t); }
                if (low > 0.5f) continue;
                var (u10, u90) = Span(lowAt, b.Time, t => { chart.Plucking.At(t, ref pluck); return (pluck[finger].Touch - low) / (1 - low); });
                leads.Add(b.Time - Arrived(u10, u90));
                rises.Add(Whole(u10, u90));
                if (Whole(u10, u90) < AtNote) snapped++;
            }
        }
        if (chart.Plucking.Attacks.Any(x => x.With != PluckWith.Pick))
        {
            Summary("plucking fingers' string changes", moves, list);
            leads.Sort(); rises.Sort();
            if (leads.Count > 0)
                Console.WriteLine($"plucking fingers with {Roomy:0.0} s or more since their last note ({leads.Count}): on the string {leads[leads.Count / 2] * 1000:0} ms before the note (median), got onto it over {rises[rises.Count / 2] * 1000:0} ms (median), {snapped} in under {AtNote * 1000:0} ms");
        }
    }

    /// <summary>When a progress (0 at the start of a move, 1 at its end) first passes a tenth and nine tenths.</summary>
    private static (double T10, double T90) Span(double from, double to, Func<double, double> progress)
    {
        double t10 = double.NaN, t90 = to;
        for (var t = from; t <= to; t += Step)
        {
            var u = progress(t);
            if (double.IsNaN(t10) && u >= 0.1) t10 = t;
            if (u >= 0.9) { t90 = t; break; }
        }
        return (double.IsNaN(t10) ? t90 : t10, t90);
    }

    private static double Whole(double t10, double t90) => (t90 - t10) * 2;
    private static double Arrived(double t10, double t90) => t90 + (t90 - t10) / 2;

    private static void Summary(string what, List<Move> moves, bool list)
    {
        var roomy = moves.Where(m => m.Had >= Roomy).ToList();
        var hurried = roomy.Where(m => m.Took < 0.5 * Math.Min(m.Had, Calm)).ToList();
        var late = roomy.Where(m => m.Before < AtNote).ToList();
        var took = roomy.Select(m => m.Took).Order().ToList();
        Console.WriteLine($"{what}: {moves.Count}, {roomy.Count} with {Roomy:0.0} s or more to make them: {hurried.Count} hurried, {late.Count} arrive within {AtNote * 1000:0} ms of the note"
            + (took.Count > 0 ? $", took {took[took.Count / 2] * 1000:0} ms (median)" : ""));
        if (list)
        {
            foreach (var m in hurried.Concat(late).Distinct().OrderBy(m => m.Time))
                Console.WriteLine($"  {m.Time,8:0.000}  {m.What}: had {m.Had:0.00} s, took {m.Took * 1000:0} ms, there {m.Before * 1000:0} ms before");
        }
    }
}
