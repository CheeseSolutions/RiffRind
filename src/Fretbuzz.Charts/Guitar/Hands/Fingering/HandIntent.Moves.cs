using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

using static HandTiming;

/// <summary>The holds' ends and beginnings where the hand as a whole decides them.</summary>
public sealed partial class HandIntent
{
    /// <summary>A hand that shifts lets go of what it holds this long before it has to be there, at the earliest.</summary>
    private const double ShiftLead = 0.3;
    /// <summary>A guide finger glides for this long at least: with less time there is no gliding, the fingers go as they can.</summary>
    private const double GlideAtLeast = 0.05;
    /// <summary>The fingers of a chord land one after the other, this long apart, the lowest string's first, over
    /// this long at most. [EST: taught ("bass side first, the strum reaches it first"), not measured anywhere read.]</summary>
    private const double LandApart = 0.02, LandOver = 0.06;

    /// <summary>
    /// A planted finger also lets go when the hand moves on without it: another finger takes a place this one can't
    /// stay behind (a higher finger on a lower fret, the same fret under a lower finger's, further than a hand spans).
    /// </summary>
    private static void LetGoBehindOthers(List<FingerHold>[] holds, HandReach reach)
    {
        Span<int> from = stackalloc int[4];
        for (var f = 0; f < 4; f++)
        {
            from.Clear();
            for (var h = 0; h < holds[f].Count; h++)
            {
                var hold = holds[f][h];
                var until = h + 1 < holds[f].Count ? holds[f][h + 1].Start : double.MaxValue;
                var cut = hold.Cut;
                for (var g = 0; g < 4; g++)
                {
                    if (g == f) continue;
                    // (The other finger's holds after this one's start: both lists run forward in time.)
                    while (from[g] < holds[g].Count && holds[g][from[g]].Start <= hold.Start + GuitarChart.Together) from[g]++;
                    for (var o = from[g]; o < holds[g].Count; o++)
                    {
                        var other = holds[g][o];
                        if (other.Start >= Math.Min(until, cut)) break;
                        // (A bend and the fingers behind it are placed together, as many to a fret as fit: AddHelpers.)
                        if ((hold.Supports || other.Supports) && other.Note == hold.Note) continue;
                        // How far ahead the other finger is, as fingers go: where its note starts and where a slide takes it.
                        // (Fingers are 0–3 here, 1–4 for the reach.)
                        bool Fits(int fret) => reach.Fits(hold.EndFret, f + 1, fret, g + 1) && !(fret == hold.EndFret && Math.Abs(other.String - hold.String) < 0.5f);
                        if (Fits(other.Fret) && Fits(other.EndFret)) continue;
                        cut = other.Start - Strike;
                        break;
                    }
                }
                holds[f][h] = hold with { Cut = cut };
            }
        }
    }

    /// <summary>
    /// A planted finger with nothing more to play soon lets go when the playing goes on without it: at the next note
    /// struck after its own has ended (it doesn't linger on a fret that is done with).
    /// </summary>
    private static void LetGoWhenDone(List<FingerHold>[] holds, GuitarNote[] notes)
    {
        for (var f = 0; f < 4; f++)
            for (var h = 0; h < holds[f].Count; h++)
            {
                var hold = holds[f][h];
                if (h + 1 < holds[f].Count && holds[f][h + 1].Start - hold.End <= Idle) continue;
                // (A note left ringing gets a moment to ring.)
                var ring = hold.Note >= 0 && notes[hold.Note].Has(Technique.LetRing) ? hold.Start + LetRingMoment : 0;
                var after = GuitarChart.LowerBound(notes, Math.Max(hold.End, ring) - GuitarChart.Together, static n => n.Time);
                if (after < notes.Length) holds[f][h] = hold with { Cut = Math.Min(hold.Cut, Math.Max(notes[after].Time, hold.Start + Touch)) };
            }
    }

