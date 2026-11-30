using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>Where one fretting finger is at a moment (<see cref="HandMotion.At"/>).</summary>
public struct FingerPose
{
    /// <summary>The fret it is at (fractional while it slides or travels) and the string (fractional while it travels).</summary>
    public float Fret, String;
    /// <summary>0: off the string, 1: pressing.</summary>
    public float Press;
    /// <summary>0: nowhere to be (it hangs where a relaxed hand has it), 1: at <see cref="Fret"/> and <see cref="String"/>.</summary>
    public float Placed;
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
}

/// <summary>The fretting hand at a moment: index to pinky, and how much of the hand there is (it fades out in rests).</summary>
public struct HandPose
{
    public FingerPose Index, Middle, Ring, Pinky;
    /// <summary>The index finger's fret where the hand rests (fractional while it shifts).</summary>
    public float Position;
    /// <summary>0: gone (a long rest), 1: there.</summary>
    public float Presence;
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
/// How the fretting hand moves through a chart, from its <see cref="Fingering"/>: built once per track, asked per
/// frame (<see cref="At"/> allocates nothing). What it knows of playing:
/// a finger is on its place a moment before its note and presses it at the note; it travels there at a speed a hand
/// has (longer for further), as early as it is free (it prepares); it stays down after its note until it is needed
/// elsewhere (the same note again: it never lifts), a lower note on its string wants it off, or a while has passed with nothing coming; it goes along with its note's slide;
/// with nothing to do for a while it hangs relaxed. In long rests the hand fades out. The picking hand's taps
/// (<see cref="Fingering.Tapped"/>) move one finger of that hand the same way: onto the neck for them, and back.
/// </summary>
public sealed class HandMotion
{
    /// <summary>A finger comes down this long before its note; a note is held at least this long; a finger stays
    /// planted this long after its note ends; it leaves a place it has no more use for over this long.</summary>
    private const double Strike = 0.035, Touch = 0.04, Planted = 0.6, Relax = 0.3;
    /// <summary>A finger with time to spare goes to its next note calmly: over this many times the quickest it could
    /// (at least and at most this long), and is over its place this long before it comes down. Until it has to set off
    /// it stays low over the place it let go of: no dash and wait.</summary>
    private const double CalmTravel = 2.2, CalmAtLeast = 0.12, CalmAtMost = 0.4, Prepared = 0.1;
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
    private const double QuickHop = 0.2, CalmHop = 0.5;
    /// <summary>A finger with nothing to play for this long relaxes, and goes to its next place this long before the note.</summary>
    private const double Idle = 1.0, Approach = 0.5;
    /// <summary>The hand fades out when nothing is played for this long, over this long.</summary>
    private const double Rest = 2.0, Fade = 0.5;
    /// <summary>A hand that shifts lets go of what it holds this long before it has to be there, at the earliest.</summary>
    private const double ShiftLead = 0.3;
    /// <summary>A pre-bent note: its finger is down this long before the note at the latest, and bends the string up
    /// after it is down (the highway draws the string rising from <see cref="PreBendFrom"/>).</summary>
    public const double PreBendDown = 0.42, PreBendAfter = 0.05;
    /// <summary>A harmonic is touched this long and the finger leaves the string this long after (it would stop it);
    /// harmonics at one fret closer than <see cref="HarmonicRun"/> are one finger lying across them.</summary>
    private const double HarmonicTouch = 0.12, HarmonicLeave = 0.05, HarmonicRun = 1.5;
    /// <summary>A note at the hold's fret this soon after it ends is tied on (the finger never lifted).</summary>
    private const double TieGap = 0.02;
    /// <summary>A note left ringing keeps its finger this long at least.</summary>
    private const double LetRingMoment = 1.0;
    /// <summary>A shift starts this long more than a finger's strike and travel; holds ended this long before the
    /// fingers set off are not taken along.</summary>
    private const double ShiftSettle = 0.06, LongGone = 2;
    /// <summary>The picking hand's visit to the neck: clear of a stroke by this long; travelling there or back this
    /// long at most; off the strings this long before it arrives at the latest; lingers this long after its last tap;
    /// a visit back takes this long at least, and is back this long after it departs at the earliest.</summary>
    private const double PickClear = 0.06, VisitTravel = 0.4, VisitLeaveBy = 0.08, VisitLinger = 0.03, VisitQuickest = 0.12, VisitBackAtLeast = 0.05;

    /// <summary>Per note: from when its string may rise for a pre-bend, its finger being down (NaN: not pre-bent).</summary>
    public double[] PreBendFrom { get; }

