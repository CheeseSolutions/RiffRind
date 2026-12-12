using RiffRind.Charts.Hands;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

using static RiffRind.Charts.Guitar.Hands.GuitarHandTiming;
using static RiffRind.Charts.Hands.HandTiming;

namespace RiffRind.Charts.Guitar.Hands;
/// <summary>The picking hand's visits to the neck (tapping): planned from the taps and the strokes around them, and
/// posed with the fretting fingers' machinery (a tapping fingertip is a finger on a fret).</summary>
public sealed partial class HandMotion
{
    /// <summary>The picking hand's visit to the neck: clear of a stroke by this long; travelling there or back this
    /// long at most; off the strings this long before it arrives at the latest; lingers this long after its last tap;
    /// a visit back takes this long at least, and is back this long after it departs at the earliest.</summary>
    private const double PickClear = 0.06, VisitTravel = 0.4, VisitLeaveBy = 0.08, VisitLinger = 0.03, VisitQuickest = 0.12, VisitBackAtLeast = 0.05;

    /// <summary>The picking hand on the neck: it leaves the strings at <see cref="Leave"/>, is there by <see cref="Arrive"/>, stays
    /// for the taps <see cref="First"/> to <see cref="Last"/>, starts back at <see cref="Depart"/> and picks again from <see cref="Back"/>.</summary>
    private readonly record struct Visit(double Leave, double Arrive, double Depart, double Back, int First, int Last);

    private readonly Visit[] _visits;

    /// <summary>
    /// The picking hand's visits to the neck: taps with no stroke between them and not long apart are one visit. It
    /// leaves the strings after the stroke before (clear of it), and is back in time for the stroke after.
    /// </summary>
    private static Visit[] Visits(FingerHold[] taps, double[] picks)
    {
        var visits = new List<Visit>();
        for (var first = 0; first < taps.Length;)
        {
            var last = first;
            while (last + 1 < taps.Length && taps[last + 1].Start - taps[last].End <= Idle
                && GuitarChart.LowerBound(picks, taps[last].Start, static t => t) == GuitarChart.LowerBound(picks, taps[last + 1].Start, static t => t))
            {
                last++;
            }

            var stroke = GuitarChart.LowerBound(picks, taps[first].Start, static t => t);
            var before = stroke > 0 ? picks[stroke - 1] + PickClear : double.MinValue;
            var after = stroke < picks.Length ? picks[stroke] - PickClear : double.MaxValue;
            var arrive = taps[first].Start - Strike;
            var leave = Math.Min(Math.Max(before, arrive - VisitTravel), arrive - VisitLeaveBy);
            var depart = taps[last].Until + VisitLinger;
            var back = Math.Min(after, depart + VisitTravel);
            if (back < depart + VisitQuickest) depart = Math.Max(taps[last].Start + Touch, back - VisitQuickest);
            visits.Add(new Visit(leave, arrive, depart, Math.Max(back, depart + VisitBackAtLeast), first, last));
            first = last + 1;
        }
        return [.. visits];
    }

    /// <summary>The tapping finger at <paramref name="time"/> (nothing between visits).</summary>
    private void TapAt(double time, ref FingerPose tap)
    {
        // The picking hand on the neck: there for a whole visit, one smooth way there and one back.
        tap = default;
        var v = GuitarChart.LowerBound(_visits, time, static x => x.Back);
        if (v < _visits.Length && time > _visits[v].Leave)
        {
            ref readonly var visit = ref _visits[v];
            Finger(_taps, _tapLeaving, null, time, ref tap, null);
            ref readonly var first = ref _taps[visit.First];
            ref readonly var last = ref _taps[visit.Last];
            if (time < first.Start) tap = new FingerPose { Fret = first.Fret, String = first.String, Pick = first.Pick };
            if (time < first.Start) Arrive(first, time, double.MaxValue, ref tap);
            else if (time >= visit.Depart) tap = tap with { Fret = last.EndFret, String = last.String, Press = tap.Press * (float)(1 - Ease((time - visit.Depart) / 0.04)), Pick = last.Pick };
            tap.Placed = (float)Math.Clamp(Ease((time - visit.Leave) / (visit.Arrive - visit.Leave)) * (1 - Ease((time - visit.Depart) / (visit.Back - visit.Depart))), 0, 1);
        }
    }
}
