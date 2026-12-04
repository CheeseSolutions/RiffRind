using Fretbuzz.Charts.Hands;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

using static Fretbuzz.Charts.Hands.HandTiming;
using static GuitarHandTiming;

/// <summary>Where one fretting finger is at a moment (<see cref="HandMotion.At"/>).</summary>
public struct FingerPose
{
    /// <summary>The fret it is at (fractional while it slides or travels) and the string (fractional while it travels).</summary>
    public float Fret, String;
    /// <summary>0: off the string, 1: pressing.</summary>
    public float Press;
    /// <summary>0: nowhere to be (it hangs where a relaxed hand has it), 1: at <see cref="Fret"/> and <see cref="String"/>.</summary>
    public float Placed;
    /// <summary>How far it is kept from where its own notes have it, beside the hand's other fingers instead (0: where
    /// its notes have it, on one, on its way to one or waiting over it; 1: a fret or more from there). Such a finger
    /// has no place of its own: it says nothing about where the hand's fingertips are.</summary>
    public float Kept;
    /// <summary>On its way between two notes: how far it is from the frets of both (0: at one of them; 1: a fret or
    /// more from either). Like a kept finger it claims no room in the fret it is over.</summary>
    public float Passing;
    /// <summary>How many strings further toward the hand's side the finger lies across (a barre), 0: only its tip presses.</summary>
    public float Barre;
    /// <summary>0: behind the fret, as a note is pressed; 1: over the fret wire itself, where a natural harmonic is touched.</summary>
    public float Wire;
    /// <summary>0: pressed down to the fret; 1: only laid on the string, which it stops (a dead note).</summary>
    public float Light;
    /// <summary>On its way from one note to the next: 0 on a string, 1 at the top of its arc (a finger changing strings
    /// lifts off, curls back and comes down on the next one; it doesn't slide over).</summary>
    public float Lift;
    /// <summary>The picking hand's taps only. 0: a finger taps; 1: the pick's edge is on the string (a pick scrape).</summary>
    public float Pick;
    /// <summary>Pulling off: how far across toward the floor (the higher strings' side) the fingertip is, 0 still, 1 at
    /// the height of the flick. It starts before the finger lets go: the tip drags its string along
    /// (<see cref="Drag"/>), lets it snap off on the note it pulls off to, and follows through.</summary>
    public float Flick;
    /// <summary>How much of <see cref="Flick"/> the string comes along (1 until it is let go, 0 after).</summary>
    public float Drag;
    /// <summary>Hammering on (or tapping): 0 on the string or simply over it, 1 cocked at the top, from where the
    /// finger falls onto its note from the knuckle.</summary>
    public float Raised;
    /// <summary>The sideways force of the bent or shaken string under it, newtons (docs/string-forces.md); 0 for a
    /// finger that only stands behind the bending one (<see cref="Supports"/>).</summary>
    public float Push;
    /// <summary>How hard holding that string is for the fingers on it: the force against what they have for it
    /// together, the thumb's hook included (0 nothing, 1 all the hand has).</summary>
    public float Load;
    /// <summary>1: it stands behind another finger's bend, on that finger's string.</summary>
    public float Supports;
}

/// <summary>The fretting hand at a moment: index to pinky, and how much of the hand there is (it fades out in rests).</summary>
public struct HandPose
{
    public FingerPose Index, Middle, Ring, Pinky;
    /// <summary>The index finger's fret where the hand rests (fractional while it shifts).</summary>
    public float Position;
    /// <summary>0: gone (a long rest), 1: there.</summary>
    public float Presence;
    /// <summary>How the hand holds the neck: how much of each grip (the rest is <see cref="Grip.Behind"/>; they sum
    /// to at most 1 and ease into each other).</summary>
    public float Over, Barre, High;
    /// <summary>The sideways force the hand holds against bent strings now, newtons: what the wrist turns against
    /// the thumb for.</summary>
    public float Push;
    /// <summary>How much the hand is closed round the neck for the thumb to brace a bend's push (0 to 1: as far as
    /// the thumb hooks for it): set up ahead of each bend that needs it and let go after, whatever the grip between
    /// bends (<see cref="Over"/> stays through a passage of them).</summary>
    public float Brace;
    /// <summary>How hard the hardest-pressing finger presses, against what it has (a full barre near the nut is
    /// most of an index finger): what the thumb behind the neck squeezes against.</summary>
    public float Squeeze;
    /// <summary>The picking hand's tapping finger: <see cref="FingerPose.Placed"/> 0 while the hand is at the strings to pick,
    /// 1 while it is on the neck.</summary>
    public FingerPose Tap;

