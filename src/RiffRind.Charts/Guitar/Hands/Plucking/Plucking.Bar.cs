using RiffRind.Charts.Hands;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>How the picking hand works the tremolo bar for a stretch of its uses.</summary>
public enum BarGrip : byte
{
    /// <summary>Nothing to play while the bar moves, and time to get there and back: the hand leaves the strings,
    /// takes the bar in its fist, works it, and comes back.</summary>
    Reach,
    /// <summary>The bar moves while the hand plays (or there is no time to let go between uses): some of its fingers
    /// hold the bar while the others play on (a pick: ring and little finger round the bar, Van Halen's way; the
    /// fingers: the little finger, thumb, index, middle and ring plucking, Jeff Beck's).</summary>
    Hold,
}

/// <summary>
/// A stretch of the bar's uses (<see cref="FirstUse"/> to <see cref="LastUse"/> of <see cref="GuitarBar.Uses"/>)
/// worked by one grip: the hand goes for the bar from <see cref="Leave"/>, has it from <see cref="Grip"/>, lets it go
/// at <see cref="Release"/> and is back playing by <see cref="Back"/>.
/// </summary>
public readonly record struct BarVisit(double Leave, double Grip, double Release, double Back, BarGrip How, int FirstUse, int LastUse);

/// <summary>The picking hand and the tremolo bar (docs/ghost-hands.md, "The bar").</summary>
public sealed partial class Plucking
{
    /// <summary>The hand takes the bar in this long at its quickest from the strings, and is back as quickly
    /// (seconds); fingers that hold it while the hand plays curl round it in this long. [EST: by eye.]</summary>
    public const double BarReach = 0.14, BarCurl = 0.08;
    /// <summary>A stroke is clear of the bar's move by this much: the hand is off the strings after it, or back before
    /// the next. As for a tap's visit (HandMotion.PickClear).</summary>
    private const double BarClear = 0.06;
    /// <summary>Uses of the bar this close together are one stretch: the hand doesn't let the bar go between them.</summary>
    public const double BarKept = 0.8;
    /// <summary>The bar comes into the picture this long before the hand goes for it and leaves as long after.</summary>
    public const double BarShows = 0.6;

    /// <summary>The bar's stretches of use, in time order, each with how the hand works it.</summary>
    public BarVisit[] BarVisits { get; private set; } = [];
    /// <summary>The bar the visits are of.</summary>
    public GuitarBar Bar { get; private set; } = GuitarBar.None;

    /// <summary>
    /// Plans the hand's grips on the bar: uses close together are one stretch; a stretch with an attack in it is
    /// held while playing, one without is reached for when the hand has time to get there and back between its
    /// strokes (<see cref="HandTiming.Move"/>), else held too.
    /// </summary>
    private void PlanBar(GuitarBar bar)
    {
        Bar = bar;
        if (!bar.Any) return;
        var visits = new List<BarVisit>();
        var uses = bar.Uses;
        for (var u = 0; u < uses.Length;)
        {
            var last = u;
            while (last + 1 < uses.Length && uses[last + 1].Start - uses[last].End < BarKept) last++;
            double start = uses[u].Start, end = uses[last].End;
            // The attacks around: the last done before the bar moves, the first after it rests, any in between.
            var next = GuitarChart.LowerBound(Attacks, start, static a => a.Time);
            var playing = next < Attacks.Length && Attacks[next].Time < end;
            var free = next > 0 ? Done(Attacks[next - 1]) + BarClear : start - HandTiming.Approach;
            var after = GuitarChart.LowerBound(Attacks, end, static a => a.Time);
            var due = after < Attacks.Length ? Attacks[after].Time - BarClear : end + HandTiming.Approach;
            if (!playing && start - free >= BarReach && due - end >= BarReach)
            {
                var (leave, grip) = HandTiming.Move(free, start, BarReach, settle: 0.02);
                var (release, back) = HandTiming.MoveAtOnce(end, due, BarReach);
                visits.Add(new BarVisit(leave, grip, release, back, BarGrip.Reach, u, last));
            }
            else
            {
                // (The fingers that hold it have nothing else to do: they curl round it as calmly as there is time.)
                var (leave, grip) = HandTiming.Move(Math.Min(free, start - BarCurl), start, BarCurl, settle: 0.02);
                var release = end;
                var back = release + HandTiming.Calm(BarCurl);
                visits.Add(new BarVisit(leave, grip, release, back, BarGrip.Hold, u, last));
            }
            u = last + 1;
        }
        BarVisits = [.. visits];
    }

    /// <summary>The hand and the bar at <paramref name="time"/>: <see cref="PluckPose.Bar"/>, <see cref="PluckPose.BarHold"/>,
    /// <see cref="PluckPose.BarPush"/>, <see cref="PluckPose.BarShown"/>.</summary>
    private void BarAt(double time, ref PluckPose pose)
    {
        if (BarVisits.Length == 0) return;
        var v = Math.Max(0, GuitarChart.LowerBound(BarVisits, time, static x => x.Leave) - 1);
        // (The nearest visit: the one under way, else the one that comes next or was last.)
        if (v + 1 < BarVisits.Length && time > BarVisits[v].Back + BarShows && BarVisits[v + 1].Leave - time < time - BarVisits[v].Back) v++;
        ref readonly var visit = ref BarVisits[v];
        var on = Ease((time - visit.Leave) / Math.Max(1e-6, visit.Grip - visit.Leave)) * (1 - Ease((time - visit.Release) / Math.Max(1e-6, visit.Back - visit.Release)));
        if (visit.How == BarGrip.Reach) pose.Bar = (float)on; else pose.BarHold = (float)on;
        pose.BarPush = on > 0 ? (float)Bar.At(time) : 0;
        pose.BarShown = (float)(Ease((time - (visit.Leave - BarShows)) / BarShows) * (1 - Ease((time - visit.Back) / BarShows)));
    }
}