    private readonly record struct Hold(double Start, double End, double Cut, float String, int Fret, int EndFret, int Note, float Across = 0, float Wire = 0, float Pick = 0, double Leave = double.MinValue, float Light = 0, bool PullsOff = false, bool Hammered = false);

    /// <summary>The picking hand on the neck: it leaves the strings at <see cref="Leave"/>, is there by <see cref="Arrive"/>, stays
    /// for the taps <see cref="First"/> to <see cref="Last"/>, starts back at <see cref="Depart"/> and picks again from <see cref="Back"/>.</summary>
    private readonly record struct Visit(double Leave, double Arrive, double Depart, double Back, int First, int Last);

    private readonly Hold[][] _holds = new Hold[4][];
    private readonly Hold[] _taps;
    private readonly Visit[] _visits;
    private readonly double[] _starts, _ends; // every note's start, and the latest end so far (for the presence)
    private readonly HandShift[] _positions;
    private readonly double[] _picks;

    public HandMotion(GuitarNote[] notes, Fingering fingering, int[] nextOnString, Picking picking)
    {
        PreBendFrom = new double[notes.Length];
        Array.Fill(PreBendFrom, double.NaN);
        var (holds, taps) = CollectHolds(notes, fingering, nextOnString, PreBendFrom);
        AddHelpers(holds, notes);
        LetGoBehindOthers(holds, fingering.Reach);
        LetGoWhenDone(holds, notes);
        ShiftTogether(holds, notes, fingering);
        for (var f = 0; f < 4; f++) _holds[f] = [.. holds[f]];
        _taps = [.. taps];
        _picks = [.. picking.Events.Select(e => e.Time)];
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
    /// Every finger's holds in time order, from the fingering: a hold per note, or one going on over several (a barre,
    /// a tie, harmonics in a row); when each comes down, when it ends and what cuts it short (a lower note on its
    /// string). Also the picking hand's taps, and per pre-bent note when its string may rise (<paramref name="preBendFrom"/>).
    /// </summary>
    private static (List<Hold>[] Holds, List<Hold> Taps) CollectHolds(GuitarNote[] notes, Fingering fingering, int[] nextOnString, double[] preBendFrom)
    {
        var taps = new List<Hold>();
        // Whether the finger of note i plays, at that moment, a string the hold already lies on (at its fret).
        bool Under(in Hold hold, int i)
        {
            var fingers = fingering.Fingers;
            var tapped = fingering.Tapped;
            for (var j = i; j < notes.Length && notes[j].Time - notes[i].Time < GuitarChart.Together; j++)
                if (fingers[j] == fingers[i] && !tapped[j] && notes[j].Fret == hold.Fret
                    && notes[j].String >= hold.String - 0.5f && notes[j].String <= hold.String + hold.Across + 0.5f) return true;
            return false;
        }
        var holds = new List<Hold>[4];
        // Per finger: until when the fingering keeps its current hold down (a held shape, a note left ringing).
        Span<double> kept = stackalloc double[4];
        for (var f = 0; f < 4; f++) (holds[f], kept[f]) = ([], double.MinValue);
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            if (fingering.Tapped[i])
            {
                // The picking hand's tap: its finger stays until the fretting hand's next note on the string (it pulls off to it).
                var next = nextOnString[i];
                var off = next >= 0 && !fingering.Tapped[next] ? notes[next].Time : double.MaxValue;
                // (A dead note "tapped" is the pick's edge dragged along the string: a pick scrape.)
                if (note.Fret > 0) taps.Add(new Hold(note.Time, note.Time + Math.Max(note.Sustain, Touch), off, note.String, note.Fret, note.SlideEnd(), i, Pick: note.Has(Technique.Mute) ? 1 : 0, PullsOff: off < double.MaxValue, Hammered: !note.Has(Technique.Mute)));
                continue;
            }
            var finger = fingering.Fingers[i];
            if (finger is < 1 or > 4) continue;
            var list = holds[finger - 1];
            // Held as long as it sounds, and as long as the fingering keeps it under the notes after it; a harmonic is only touched.
            var harmonic = note.Has(Technique.Harmonic);
            var end = harmonic ? note.Time + HarmonicTouch : Math.Max(note.Time + Math.Max(note.Sustain, Touch), fingering.HeldUntil[i]);
            // A lower note on the string (by another finger, or the open string) wants this finger off it.
            var cut = double.MaxValue;
            var pullsOff = false;
            for (var j = nextOnString[i]; j >= 0; j = nextOnString[j])
            {
                if (fingering.Tapped[j]) continue; // a tap further up the string: the finger stays under it
                if (fingering.Fingers[j] == finger) break;
                if (notes[j].Fret >= note.SlideEnd()) continue;
                cut = notes[j].Time;
                // (Pulled off to it: the finger plucks the string as it leaves.)
                pullsOff = notes[j].Has(Technique.PullOff);
                break;
            }
            // (A finger of a held shape lies across all its strings from the start, and is down before its note.)
            float lies = fingering.LiesFrom[i], across = fingering.LiesTo[i] - lies;
            var keeps = kept[finger - 1] >= note.Time - GuitarChart.Together;
            kept[finger - 1] = Math.Max(keeps ? kept[finger - 1] : double.MinValue, fingering.HeldUntil[i]);
            if (list.Count > 0 && note.Time - list[^1].Start < GuitarChart.Together)
            {
                // One finger on several notes struck together (a barre): the string furthest from the hand's edge.
                var same = list[^1];
                var far = Math.Min(same.String, note.String);
                list[^1] = same with { End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = Math.Max(same.String + same.Across, note.String) - far };
                continue;
            }
            // Harmonics at one fret on neighbouring strings, one after the other: the finger lies across them and stays.
            if (harmonic && list.Count > 0 && list[^1].Fret == note.Fret && list[^1].EndFret == note.Fret && notes[list[^1].Note].Has(Technique.Harmonic)
                && note.Time - list[^1].End < HarmonicRun && Math.Abs(note.String - list[^1].String) <= 2 + list[^1].Across)
            {
                var same = list[^1];
                var far = Math.Min(same.String, note.String);
                list[^1] = same with { End = end, Cut = end + HarmonicLeave, String = far, Across = Math.Max(same.String + same.Across, note.String) - far };
                continue;
            }
            // Tied to the note before it: the same hold goes on. So does a note at its fret under the barre it holds, and
            // one beside the barre struck together with a string under it: the barre grows (a barre chord strummed in
            // parts is one barre, laid once; a finger that goes over to the next string is not).
            if (list.Count > 0 && list[^1].EndFret == note.Fret && note.Time <= list[^1].End + TieGap
                && note.SlideTarget <= 0 && list[^1].EndFret == list[^1].Fret && (note.Has(Technique.Mute) ? 1f : 0f) == list[^1].Light
                && (Math.Abs(list[^1].String - note.String) < 0.5f || (!harmonic && list[^1].Wire == 0 && (keeps || Under(list[^1], i)))))
            {
                // (Also a note at its fret on another string while the fingering keeps the finger down: it can only lie
                // across both. It lies down on that string for this note, not from the hold's start: until then the
                // string may have played something lower.)
                var same = list[^1];
                var far = Math.Min(same.String, lies);
                var reach = Math.Max(same.String + same.Across, lies + across) - far;
                if (Math.Abs(same.String - note.String) >= 0.5f && !Under(same, i) && (far < same.String - 0.5f || reach > same.Across + 0.5f))
                    list.Add(same with { Start = note.Time, End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = reach, Note = i, Leave = double.MinValue, Hammered = false });
                else list[^1] = same with { End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = reach };
                continue;
            }
            // Down before its note, with the rest of its shape: as early as the finger is free of its note before.
            var start = note.Time;
            if (fingering.HeldFrom[i] < start && !harmonic)
                start = list.Count == 0 ? fingering.HeldFrom[i] : Math.Min(start, Math.Max(fingering.HeldFrom[i], Math.Min(list[^1].End, list[^1].Cut) + Strike + Travel(note.Fret - list[^1].EndFret, note.String - list[^1].String)));
            // A pre-bent note: the finger is down first and bends the string up before it is struck (as early as it
            // is free of its note before).
            if (!harmonic && note.PreBent)
            {
                var down = note.Time - PreBendDown;
                start = Math.Min(start, list.Count == 0 ? down
                    : Math.Max(down, Math.Min(list[^1].End, list[^1].Cut) + Strike + Travel(note.Fret - list[^1].EndFret, note.String - list[^1].String)));
                preBendFrom[i] = start + PreBendAfter;
            }
            // (A harmonic's finger leaves the string at once: it would stop it.)
            list.Add(new Hold(start, end, harmonic ? Math.Min(cut, end + HarmonicLeave) : cut, lies, note.Fret, note.SlideEnd(), i, across, Wire: harmonic ? 1 : 0, Light: note.Has(Technique.Mute) ? 1 : 0, PullsOff: pullsOff && !harmonic, Hammered: note.Has(Technique.HammerOn) && !harmonic && start == note.Time));
        }
        return (holds, taps);
    }

