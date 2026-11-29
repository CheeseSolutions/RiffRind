using Fretbuzz.Songs;

namespace Fretbuzz.Game.Hands;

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
    /// <summary>Pulling off: 0 still, 1 at the height of the flick, where the finger plucks its string on its way off it
    /// toward the floor (the higher strings' side).</summary>
    public float Flick;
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
/// (<see cref="Fingering.Picking"/>) move one finger of that hand the same way: onto the neck for them, and back.
/// </summary>
public sealed class HandMotion
{
    /// <summary>A finger comes down this long before its note; a note is held at least this long; a finger stays
    /// planted this long after its note ends; it leaves a place it has no more use for over this long.</summary>
    private const double Strike = 0.035, Touch = 0.04, Planted = 0.6, Relax = 0.3;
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

    /// <summary>Per note: from when its string may rise for a pre-bend, its finger being down (NaN: not pre-bent).</summary>
    public double[] PreBendFrom { get; }

    private readonly record struct Hold(double Start, double End, double Cut, float String, int Fret, int EndFret, int Note, float Across = 0, float Wire = 0, float Pick = 0, double Leave = double.MinValue, float Light = 0, bool PullsOff = false);

    /// <summary>The picking hand on the neck: it leaves the strings at <see cref="Leave"/>, is there by <see cref="Arrive"/>, stays
    /// for the taps <see cref="First"/> to <see cref="Last"/>, starts back at <see cref="Depart"/> and picks again from <see cref="Back"/>.</summary>
    private readonly record struct Visit(double Leave, double Arrive, double Depart, double Back, int First, int Last);

    private readonly Hold[][] _holds = new Hold[4][];
    private readonly Hold[] _taps;
    private readonly Visit[] _visits;
    private readonly double[] _starts, _ends; // every note's start, and the latest end so far (for the presence)
    private readonly HandShift[] _positions;
    private readonly double[] _picks;