    /// <summary>
    /// The hand moves as one: when it shifts, every finger whose place isn't in the new position lets go at the same
    /// moment (after the last note before the shift, in good time for it) and goes along, to hover over its next note.
    /// Else each finger would leave for its own note at its own time, and the hand would lurch.
    /// </summary>
    private static void ShiftTogether(List<FingerHold>[] holds, GuitarNote[] notes, Fingering fingering)
    {
        var positions = fingering.Positions;
        var tapped = fingering.Tapped;
        for (var p = 1; p < positions.Length; p++)
        {
            var shift = positions[p];
            if (shift.Fret == positions[p - 1].Fret) continue;
            // (An open string before the shift is time to move in; a far shift takes longer, and a chord left ringing
            // doesn't keep the hand until the last moment.)
            var last = GuitarChart.LowerBound(notes, shift.Time - GuitarChart.Together, static n => n.Time) - 1;
            while (last >= 0 && (notes[last].Fret <= 0 || tapped[last])) last--;
            var lead = Math.Max(ShiftLead, Strike + ShiftSettle + Travel(shift.Fret - positions[p - 1].Fret, 0));
            var depart = Math.Max(last >= 0 ? notes[last].Time + Touch : double.MinValue, shift.Time - lead);
            if (depart >= shift.Time - Strike) continue; // no time: the fingers go as they can
            // (The first fretted note in the new position.)
            var after = GuitarChart.LowerBound(notes, shift.Time - GuitarChart.Together, static n => n.Time);
            while (after < notes.Length && (notes[after].Fret <= 0 || tapped[after])) after++;
            var first = after < notes.Length ? notes[after].Time : double.MaxValue;
            // (A finger that holds its note on through the first note there keeps the hand: the others reach from
            // where they are, and the fingers behind a bend stay behind it.)
            var kept = false;
            for (var f = 0; f < 4 && !kept; f++)
                foreach (var hold in holds[f])
                    if (!hold.Supports && hold.Note >= 0 && hold.Start < depart && hold.EndFret == hold.Fret && Math.Min(hold.End, hold.Cut) > first + Touch) { kept = true; break; }
            if (kept) continue;
            for (var f = 0; f < 4; f++)
                {
                    // The finger's last hold before the shift.
                    int lo = 0, hi = holds[f].Count;
                    while (lo < hi)
                    {
                        var mid = (lo + hi) / 2;
                        if (holds[f][mid].Start < shift.Time - GuitarChart.Together) lo = mid + 1; else hi = mid;
                    }
                    var h = lo - 1;
                    if (h < 0) continue;
                    var hold = holds[f][h];
                    if (Math.Min(hold.Cut, hold.End) < depart - LongGone) continue;
                    // (Where a slide takes it is where it should be; a finger within a fret of its place stays.)
                    if (hold.End > shift.Time - GuitarChart.Together && hold.EndFret != hold.Fret) continue;
                    // (Unless its next note is elsewhere and soon: then it goes with the hand.)
                    var leaves = h + 1 < holds[f].Count && holds[f][h + 1].Fret != hold.EndFret && holds[f][h + 1].Start - shift.Time <= Idle;
                    if (Math.Abs(hold.EndFret - (shift.Fret + f)) <= 1 && !leaves) continue;
                    // A finger that played last before the shift and plays first after it, on the same string, stays on
                    // it and glides there with the hand: the guide finger.
                    if (h + 1 < holds[f].Count && last >= 0 && hold.Note >= 0 && notes[hold.Note].Time >= notes[last].Time - GuitarChart.Together
                        && holds[f][h + 1].Fret != hold.EndFret && holds[f][h + 1].Start <= first + GuitarChart.Together
                        && hold.Start < depart && hold.EndFret == hold.Fret && hold.Wire == 0 && holds[f][h + 1].Wire == 0
                        && hold.Across < 0.5f && holds[f][h + 1].Across < 0.5f && Math.Abs(holds[f][h + 1].String - hold.String) < 0.5f)
                    {
                        var arrive = Math.Min(holds[f][h + 1].Start - Strike, Math.Max(ShiftOver(positions[p - 1], shift).To, depart + Travel(holds[f][h + 1].Fret - hold.EndFret, 0)));
                        if (arrive - depart >= GlideAtLeast) hold = holds[f][h] = hold with { Guide = true, GlideFrom = depart, GlideTo = arrive };
                    }
                    // (One that has let go already waits where it is: it goes when the hand goes.)
                    // (At the first shift that takes it along: a later one doesn't keep it back.)
                    if (hold.Start < depart) holds[f][h] = hold with { Cut = Math.Min(hold.Cut, depart), Leave = hold.Leave == double.MinValue ? depart : Math.Min(hold.Leave, depart) };
                }
        }
    }