    /// <summary>Finger 0 (index) to 3 (pinky).</summary>
    [System.Diagnostics.CodeAnalysis.UnscopedRef]
    public ref FingerPose this[int finger]
    {
        get
        {
            switch (finger)
            {
                case 0: return ref Index;
                case 1: return ref Middle;
                case 2: return ref Ring;
                case 3: return ref Pinky;
                default: throw new ArgumentOutOfRangeException(nameof(finger));
            }
        }
    }
}

/// <summary>
/// How the fretting hand moves through a chart: it carries out the fingering's <see cref="HandIntent"/> (which finger
/// is down where and until when is decided there, not here). Built once per track, asked per frame
/// (<see cref="At"/> allocates nothing). What it knows of moving:
/// a finger is on its place a moment before its note and presses it at the note; it travels there at a speed a hand
/// has (longer for further), as early as it is free (it prepares); it stays down after its note until it is needed
/// elsewhere (the same note again: it never lifts), a lower note on its string wants it off, or a while has passed with nothing coming; it goes along with its note's slide;
/// with nothing to do for a while it hangs relaxed. In long rests the hand fades out. The picking hand's taps
/// (<see cref="Fingering.Tapped"/>) move one finger of that hand the same way: onto the neck for them, and back.
/// </summary>
public sealed class HandMotion
{
    /// <summary>A finger stays planted this long after its note ends; it leaves a place it has no more use for over this long.</summary>
    private const double Planted = 0.6, Relax = 0.3;
    /// <summary>A pressing finger rolling onto the strings its next note adds (or off those it leaves) takes this long
    /// where there is the time: its whole shape changes, from standing on its tip to lying flat.</summary>
    private const double Roll = 0.14;
    /// <summary>A hammer-on: the finger cocks over its fret over this long, then falls onto the note over this long,
    /// faster and faster. Notes of a finger this close together leave no time to cock at all; this far apart, all of it.</summary>
    private const double HammerCock = 0.12, HammerFall = 0.055, HammerQuick = 0.1, HammerCalm = 0.35;
    /// <summary>A pull-off: the finger drags its string this long before it lets go, to this share of the flick; then
    /// it snaps through over this long and eases back over this long.</summary>
    private const double PullLoad = 0.07, PullSnap = 0.035, PullBack = 0.2;
    private const float PullLoaded = 0.4f;
    /// <summary>From one note of a finger to its next on another string: this soon it hardly lifts, this late it arcs fully.</summary>
    private const double QuickHop = 0.2;
    /// <summary>A finger with nothing to play for this long relaxes, and goes to its next place this long before the note.</summary>
    private const double Approach = HandTiming.Approach;
    /// <summary>A free finger is at most a fret per finger and this much from a pressing one, and this far behind the
    /// hand's first fret or past its last (frets). [EST]</summary>
    private const float Stretched = 1f, Behind = 0.5f;
    private const int Fingers = 4;
    /// <summary>The hand changes its grip over this long, has it this long before the passage that needs it and keeps
    /// it this long after. [EST]</summary>
    private const double GripChange = 0.3, GripAhead = 0.1, GripStays = 0.3;
    /// <summary>The hand fades out when nothing is played for this long, over this long.</summary>
    private const double Rest = 2.0, Fade = 0.5;
    /// <summary>The picking hand's visit to the neck: clear of a stroke by this long; travelling there or back this
    /// long at most; off the strings this long before it arrives at the latest; lingers this long after its last tap;
    /// a visit back takes this long at least, and is back this long after it departs at the earliest.</summary>
    private const double PickClear = 0.06, VisitTravel = 0.4, VisitLeaveBy = 0.08, VisitLinger = 0.03, VisitQuickest = 0.12, VisitBackAtLeast = 0.05;