    /// <summary>
    /// A planted finger also lets go when the hand moves on without it: another finger takes a place this one can't
    /// stay behind (a higher finger on a lower fret, the same fret under a lower finger's, further than a hand spans).
    /// </summary>
    private static void LetGoBehindOthers(List<Hold>[] holds, HandReach reach)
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
                        // How far ahead the other finger is, as fingers go: where its note starts and where a slide takes it.
                        // (Fingers are 0–3 here: their order and how far apart is what counts.)
                        bool Fits(int fret) => FretHand.Fits(hold.EndFret, f, fret, g, reach) && !(fret == hold.EndFret && Math.Abs(other.String - hold.String) < 0.5f);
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
    private static void LetGoWhenDone(List<Hold>[] holds, GuitarNote[] notes)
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
    private static void ShiftTogether(List<Hold>[] holds, GuitarNote[] notes, Fingering fingering)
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
                    // (One that has let go already waits where it is: it goes when the hand goes.)
                    // (At the first shift that takes it along: a later one doesn't keep it back.)
                    if (hold.Start < depart) holds[f][h] = hold with { Cut = Math.Min(hold.Cut, depart), Leave = hold.Leave == double.MinValue ? depart : Math.Min(hold.Leave, depart) };
                }
        }
    }

    /// <summary>
    /// The picking hand's visits to the neck: taps with no stroke between them and not long apart are one visit. It
    /// leaves the strings after the stroke before (clear of it), and is back in time for the stroke after.
    /// </summary>
    private static Visit[] Visits(Hold[] taps, double[] picks)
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
            var depart = Math.Min(taps[last].End, taps[last].Cut) + VisitLinger;
            var back = Math.Min(after, depart + VisitTravel);
            if (back < depart + VisitQuickest) depart = Math.Max(taps[last].Start + Touch, back - VisitQuickest);
            visits.Add(new Visit(leave, arrive, depart, Math.Max(back, depart + VisitBackAtLeast), first, last));
            first = last + 1;
        }
        return [.. visits];
    }

    /// <summary>How long a finger takes from one place to another: longer for further, as a hand moves.</summary>
    // (To another string a finger lifts off and comes down again: that takes longer than moving along one.)
    private static double Travel(float frets, float strings) =>
        Math.Clamp(0.05 + 0.03 * Math.Abs(frets) + 0.015 * Math.Abs(strings) + 0.07 * Math.Min(1, Math.Abs(strings)), 0.05, 0.45);

    /// <summary>The hand at <paramref name="time"/>.</summary>
    public void At(double time, ref HandPose pose)
    {
        for (var f = 0; f < 4; f++) Finger(_holds[f], time, ref pose[f]);
        // The picking hand on the neck: there for a whole visit, one smooth way there and one back.
        pose.Tap = default;
        var v = GuitarChart.LowerBound(_visits, time, static x => x.Back);
        if (v < _visits.Length && time > _visits[v].Leave)
        {
            ref readonly var visit = ref _visits[v];
            Finger(_taps, time, ref pose.Tap);
            ref readonly var first = ref _taps[visit.First];
            ref readonly var last = ref _taps[visit.Last];
            if (time < first.Start) pose.Tap = new FingerPose { Fret = first.Fret, String = first.String, Pick = first.Pick };
            if (time < first.Start) Arrive(first, time, double.MaxValue, ref pose.Tap);
            else if (time >= visit.Depart) pose.Tap = pose.Tap with { Fret = last.EndFret, String = last.String, Press = pose.Tap.Press * (float)(1 - Ease((time - visit.Depart) / 0.04)), Pick = last.Pick };
            pose.Tap.Placed = (float)Math.Clamp(Ease((time - visit.Leave) / (visit.Arrive - visit.Leave)) * (1 - Ease((time - visit.Depart) / (visit.Back - visit.Depart))), 0, 1);
        }

        // The hand's place: it shifts to each position just before it is needed.
        pose.Position = 1;
        if (_positions.Length > 0)
        {
            var i = Math.Max(0, GuitarChart.LowerBound(_positions, time + 1e-9, static p => p.Time) - 1);
            pose.Position = _positions[i].Fret;
            if (i + 1 < _positions.Length && time >= _positions[i].Time)
            {
                var next = _positions[i + 1];
                // With time to spare the hand is there before its fingers go to their places; else it arrives with the note.
                var gap = next.Time - _positions[i].Time;
                var span = Math.Min(Math.Clamp(0.1 + 0.05 * Math.Abs(next.Fret - _positions[i].Fret), 0.15, 0.6), gap);
                var early = Math.Clamp(gap - span - 0.3, 0, Approach + 0.1);
                pose.Position += (next.Fret - _positions[i].Fret) * (float)Ease((time - (next.Time - early - span)) / Math.Max(1e-6, span));
            }
        }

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

    private static void Finger(Hold[] holds, double time, ref FingerPose pose)
    {
        pose = default;
        if (holds.Length == 0) return;
        var n = GuitarChart.LowerBound(holds, time + 1e-9, static h => h.Start); // the next hold
        var c = n - 1;                                                         // the one it is on, or was on last
        var hasNext = n < holds.Length;
        if (c >= 0)
        {
            ref readonly var on = ref holds[c];
            // It lets go when a lower note wants the string, when it has to leave for its next note, or after a while.
            // (With its next note coming soon it stays down until it leaves for it; the same note again: it never lifts.)
            var soon = hasNext && holds[n].Start - on.End <= Idle;
            var release = Math.Min(on.Cut, soon ? double.MaxValue : on.End + Planted);
            var again = false;
            if (hasNext)
            {
                ref readonly var next = ref holds[n];
                // (The same place again, or the same fret with more or fewer strings under the finger: it stays down.)
                again = next.Fret == on.EndFret && next.Wire == on.Wire && next.Light == on.Light
                    && next.String <= on.String + on.Across + 0.5f && on.String <= next.String + next.Across + 0.5f;
                release = Math.Min(release, again ? next.Start : next.Start - Strike - Travel(next.Fret - on.EndFret, next.String - on.String));
            }
            // (Rushed to its next note, it is off this one sooner: half a touch.)
            var rushed = hasNext && holds[n].Start - Strike - (on.Start + Touch) < Travel(holds[n].Fret - on.EndFret, holds[n].String - on.String);
            release = Math.Max(release, on.Start + (rushed ? Touch / 2 : Touch));
            var slid = on.EndFret == on.Fret ? 0 : (float)Easing.Slide((time - on.Start) / Math.Max(1e-3, on.End - on.Start));
            var fret = on.Fret + (on.EndFret - on.Fret) * slid;
            if (time < release)
            {
                pose = new FingerPose { Fret = fret, String = on.String, Press = 1, Placed = 1, Barre = on.Across, Wire = on.Wire, Light = on.Light, Pick = on.Pick };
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
            // Let go for a pull-off: it flicks off the string toward the floor, plucking it.
            var flick = on.PullsOff && on.Cut <= release + 1e-6 ? Flicking(time - release, release - on.Start) : 0;
            // (Let go early, it stays over its place until the hand leaves, or until it has to set off for its next
            // note going calmly.)
            var leave = Math.Max(release, hasNext ? Math.Min(on.Leave, holds[n].Start - Strike - 0.05) : release);
            // (A finger of a shifting hand goes when the hand does.)
            if (hasNext && holds[n].Start - leave <= Idle && on.Leave == double.MinValue)
            {
                var quickest = Travel(holds[n].Fret - on.EndFret, holds[n].String - on.String);
                var calm = Math.Clamp(CalmTravel * quickest, CalmAtLeast, CalmAtMost);
                leave = Math.Max(leave, holds[n].Start - (holds[n].Hammered ? HammerFall : Strike) - Prepared - calm);
            }
            if (hasNext && holds[n].Start - leave <= Idle && time < leave)
            {
                pose = new FingerPose { Fret = fret, String = on.String, Press = 1 - lifted, Placed = 1, Barre = on.Across * (1 - lifted), Wire = on.Wire, Light = on.Light, Pick = on.Pick, Flick = flick };
                return;
            }
            if (hasNext && holds[n].Start - leave <= Idle)
            {
                release = leave;
                // On its way to the next note, then waiting over it: it prepares.
                ref readonly var next = ref holds[n];
                // (With more time than it needs it takes most of it, up to a calm move's length: no dash and wait.)
                var available = next.Start - (next.Hammered ? HammerFall : Strike) - release;
                var quickest = Travel(next.Fret - on.EndFret, next.String - on.String);
                var travel = Math.Max(0.02, Math.Min(Math.Max(quickest, Math.Min(available - Prepared, Math.Clamp(CalmTravel * quickest, CalmAtLeast, CalmAtMost))), available));
                var u = (float)Ease((time - release) / travel);
                pose = new FingerPose
                {
                    Fret = fret + (next.Fret - fret) * u,
                    String = on.String + (next.String - on.String) * u,
                    Press = 1 - lifted,
                    Placed = 1,
                    Barre = float.Lerp(on.Across, next.Across, u),
                    // (In quick playing a finger keeps close to the strings: the full arc needs a calm change.)
                    Lift = MathF.Sin(MathF.PI * u) * Math.Clamp(Math.Abs(next.String - on.String), 0, 1) * (float)Math.Clamp((next.Start - on.Start - QuickHop) / (CalmHop - QuickHop), 0.2, 1),
                    Wire = on.Wire + (next.Wire - on.Wire) * u,
                    Light = on.Light + (next.Light - on.Light) * u,
                    Pick = on.Pick + (next.Pick - on.Pick) * u,
                    Flick = flick,
                };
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

    /// <summary>At most this many fingers help a bend, and they are free this long around it.</summary>
    private const int Helpers = 2;
    private const double HelperBefore = 0.25, HelperAfter = 0.15;

    /// <summary>How wide a fingertip's place on a string is (mm): fingers side by side behind one fret wire need this
    /// much of the fret's space each.</summary>
    /// <summary>
    /// Helper fingers: a bend by the middle, ring or little finger is pushed by the fingers below it as well, on the
    /// same string, as players do (more strength, more control): right behind the bending finger in its own fret
    /// where the fret has room for them (<see cref="RealNeck.Fingertips"/>: the fingers close together push best), else a fret
    /// lower. Only fingers that have nothing else to do around the bend help (the next free one down, then the one
    /// below it); they press and let go with the bending finger, and go with the string (the highway pushes every
    /// finger on it).
    /// </summary>
    private static void AddHelpers(List<Hold>[] holds, GuitarNote[] notes)
    {
        bool Free(List<Hold> list, double from, double to)
        {
            foreach (var other in list)
                if (other.Start - 0.1 < to && Math.Min(other.End, other.Cut) > from) return false;
            return true;
        }
        for (var f = 1; f < 4; f++)
        {
            // (Over the holds as they were: helpers added below aren't helped in turn.)
            var count = holds[f].Count;
            for (var h = 0; h < count; h++)
            {
                var hold = holds[f][h];
                if (hold.Note < 0 || hold.Wire > 0 || hold.Light > 0 || hold.EndFret != hold.Fret || hold.Across > 0.5f || notes[hold.Note].MaxBend <= 0) continue;
                var end = Math.Min(hold.End, hold.Cut);
                int helped = 0, fret = hold.Fret, there = 1;
                for (var g = f - 1; g >= 0 && helped < Helpers; g--)
                {
                    if (there >= RealNeck.Fingertips(fret)) (fret, there) = (fret - 1, 0);
                    there++;
                    if (fret < 1 || !Free(holds[g], hold.Start - HelperBefore, end + HelperAfter)) break;
                    var at = 0;
                    while (at < holds[g].Count && holds[g][at].Start <= hold.Start) at++;
                    holds[g].Insert(at, new Hold(hold.Start, hold.End, hold.Cut, hold.String, fret, fret, hold.Note));
                    helped++;
                }
            }
        }
    }

    /// <summary>Whether a note is struck already bent (its bend's first point is at its attack).</summary>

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
    private static void Arrive(in Hold next, double time, double since, ref FingerPose pose)
    {
        if (!next.Hammered)
        {
            pose.Press = Math.Max(pose.Press, (float)Ease((time - (next.Start - Strike)) / Strike));
            return;
        }
        var height = (float)Math.Clamp((since - HammerQuick) / (HammerCalm - HammerQuick), 0.25, 1);
        var fall = (float)Math.Clamp((time - (next.Start - HammerFall)) / HammerFall, 0, 1);
        var cocked = (float)Ease((time - (next.Start - HammerFall - HammerCock)) / HammerCock);
        // (Falling faster and faster: it strikes the string.)
        pose.Press = Math.Max(pose.Press, fall * fall);
        pose.Raised = height * cocked * (1 - fall * fall);
    }

    private static double Ease(double u) => Easing.Smoother(u);
}

file static class NoteSlides
{
    /// <summary>The fret a note ends on: where it slides to, else its own.</summary>
    public static int SlideEnd(this in GuitarNote note) => note.SlideTarget > 0 ? note.SlideTarget : note.Fret;
}