    /// <summary>In a shift it has too little time for, a finger is down this long before its note. [EST]</summary>
    private const double Hurried = 0.01;

    /// <summary>
    /// A shift with less time than the hand takes over it (<see cref="HandTiming.ShiftSpan"/>): the fingers that play
    /// first there land with their note, not ahead of it. The hand has the whole gap to travel in then, and no finger
    /// presses in the new position while the hand is still on its way.
    /// </summary>
    private static void LandWithAHurriedShift(List<FingerHold>[] holds, GuitarNote[] notes, Fingering fingering)
    {
        var positions = fingering.Positions;
        for (var p = 1; p < positions.Length; p++)
        {
            var shift = positions[p];
            var frets = shift.Fret - positions[p - 1].Fret;
            // (As much ahead as the gap leaves beside the hand's travel.)
            var lead = Math.Max(Hurried, shift.Time - Math.Max(positions[p - 1].Time, shift.Free + Touch) - ShiftSpan(frets));
            if (frets == 0 || lead >= Strike) continue;
            for (var f = 0; f < 4; f++)
                for (var h = 0; h < holds[f].Count; h++)
                {
                    var hold = holds[f][h];
                    if (hold.Start < shift.Time - GuitarChart.Together) continue;
                    if (hold.Start <= shift.Time + GuitarChart.Together && !hold.Hammered && !hold.Supports) holds[f][h] = hold with { Early = lead - Strike };
                    break;
                }
        }
    }

    /// <summary>
    /// The landing order: fingers that come down for one chord land one after the other from the lowest string, the
    /// last with the note, where they have the time.
    /// </summary>
    private static void LandInOrder(List<FingerHold>[] holds)
    {
        Span<int> at = stackalloc int[4];
        Span<int> group = stackalloc int[4];
        at.Clear();
        while (true)
        {
            // The earliest hold not looked at yet, and the fingers that come down with it.
            var start = double.MaxValue;
            for (var f = 0; f < 4; f++)
                if (at[f] < holds[f].Count) start = Math.Min(start, holds[f][at[f]].Start);
            if (start == double.MaxValue) return;
            var count = 0;
            for (var f = 0; f < 4; f++)
                if (at[f] < holds[f].Count && holds[f][at[f]].Start <= start + GuitarChart.Together) group[count++] = f;
            if (count > 1)
            {
                // (By string: an insertion sort of at most four.)
                for (var a = 1; a < count; a++)
                    for (var b = a; b > 0 && holds[group[b]][at[group[b]]].String < holds[group[b - 1]][at[group[b - 1]]].String; b--)
                        (group[b], group[b - 1]) = (group[b - 1], group[b]);
                for (var k = 0; k < count - 1; k++)
                {
                    var f = group[k];
                    var hold = holds[f][at[f]];
                    if (hold.Hammered || hold.Supports) continue;
                    var early = Math.Min(LandOver, (count - 1 - k) * LandApart);
                    // (As far as the finger is free of its note before.)
                    if (at[f] > 0)
                    {
                        var last = holds[f][at[f] - 1];
                        early = Math.Min(early, hold.Start - Strike - Travel(hold.Fret - last.EndFret, hold.String - last.String) - (last.Start + Touch));
                    }
                    if (early > 0) holds[f][at[f]] = hold with { Early = early };
                }
            }
            for (var k = 0; k < count; k++) at[group[k]]++;
        }
    }

    /// <summary>A finger coming from another string is down earlier than one that stays on its string
    /// (<see cref="AcrossStrings"/>), where there is time for it.</summary>
    private static void LandEarlyAcrossStrings(List<FingerHold>[] holds)
    {
        foreach (var list in holds)
            for (var h = 1; h < list.Count; h++)
            {
                var (before, hold) = (list[h - 1], list[h]);
                if (hold.Hammered || hold.Supports || Math.Abs(hold.String - before.String) < 0.5f) continue;
                if (hold.Start - Math.Min(before.End, before.Cut) < AcrossNeeds) continue;
                list[h] = hold with { Early = hold.Early + AcrossStrings };
            }
    }
}