    /// <summary>The picking hand on the neck: it leaves the strings at <see cref="Leave"/>, is there by <see cref="Arrive"/>, stays
    /// for the taps <see cref="First"/> to <see cref="Last"/>, starts back at <see cref="Depart"/> and picks again from <see cref="Back"/>.</summary>
    private readonly record struct Visit(double Leave, double Arrive, double Depart, double Back, int First, int Last);

    private readonly FingerHold[][] _holds;
    private readonly FingerHold[] _taps;
    private readonly Leaving[][] _leaving;
    private readonly Leaving[] _tapLeaving;
    private readonly Visit[] _visits;
    private readonly double[] _starts, _ends; // every note's start, and the latest end so far (for the presence)
    private readonly HandShift[] _positions;
    private readonly double[] _picks;
    private readonly GripSpan[][] _grips;
    private readonly GripSpan[] _braces;
    private readonly HandLoad _load;

    /// <summary>Carries out <paramref name="fingering"/>'s <see cref="Fingering.Intent"/>.</summary>
    public HandMotion(GuitarNote[] notes, Fingering fingering, Plucking plucking)
    {
        _load = fingering.Load;
        _braces = fingering.Intent.Braces;
        _holds = fingering.Intent.Holds;
        _taps = fingering.Intent.Taps;
        _leaving = [.. _holds.Select(Leavings)];
        _tapLeaving = Leavings(_taps);
        _grips = [.. Enum.GetValues<Grip>().Select(g => fingering.Intent.Grips.Where(s => s.Grip == g).ToArray())];
        _picks = [.. plucking.Attacks.Select(e => e.Time)];
        _visits = Visits(_taps, _picks);
        _starts = new double[notes.Length];
        _ends = new double[notes.Length];
        var latest = double.MinValue;
        for (var i = 0; i < notes.Length; i++)
        {
            _starts[i] = notes[i].Time;
            _ends[i] = latest = Math.Max(latest, notes[i].Time + notes[i].Sustain);
        }
        _positions = fingering.PositionArray;
    }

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
                && GuitarChart.LowerBound(picks, taps[last].Start, static t => t) == GuitarChart.LowerBound(picks, taps[last + 1].Start, static t => t)) last++;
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

    /// <summary>The hand at <paramref name="time"/>.</summary>
    /// <summary>The hand's place at a time: it shifts to each position just before it is needed.</summary>
    private float PositionAt(double time)
    {
        if (_positions.Length == 0) return 1;
        var i = Math.Max(0, GuitarChart.LowerBound(_positions, time + 1e-9, static p => p.Time) - 1);
        float position = _positions[i].Fret;
        if (i + 1 < _positions.Length && time >= _positions[i].Time)
        {
            var next = _positions[i + 1];
            var (from, to) = ShiftOver(_positions[i], next);
            position += (next.Fret - _positions[i].Fret) * (float)Ease((time - from) / Math.Max(1e-6, to - from));
        }
        return position;
    }

    public void At(double time, ref HandPose pose)
    {
        (pose.Push, pose.Squeeze) = (0, 0);
        for (var f = 0; f < 4; f++)
        {
            Finger(_holds[f], _leaving[f], time, ref pose[f], _load);
            pose.Push += pose[f].Push;
            if (pose[f].Press > 0 && pose[f].Light < 1)
                pose.Squeeze = Math.Max(pose.Squeeze, pose[f].Press * (1 - pose[f].Light) * (float)_load.PressEffort(f + 1, pose[f].String, pose[f].Barre, pose[f].Fret));
        }
        // One hand. A finger that doesn't press is where the hand is: over the frets the hand has under it, wherever
        // its last or next note lies (waiting for a note far along the neck it comes with the hand, and one that has
        // let go goes with it; the index was over the 19th fret with the hand at the 13th). And it keeps to its side
        // of each finger that presses, within a hand's stretch of it, as firmly as that one presses.
        pose.Position = PositionAt(time);
        Span<float> frets = stackalloc float[4];
        for (var f = 0; f < 4; f++) frets[f] = pose[f].Fret;
        for (var f = 0; f < 4; f++)
        {
            var free = 1 - pose[f].Press * pose[f].Placed;
            if (free <= 0) continue;
            // (Each finger over the frets it has under it there: the index doesn't wait where the little finger plays.)
            pose[f].Fret += (Math.Clamp(pose[f].Fret, pose.Position - Behind, FretHand.Home(pose.Position, f + 1) + Stretched + Behind) - pose[f].Fret) * free;
            for (var g = 0; g < 4; g++)
            {
                var firm = g == f ? 0 : pose[g].Press * pose[g].Placed * free;
                if (firm <= 0) continue;
                var (low, high) = g > f ? (frets[g] - (g - f) - Stretched, frets[g]) : (frets[g], frets[g] + (f - g) + Stretched);
                pose[f].Fret += (Math.Clamp(pose[f].Fret, low, high) - pose[f].Fret) * firm;
            }
            pose[f].Kept = Math.Clamp(MathF.Abs(pose[f].Fret - frets[f]), 0, 1);
        }
        // The picking hand on the neck: there for a whole visit, one smooth way there and one back.
        pose.Tap = default;
        var v = GuitarChart.LowerBound(_visits, time, static x => x.Back);
        if (v < _visits.Length && time > _visits[v].Leave)
        {
            ref readonly var visit = ref _visits[v];
            Finger(_taps, _tapLeaving, time, ref pose.Tap, null);
            ref readonly var first = ref _taps[visit.First];
            ref readonly var last = ref _taps[visit.Last];
            if (time < first.Start) pose.Tap = new FingerPose { Fret = first.Fret, String = first.String, Pick = first.Pick };
            if (time < first.Start) Arrive(first, time, double.MaxValue, ref pose.Tap);
            else if (time >= visit.Depart) pose.Tap = pose.Tap with { Fret = last.EndFret, String = last.String, Press = pose.Tap.Press * (float)(1 - Ease((time - visit.Depart) / 0.04)), Pick = last.Pick };
            pose.Tap.Placed = (float)Math.Clamp(Ease((time - visit.Leave) / (visit.Arrive - visit.Leave)) * (1 - Ease((time - visit.Depart) / (visit.Back - visit.Depart))), 0, 1);
        }


        // The grip: eased in ahead of the passage that needs it, the one more needed taking over.
        pose.High = Gripping(_grips[(int)Grip.High], time, _braces);
        pose.Barre = Gripping(_grips[(int)Grip.Barre], time);
        pose.Over = Gripping(_grips[(int)Grip.Over], time) * (1 - pose.Barre);
        pose.Brace = Bracing(_braces, time) * (1 - pose.Barre) * (1 - pose.High);

        // There while something is played, or soon will be.
        pose.Presence = 0;
        if (_starts.Length > 0)
        {
            var coming = GuitarChart.LowerBound(_starts, time, static t => t);
            var since = coming > 0 ? time - _ends[coming - 1] : double.MaxValue;
            var until = coming < _starts.Length ? _starts[coming] - time : double.MaxValue;
            pose.Presence = (float)Math.Max(1 - Ease((since - Rest) / Fade), 1 - Ease((until - Rest) / Fade));
        }
    }

    /// <summary>How much the hand has a grip at <paramref name="time"/>, from its <paramref name="spans"/> in time order.</summary>
    /// <remarks>A grip that lingers lets go in time for a push that needs the thumb's brace (<paramref name="braces"/>):
    /// the hand is closed round the neck when the push starts, not still on its way back from the heel.</remarks>
    private static float Gripping(GripSpan[] spans, double time, GripSpan[]? braces = null)
    {
        if (spans.Length == 0) return 0;
        // (The span that ends next, and the one before it: only they can be near.)
        var i = GuitarChart.LowerBound(spans, time, static s => s.To);
        var most = 0.0;
        for (var k = Math.Max(0, i - 1); k <= i && k < spans.Length; k++)
        {
            double lets = spans[k].To + GripStays, gone = lets + GripChange;
            if (braces is { Length: > 0 })
            {
                var next = GuitarChart.LowerBound(braces, spans[k].To, static s => s.From);
                // (Not for a push the grip itself reaches: past the heel the thumb stays where it is.)
                if (next < braces.Length && braces[next].From < gone && (k + 1 >= spans.Length || spans[k + 1].From - GripAhead - GripChange > braces[next].From))
                    (lets, gone) = (Math.Max(spans[k].To, Math.Min(lets, braces[next].From - GripChange)), Math.Max(braces[next].From, spans[k].To + QuickLet));
            }
            most = Math.Max(most, spans[k].Degree * Math.Min(Ease((time - (spans[k].From - GripAhead - GripChange)) / GripChange), 1 - Ease((time - lets) / (gone - lets))));
        }
        return (float)most;
    }

    /// <summary>A grip lets go over at least this long.</summary>
    private const double QuickLet = 0.08;

    /// <summary>The hand closes round the neck for a push over this long, done as the push starts, and opens again
    /// over this long once it ends: the next thing it plays finds it free. [EST]</summary>
    private const double BraceSets = 0.4, BraceLets = 0.25;

    /// <summary>How much the thumb braces a push at <paramref name="time"/>, from the pushes in time order. The hand
    /// closes round the neck where it pushes: with a shift to there on the way, it closes as it goes, not before it
    /// leaves (it turned for the bend at the 9th fret and then leapt to the 12th).</summary>
    private float Bracing(GripSpan[] spans, double time)
    {
        if (spans.Length == 0) return 0;
        var i = GuitarChart.LowerBound(spans, time, static s => s.To);
        var most = 0.0;
        for (var k = Math.Max(0, i - 1); k <= i && k < spans.Length; k++)
        {
            var sets = spans[k].From - BraceSets;
            var p = GuitarChart.LowerBound(_positions, spans[k].From + 1e-6, static x => x.Time) - 1;
            if (p >= 1 && _positions[p].Time > sets) sets = Math.Max(sets, Math.Min(ShiftOver(_positions[p - 1], _positions[p]).From, spans[k].From - 0.02));
            most = Math.Max(most, spans[k].Degree * Math.Min(Ease((time - sets) / (spans[k].From - sets)), 1 - Ease((time - spans[k].To) / BraceLets)));
        }
        return (float)most;
    }

    /// <summary>
    /// When a finger lets go of a hold and how it gets to its next one: the hold's own facts, worked out once per
    /// hold (<see cref="Leavings"/>), so that a moment's pose only reads them.
    /// </summary>
    /// <param name="Release">It is off the string from here.</param>
    /// <param name="Again">Its next hold is the same place (or the same fret with more or fewer strings): it stays down.</param>
    /// <param name="Go">It sets off along the neck, and is <paramref name="There"/>.</param>
    /// <param name="Across">It sets off across the strings, and is <paramref name="Over"/> its next one.</param>
    /// <param name="Engaged">Its next note comes soon enough to wait over the strings for (otherwise it relaxes).</param>
    private readonly record struct Leaving(double Release, bool Again, double Go, double There, double Across, double Over, bool Engaged);

    private static Leaving[] Leavings(FingerHold[] holds)
    {
        var leavings = new Leaving[holds.Length];
        for (var c = 0; c < holds.Length; c++) leavings[c] = LeavingOf(holds, c);
        return leavings;
    }

    private static Leaving LeavingOf(FingerHold[] holds, int c)
    {
        var n = c + 1;
        var hasNext = n < holds.Length;
        ref readonly var on = ref holds[c];
        // It lets go when a lower note wants the string, when it leaves for its next note, or after a while.
        // (With its next note coming soon it stays down until it leaves for it; the same note again: it never lifts.)
        var soon = hasNext && holds[n].Start - on.End <= Idle;
        var release = Math.Min(on.Cut, on.Stopped ? on.End : soon ? double.MaxValue : on.End + Planted);
        var again = false;
        double due = 0, quickest = 0;
        var rushed = false;
        if (hasNext)
        {
            ref readonly var next = ref holds[n];
            // (The same place again, or the same fret with more or fewer strings under the finger: it stays down.)
            again = next.Fret == on.EndFret && next.Wire == on.Wire && next.Light == on.Light
                && next.String <= on.String + on.Across + 0.5f && on.String <= next.String + next.Across + 0.5f;
            (due, quickest) = (next.Start - Lead(next), Way(on, next));
            // (Rushed to its next note, it is off this one sooner: half a touch.)
            rushed = due - (on.Start + Touch) < quickest;
            if (again) release = Math.Min(release, next.Start);
            // (A finger of a shifting hand goes along the neck when the hand does, its Cut: only a change of string
            // is its own to make before.)
            else if (!on.Shifts || OwnWay(on, next))
            {
                if (on.Shifts) quickest = Travel(0, next.String - on.String);
                // It leaves for its next note when its own is done (as long as it is written, or a share of the
                // time between the two), calmly where that leaves the time: HandTiming.Move.
                var done = Math.Max(on.Start + Touch, Math.Min(release, Math.Max(on.End, on.Start + Rings * (next.Start - on.Start))));
                release = Math.Min(release, Move(Math.Min(done, Math.Max(on.Start + Touch / 2, due - quickest)), due, quickest).From);
            }
        }
        release = Math.Max(release, on.Start + (rushed ? Touch / 2 : Touch));
        // (Let go early, it stays low over its place until it sets off: a finger of a shifting hand goes when the
        // hand does, another as late as going calmly allows.)
        // (The way along the neck, and the way across the strings: one move, but for a finger of a shifting hand
        // that changes string, which goes over to its string when it is free to and along the neck with the hand.)
        var engaged = false;
        double go = release, there = release, across = release, over = release;
        if (hasNext)
        {
            (go, there) = (across, over) = Move(release, due, quickest);
            if (on.Shifts)
            {
                go = Math.Max(release, Math.Min(on.Leave, due - 0.05));
                // (And is there when the hand is, where it can be.)
                there = Math.Min(Math.Max(on.Land, go + Travel(holds[n].Fret - on.EndFret, 0)), Math.Max(due, go));
                if (!OwnWay(on, holds[n])) (across, over) = (go, there);
            }
            // (With nothing to play for a while after it lets go, it relaxes instead.)
            engaged = holds[n].Start - (on.Shifts ? go : release) <= Idle;
            (there, over) = (Math.Max(there, go + 0.02), Math.Max(over, across + 0.02));
        }
        return new(release, again, go, there, across, over, engaged);
    }

    private static void Finger(FingerHold[] holds, Leaving[] leaving, double time, ref FingerPose pose, HandLoad? load)
    {
        pose = default;
        if (holds.Length == 0) return;
        var n = GuitarChart.LowerBound(holds, time + 1e-9, static h => h.Start); // the next hold
        var c = n - 1;                                                         // the one it is on, or was on last
        var hasNext = n < holds.Length;
        if (c >= 0)
        {
            ref readonly var on = ref holds[c];
            var (release, again, go, there, across, over, engaged) = leaving[c];
            var slid = on.EndFret == on.Fret ? 0 : (float)Easing.Slide((time - on.Start) / Math.Max(1e-3, on.End - on.Start));
            var fret = on.Fret + (on.EndFret - on.Fret) * slid;
            if (time < release)
            {
                pose = new FingerPose { Fret = fret, String = on.String, Press = 1, Placed = 1, Barre = on.Across, Wire = on.Wire, Light = Math.Max(on.Light, on.Fades ? slid : 0), Pick = on.Pick };
                // (What its string pushes back with, bent: the bending finger has the force, all on the string the effort.)
                if (load != null && on.Note >= 0 && !on.OnWire && load.Peak(on.Note) > 0)
                {
                    pose.Load = (float)load.EffortAt(on.Note, time);
                    if (on.Supports) pose.Supports = 1; else pose.Push = (float)load.ForceAt(on.Note, time);
                }
                // (About to pull off: the tip loads the string, dragging it toward the floor.)
                if (on.PullsOff && on.Cut <= release + 1e-6) (pose.Flick, pose.Drag) = (Flicking(time - release, release - on.Start), 1);
                // (It rolls onto the strings its next note adds, or off the ones it leaves, just before that note.)
                if (again && release >= holds[n].Start)
                {
                    var rolling = Math.Clamp((holds[n].Start - on.Start) * 0.5, 2 * Strike, Roll);
                    var roll = (float)Ease((time - (holds[n].Start - rolling)) / rolling);
                    pose.String = float.Lerp(on.String, holds[n].String, roll);
                    pose.Barre = float.Lerp(on.Across, holds[n].Across, roll);
                }
                return;
            }
            var lifted = (float)Ease((time - release) / 0.04);
            // A guide finger never leaves its string: it lets up on it, glides along with the hand and presses again.
            if (on.Guide && hasNext)
            {
                ref readonly var next = ref holds[n];
                pose = new FingerPose
                {
                    Fret = fret + (next.Fret - fret) * (float)Ease((time - on.GlideFrom) / (on.GlideTo - on.GlideFrom)),
                    String = on.String, Press = 1, Placed = 1,
                    Light = Math.Max(on.Light, lifted * (1 - (float)Ease((time - (next.Start - Lead(next))) / Strike))),
                };
                return;
            }
            // Let go for a pull-off: it flicks off the string toward the floor, plucking it.
            var flick = on.PullsOff && on.Cut <= release + 1e-6 ? Flicking(time - release, release - on.Start) : 0;
            if (engaged && time < Math.Min(go, across))
            {
                if (Rolls(on, holds[n])) lifted = 0;
                pose = new FingerPose { Fret = fret, String = on.String, Press = 1 - lifted, Placed = 1, Barre = on.Across * (1 - lifted), Wire = on.Wire, Light = on.Light, Pick = on.Pick, Flick = flick };
                return;
            }
            if (engaged)
            {
                // On its way to the next note, then waiting over it: it prepares.
                ref readonly var next = ref holds[n];
                float along = (float)Ease((time - go) / (there - go)), u = (float)Ease((time - across) / (over - across));
                // (To the string beside it at its fret it rolls: the tip goes over pressed, it never leaves the strings.
                // Drawn as one fingertip, not as a finger laid across both: for the moment it is on both, a bar
                // across two strings would read as a barre.)
                if (Rolls(on, next))
                {
                    pose = new FingerPose { Fret = fret, String = on.String + (next.String - on.String) * u, Press = 1, Placed = 1, Pick = on.Pick + (next.Pick - on.Pick) * u };
                    return;
                }
                pose = new FingerPose
                {
                    Fret = fret + (next.Fret - fret) * along,
                    String = on.String + (next.String - on.String) * u,
                    Press = 1 - lifted,
                    Placed = 1,
                    Passing = Math.Clamp(Math.Abs(next.Fret - fret) * MathF.Min(along, 1 - along), 0, 1),
                    Barre = float.Lerp(on.Across * (1 - lifted), next.Across, u),
                    // (In quick playing a finger keeps close to the strings: the full arc needs a calm change.)
                    Lift = MathF.Sin(MathF.PI * u) * Math.Clamp(Math.Abs(next.String - on.String), 0, 1) * (float)Math.Max(0.2, Calmness(next.Start - on.Start, QuickHop, CalmHop)),
                    Wire = on.Wire + (next.Wire - on.Wire) * u,
                    Light = on.Light + (next.Light - on.Light) * u,
                    Pick = on.Pick + (next.Pick - on.Pick) * u,
                    Flick = flick,
                };
                // A guide finger never leaves its string: it lets up on it, glides and presses again.
                Arrive(next, time, next.Start - on.Start, ref pose);
                return;
            }
            // Nothing to do for a while: it leaves the string and relaxes.
            var relaxed = (float)Ease((time - release) / Relax);
            pose = new FingerPose { Fret = fret, String = on.String, Press = 1 - lifted, Placed = 1 - relaxed, Barre = on.Across * (1 - relaxed), Wire = on.Wire, Light = on.Light, Pick = on.Pick, Flick = flick };
        }
        if (!hasNext) return;
        // From relaxed to its next note.
        ref readonly var to = ref holds[n];
        var placed = (float)Ease((time - (to.Start - Approach)) / Relax);
        if (placed <= pose.Placed) return;
        pose = new FingerPose { Fret = to.Fret, String = to.String, Placed = placed, Barre = to.Across * placed, Wire = to.Wire, Light = to.Light, Pick = to.Pick };
        Arrive(to, time, c >= 0 ? to.Start - holds[c].Start : double.MaxValue, ref pose);
    }

    /// <summary>Whether a finger that leaves <paramref name="on"/> with its shifting hand has a way of its own to
    /// its <paramref name="next"/> note: to another string (a guide finger stays on its string).</summary>
    private static bool OwnWay(in FingerHold on, in FingerHold next) => !on.Guide && Math.Abs(next.String - on.String) >= 0.5f;

    /// <summary>
    /// A pull-off's flick <paramref name="after"/> the finger let go (negative: before), having been down for
    /// <paramref name="down"/>: it loads the string, snaps through as it lets go, and eases back.
    /// </summary>
    private static float Flicking(double after, double down)
    {
        // (A finger only just down has no time to load: it loads as long as it was there.)
        var load = Math.Min(PullLoad, 0.6 * down);
        if (after < 0) return load <= 1e-6 ? 0 : PullLoaded * (float)Ease(1 + after / load);
        var loaded = load <= 1e-6 ? 0 : PullLoaded;
        if (after < PullSnap) return float.Lerp(loaded, 1, (float)Easing.Smooth(after / PullSnap));
        return 1 - (float)Ease((after - PullSnap) / PullBack);
    }

    /// <summary>
    /// A finger comes down on its <paramref name="next"/> note, <paramref name="since"/> its last one: pressed just
    /// before a picked note; a hammer-on (and a tap) cocks over its fret and falls onto the note, as high as there is
    /// time for.
    /// </summary>
    private static void Arrive(in FingerHold next, double time, double since, ref FingerPose pose)
    {
        if (!next.Hammered)
        {
            // (In a hurried shift it comes down as it arrives: pressed by its note all the same.)
            pose.Press = Math.Max(pose.Press, (float)Ease((time - (next.Start - Math.Max(Strike, Lead(next)))) / Strike));
            return;
        }
        var height = (float)Math.Max(0.25, Calmness(since, HammerQuick, HammerCalm));
        var fall = (float)Math.Clamp((time - (next.Start - HammerFall)) / HammerFall, 0, 1);
        var cocked = (float)Ease((time - (next.Start - HammerFall - HammerCock)) / HammerCock);
        // (Falling faster and faster: it strikes the string.)
        pose.Press = Math.Max(pose.Press, fall * fall);
        pose.Raised = height * cocked * (1 - fall * fall);
    }

    /// <summary>How long before its note a finger is at its place: to press it, earlier by its turn in the landing
    /// order (<see cref="FingerHold.Early"/>); a hammer-on to fall on it.</summary>
    private static double Lead(in FingerHold hold) => hold.Hammered ? HammerFall : Strike + hold.Early;

    private static double Ease(double u) => Easing.Smoother(u);
}