    public HandMotion(Note[] notes, Fingering fingering, int[] nextOnString, Picking picking)
    {
        PreBendFrom = new double[notes.Length];
        Array.Fill(PreBendFrom, double.NaN);
        var taps = new List<Hold>();
        // Whether the finger of note i plays, at that moment, a string the hold already lies on (at its fret).
        bool Under(in Hold hold, int i)
        {
            for (var j = i; j < notes.Length && notes[j].Time - notes[i].Time < 0.002; j++)
                if (fingering.Fingers[j] == fingering.Fingers[i] && !fingering.Picking[j] && notes[j].Fret == hold.Fret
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
            if (fingering.Picking[i])
            {
                // The picking hand's tap: its finger stays until the fretting hand's next note on the string (it pulls off to it).
                var next = nextOnString[i];
                var off = next >= 0 && !fingering.Picking[next] ? notes[next].Time : double.MaxValue;
                // (A dead note "tapped" is the pick's edge dragged along the string: a pick scrape.)
                if (note.Fret > 0) taps.Add(new Hold(note.Time, note.Time + Math.Max(note.Sustain, Touch), off, note.String, note.Fret, note.SlideEnd(), i, Pick: note.Has(Technique.Mute) ? 1 : 0, PullsOff: off < double.MaxValue));
                continue;
            }
            var finger = fingering.Fingers[i];
            if (finger is < 1 or > 4) continue;
            var list = holds[finger - 1];
            // Held as long as it sounds, and as long as the fingering keeps it under the notes after it; a harmonic is only touched.
            var harmonic = note.Has(Technique.Harmonic);
            var end = harmonic ? note.Time + 0.12 : Math.Max(note.Time + Math.Max(note.Sustain, Touch), fingering.HeldUntil[i]);
            // A lower note on the string (by another finger, or the open string) wants this finger off it.
            var cut = double.MaxValue;
            var pullsOff = false;
            for (var j = nextOnString[i]; j >= 0; j = nextOnString[j])
            {
                if (fingering.Picking[j]) continue; // a tap further up the string: the finger stays under it
                if (fingering.Fingers[j] == finger) break;
                if (notes[j].Fret >= note.SlideEnd()) continue;
                cut = notes[j].Time;
                // (Pulled off to it: the finger plucks the string as it leaves.)
                pullsOff = notes[j].Has(Technique.PullOff);
                break;
            }
            // (A finger of a held shape lies across all its strings from the start, and is down before its note.)
            float lies = fingering.LiesFrom[i], across = fingering.LiesTo[i] - lies;
            var keeps = kept[finger - 1] >= note.Time - 0.002;
            kept[finger - 1] = Math.Max(keeps ? kept[finger - 1] : double.MinValue, fingering.HeldUntil[i]);
            if (list.Count > 0 && note.Time - list[^1].Start < 0.002)
            {
                // One finger on several notes struck together (a barre): the string furthest from the hand's edge.
                var same = list[^1];
                var far = Math.Min(same.String, note.String);
                list[^1] = same with { End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = Math.Max(same.String + same.Across, note.String) - far };
                continue;
            }
            // Harmonics at one fret on neighbouring strings, one after the other: the finger lies across them and stays.
            if (harmonic && list.Count > 0 && list[^1].Fret == note.Fret && list[^1].EndFret == note.Fret && notes[list[^1].Note].Has(Technique.Harmonic)
                && note.Time - list[^1].End < 1.5 && Math.Abs(note.String - list[^1].String) <= 2 + list[^1].Across)
            {
                var same = list[^1];
                var far = Math.Min(same.String, note.String);
                list[^1] = same with { End = end, Cut = end + 0.05, String = far, Across = Math.Max(same.String + same.Across, note.String) - far };
                continue;
            }
            // Tied to the note before it: the same hold goes on. So does a note at its fret under the barre it holds, and
            // one beside the barre struck together with a string under it: the barre grows (a barre chord strummed in
            // parts is one barre, laid once; a finger that goes over to the next string is not).
            if (list.Count > 0 && list[^1].EndFret == note.Fret && note.Time <= list[^1].End + 0.02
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
                    list.Add(same with { Start = note.Time, End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = reach, Note = i, Leave = double.MinValue });
                else list[^1] = same with { End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), PullsOff = cut < same.Cut ? pullsOff : same.PullsOff, String = far, Across = reach };
                continue;
            }
            // Down before its note, with the rest of its shape: as early as the finger is free of its note before.
            var start = note.Time;
            if (fingering.HeldFrom[i] < start && !harmonic)
                start = list.Count == 0 ? fingering.HeldFrom[i] : Math.Min(start, Math.Max(fingering.HeldFrom[i], Math.Min(list[^1].End, list[^1].Cut) + Strike + Travel(note.Fret - list[^1].EndFret, note.String - list[^1].String)));
            // A pre-bent note: the finger is down first and bends the string up before it is struck (as early as it
            // is free of its note before).
            if (!harmonic && PreBent(note))
            {
                var down = note.Time - PreBendDown;
                start = Math.Min(start, list.Count == 0 ? down
                    : Math.Max(down, Math.Min(list[^1].End, list[^1].Cut) + Strike + Travel(note.Fret - list[^1].EndFret, note.String - list[^1].String)));
                PreBendFrom[i] = start + PreBendAfter;
            }
            // (A harmonic's finger leaves the string at once: it would stop it.)
            list.Add(new Hold(start, end, harmonic ? Math.Min(cut, end + 0.05) : cut, lies, note.Fret, note.SlideEnd(), i, across, Wire: harmonic ? 1 : 0, Light: note.Has(Technique.Mute) ? 1 : 0, PullsOff: pullsOff && !harmonic));
        }
        AddHelpers(holds, notes);
        // A planted finger also lets go when the hand moves on without it: another finger takes a place this one
        // can't stay behind (a higher finger on a lower fret, the same fret under a lower finger's, further than a hand spans).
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
                    while (from[g] < holds[g].Count && holds[g][from[g]].Start <= hold.Start + 0.002) from[g]++;
                    for (var o = from[g]; o < holds[g].Count; o++)
                    {
                        var other = holds[g][o];
                        if (other.Start >= Math.Min(until, cut)) break;
                        // How far ahead the other finger is, as fingers go: where its note starts and where a slide takes it.
                        bool Fits(int fret)
                        {
                            var frets = (fret - hold.EndFret) * Math.Sign(g - f);
                            return frets >= 0 && frets <= Math.Abs(g - f) + 1 && !(frets == 0 && Math.Abs(other.String - hold.String) < 0.5f);
                        }
                        if (Fits(other.Fret) && Fits(other.EndFret)) continue;
                        cut = other.Start - Strike;
                        break;
                    }
                }
                holds[f][h] = hold with { Cut = cut };
            }
        }
        // A planted finger with nothing more to play soon lets go when the playing goes on without it: at the next
        // note struck after its own has ended (it doesn't linger on a fret that is done with).
        for (var f = 0; f < 4; f++)
            for (var h = 0; h < holds[f].Count; h++)
            {
                var hold = holds[f][h];
                if (h + 1 < holds[f].Count && holds[f][h + 1].Start - hold.End <= Idle) continue;
                // (A note left ringing gets a moment to ring.)
                var ring = hold.Note >= 0 && notes[hold.Note].Has(Technique.LetRing) ? hold.Start + 1.0 : 0;
                var after = ChartData.LowerBound(notes, Math.Max(hold.End, ring) - 0.002, static n => n.Time);
                if (after < notes.Length) holds[f][h] = hold with { Cut = Math.Min(hold.Cut, Math.Max(notes[after].Time, hold.Start + Touch)) };
            }
        // The hand moves as one: when it shifts, every finger whose place isn't in the new position lets go at the
        // same moment (after the last note before the shift, in good time for it) and goes along, to hover over its
        // next note. Else each finger would leave for its own note at its own time, and the hand would lurch.
        var positions = fingering.Positions;
        for (var p = 1; p < positions.Length; p++)
        {
            var shift = positions[p];
            if (shift.Fret == positions[p - 1].Fret) continue;
            // (An open string before the shift is time to move in; a far shift takes longer, and a chord left ringing
            // doesn't keep the hand until the last moment.)
            var last = ChartData.LowerBound(notes, shift.Time - 0.002, static n => n.Time) - 1;
            while (last >= 0 && (notes[last].Fret <= 0 || fingering.Picking[last])) last--;
            var lead = Math.Max(ShiftLead, Strike + 0.06 + Travel(shift.Fret - positions[p - 1].Fret, 0));
            var depart = Math.Max(last >= 0 ? notes[last].Time + Touch : double.MinValue, shift.Time - lead);
            if (depart >= shift.Time - Strike) continue; // no time: the fingers go as they can
            for (var f = 0; f < 4; f++)
                {
                    // The finger's last hold before the shift.
                    int lo = 0, hi = holds[f].Count;
                    while (lo < hi)
                    {
                        var mid = (lo + hi) / 2;
                        if (holds[f][mid].Start < shift.Time - 0.002) lo = mid + 1; else hi = mid;
                    }
                    var h = lo - 1;
                    if (h < 0) continue;
                    var hold = holds[f][h];
                    if (Math.Min(hold.Cut, hold.End) < depart - 2) continue;
                    // (Where a slide takes it is where it should be; a finger within a fret of its place stays.)
                    if (hold.End > shift.Time - 0.002 && hold.EndFret != hold.Fret) continue;
                    // (Unless its next note is elsewhere and soon: then it goes with the hand.)
                    var leaves = h + 1 < holds[f].Count && holds[f][h + 1].Fret != hold.EndFret && holds[f][h + 1].Start - shift.Time <= Idle;
                    if (Math.Abs(hold.EndFret - (shift.Fret + f)) <= 1 && !leaves) continue;
                    // (One that has let go already waits where it is: it goes when the hand goes.)
                    // (At the first shift that takes it along: a later one doesn't keep it back.)
                    if (hold.Start < depart) holds[f][h] = hold with { Cut = Math.Min(hold.Cut, depart), Leave = hold.Leave == double.MinValue ? depart : Math.Min(hold.Leave, depart) };
                }
        }
        for (var f = 0; f < 4; f++) _holds[f] = [.. holds[f]];
        _taps = [.. taps];
        _picks = [.. picking.Events.Select(e => e.Time)];
        // The picking hand's visits to the neck: taps with no stroke between them and not long apart are one visit.
        var visits = new List<Visit>();
        for (var first = 0; first < _taps.Length;)
        {
            var last = first;
            while (last + 1 < _taps.Length && _taps[last + 1].Start - _taps[last].End <= Idle
                && ChartData.LowerBound(_picks, _taps[last].Start, static t => t) == ChartData.LowerBound(_picks, _taps[last + 1].Start, static t => t)) last++;
            var stroke = ChartData.LowerBound(_picks, _taps[first].Start, static t => t);
            var before = stroke > 0 ? _picks[stroke - 1] + 0.06 : double.MinValue;
            var after = stroke < _picks.Length ? _picks[stroke] - 0.06 : double.MaxValue;
            var arrive = _taps[first].Start - Strike;
            var leave = Math.Min(Math.Max(before, arrive - 0.4), arrive - 0.08);
            var depart = Math.Min(_taps[last].End, _taps[last].Cut) + 0.03;
            var back = Math.Min(after, depart + 0.4);
            if (back < depart + 0.12) depart = Math.Max(_taps[last].Start + Touch, back - 0.12);
            visits.Add(new Visit(leave, arrive, depart, Math.Max(back, depart + 0.05), first, last));
            first = last + 1;
        }
        _visits = [.. visits];
        _starts = new double[notes.Length];
        _ends = new double[notes.Length];
        var latest = double.MinValue;
        for (var i = 0; i < notes.Length; i++)
        {
            _starts[i] = notes[i].Time;
            _ends[i] = latest = Math.Max(latest, notes[i].Time + notes[i].Sustain);
        }
        _positions = fingering.Positions;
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
        var v = ChartData.LowerBound(_visits, time, static x => x.Back);
        if (v < _visits.Length && time > _visits[v].Leave)
        {
            ref readonly var visit = ref _visits[v];
            Finger(_taps, time, ref pose.Tap);
            ref readonly var first = ref _taps[visit.First];
            ref readonly var last = ref _taps[visit.Last];
            if (time < first.Start) pose.Tap = new FingerPose { Fret = first.Fret, String = first.String, Press = Coming(first, time), Pick = first.Pick };
            else if (time >= visit.Depart) pose.Tap = pose.Tap with { Fret = last.EndFret, String = last.String, Press = pose.Tap.Press * (float)(1 - Ease((time - visit.Depart) / 0.04)), Pick = last.Pick };
            pose.Tap.Placed = (float)Math.Clamp(Ease((time - visit.Leave) / (visit.Arrive - visit.Leave)) * (1 - Ease((time - visit.Depart) / (visit.Back - visit.Depart))), 0, 1);
        }

        // The hand's place: it shifts to each position just before it is needed.
        pose.Position = 1;
        if (_positions.Length > 0)
        {
            var i = Math.Max(0, ChartData.LowerBound(_positions, time + 1e-9, static p => p.Time) - 1);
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
            var coming = ChartData.LowerBound(_starts, time, static t => t);
            var since = coming > 0 ? time - _ends[coming - 1] : double.MaxValue;
            var until = coming < _starts.Length ? _starts[coming] - time : double.MaxValue;
            pose.Presence = (float)Math.Max(1 - Ease((since - Rest) / Fade), 1 - Ease((until - Rest) / Fade));
        }
    }

    private static void Finger(Hold[] holds, double time, ref FingerPose pose)
    {
        pose = default;
        if (holds.Length == 0) return;
        var n = ChartData.LowerBound(holds, time + 1e-9, static h => h.Start); // the next hold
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
                // (It rolls onto the strings its next note adds, or off the ones it leaves, just before that note.)
                if (again && release >= holds[n].Start)
                {
                    var roll = (float)Ease((time - (holds[n].Start - 2 * Strike)) / (2 * Strike));
                    pose.String = float.Lerp(on.String, holds[n].String, roll);
                    pose.Barre = float.Lerp(on.Across, holds[n].Across, roll);
                }
                return;
            }
            var lifted = (float)Ease((time - release) / 0.04);
            // Let go for a pull-off: it flicks off the string toward the floor, plucking it.
            var flick = on.PullsOff && on.Cut <= release + 1e-6 ? Flicking(time - release) : 0;
            // (Let go early, it stays over its place until the hand leaves.)
            var leave = Math.Max(release, hasNext ? Math.Min(on.Leave, holds[n].Start - Strike - 0.05) : release);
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
                var available = next.Start - Strike - release;
                var travel = Math.Max(0.02, Math.Min(Math.Max(Travel(next.Fret - on.EndFret, next.String - on.String), Math.Min(0.7 * available, 0.15)), available));
                var u = (float)Ease((time - release) / travel);
                pose = new FingerPose
                {
                    Fret = fret + (next.Fret - fret) * u,
                    String = on.String + (next.String - on.String) * u,
                    Press = Math.Max(1 - lifted, Coming(next, time)),
                    Placed = 1,
                    Barre = float.Lerp(on.Across, next.Across, u),
                    // (In quick playing a finger keeps close to the strings: the full arc needs a calm change.)
                    Lift = MathF.Sin(MathF.PI * u) * Math.Clamp(Math.Abs(next.String - on.String), 0, 1) * (float)Math.Clamp((next.Start - on.Start - QuickHop) / (CalmHop - QuickHop), 0.2, 1),
                    Wire = on.Wire + (next.Wire - on.Wire) * u,
                    Light = on.Light + (next.Light - on.Light) * u,
                    Pick = on.Pick + (next.Pick - on.Pick) * u,
                    Flick = flick,
                };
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
        pose = new FingerPose { Fret = to.Fret, String = to.String, Press = Coming(to, time), Placed = placed, Barre = to.Across * placed, Wire = to.Wire, Light = to.Light, Pick = to.Pick };
    }

    /// <summary>At most this many fingers help a bend, and they are free this long around it.</summary>
    private const int Helpers = 2;
    private const double HelperBefore = 0.25, HelperAfter = 0.15;

    /// <summary>How wide a fingertip's place on a string is (mm): fingers side by side behind one fret wire need this
    /// much of the fret's space each.</summary>
    private const double FingerRoom = 10.5, ScaleLength = 648;

    /// <summary>How many fingertips fit side by side in fret <paramref name="fret"/>'s space of a real neck (25.5"):
    /// two up to the 10th fret, three up to the 3rd.</summary>
    internal static int Room(int fret) =>
        Math.Max(1, (int)(ScaleLength * (Math.Pow(2, -(fret - 1) / 12.0) - Math.Pow(2, -fret / 12.0)) / FingerRoom));

    /// <summary>
    /// Helper fingers: a bend by the middle, ring or little finger is pushed by the fingers below it as well, on the
    /// same string, as players do (more strength, more control): right behind the bending finger in its own fret
    /// where the fret has room for them (<see cref="Room"/>: the fingers close together push best), else a fret
    /// lower. Only fingers that have nothing else to do around the bend help (the next free one down, then the one
    /// below it); they press and let go with the bending finger, and go with the string (the highway pushes every
    /// finger on it).
    /// </summary>
    private static void AddHelpers(List<Hold>[] holds, Note[] notes)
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
                    if (there >= Room(fret)) (fret, there) = (fret - 1, 0);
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
    private static bool PreBent(in Note note) => note.Bend is { Length: > 0 } bend && bend[0].Time <= note.Time + 1e-3 && bend[0].Semitones > 0;

    /// <summary>How long a pull-off's flick takes: out across the string and back off it.</summary>
    private const double FlickTime = 0.09;

    /// <summary>A pull-off's flick <paramref name="after"/> the finger let go: quickly out, slowly back.</summary>
    private static float Flicking(double after) =>
        after is < 0 or > FlickTime ? 0 : (float)Math.Sin(Math.PI * Math.Pow(after / FlickTime, 0.6));

    /// <summary>A finger comes down on its note just before it.</summary>
    private static float Coming(in Hold next, double time) => (float)Ease((time - (next.Start - Strike)) / Strike);

    private static double Ease(double u) => Easing.Smoother(u);
}

file static class NoteSlides
{
    /// <summary>The fret a note ends on: where it slides to, else its own.</summary>
    public static int SlideEnd(this in Note note) => note.SlideTarget > 0 ? note.SlideTarget : note.Fret;
}
