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
    /// <summary>The chart note it holds while it presses (its bend moves the finger with the string), else −1.</summary>
    public int Note;
    /// <summary>How many strings further toward the hand's side the finger lies across (a barre), 0: only its tip presses.</summary>
    public float Barre;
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
    public ref FingerPose this[int finger] => ref System.Runtime.CompilerServices.Unsafe.Add(ref Index, finger);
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
    /// <summary>A finger with nothing to play for this long relaxes, and goes to its next place this long before the note.</summary>
    private const double Idle = 1.0, Approach = 0.5;
    /// <summary>The hand fades out when nothing is played for this long, over this long.</summary>
    private const double Rest = 2.0, Fade = 0.5;

    private readonly record struct Hold(double Start, double End, double Cut, float String, int Fret, int EndFret, int Note, float Across = 0);

    private readonly Hold[][] _holds = new Hold[4][];
    private readonly Hold[] _taps;
    private readonly double[] _starts, _ends; // every note's start, and the latest end so far (for the presence)
    private readonly HandShift[] _positions;
    private readonly double[] _picks;

    public HandMotion(Note[] notes, Fingering fingering, int[] nextOnString, Picking picking)
    {
        var taps = new List<Hold>();
        var holds = new List<Hold>[4];
        for (var f = 0; f < 4; f++) holds[f] = [];
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            if (fingering.Picking[i])
            {
                // The picking hand's tap: its finger stays until the fretting hand's next note on the string (it pulls off to it).
                var next = nextOnString[i];
                var off = next >= 0 && !fingering.Picking[next] ? notes[next].Time : double.MaxValue;
                if (note.Fret > 0) taps.Add(new Hold(note.Time, note.Time + Math.Max(note.Sustain, Touch), off, note.String, note.Fret, note.SlideEnd(), i));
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
            for (var j = nextOnString[i]; j >= 0; j = nextOnString[j])
            {
                if (fingering.Fingers[j] == finger && !fingering.Picking[j]) break;
                if (notes[j].Fret >= note.SlideEnd() && !fingering.Picking[j]) continue;
                if (!fingering.Picking[j]) cut = notes[j].Time;
                break;
            }
            if (list.Count > 0 && note.Time - list[^1].Start < 0.002)
            {
                // One finger on several notes struck together (a barre): the string furthest from the hand's edge.
                var same = list[^1];
                var far = Math.Min(same.String, note.String);
                list[^1] = same with { End = Math.Max(same.End, end), Cut = Math.Min(same.Cut, cut), String = far, Across = Math.Max(same.String + same.Across, note.String) - far };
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
            // Tied to the note before it: the same hold goes on.
            if (list.Count > 0 && list[^1].EndFret == note.Fret && Math.Abs(list[^1].String - note.String) < 0.5f && note.Time <= list[^1].End + 0.02
                && note.SlideTarget <= 0 && list[^1].EndFret == list[^1].Fret)
            {
                list[^1] = list[^1] with { End = Math.Max(list[^1].End, end), Cut = Math.Min(list[^1].Cut, cut) };
                continue;
            }
            // (A harmonic's finger leaves the string at once: it would stop it.)
            list.Add(new Hold(note.Time, end, harmonic ? Math.Min(cut, end + 0.05) : cut, note.String, note.Fret, note.SlideEnd(), i));
        }
        // A planted finger also lets go when the hand moves on without it: another finger takes a place this one
        // can't stay behind (a higher finger on a lower fret, the same fret under a lower finger's, further than a hand spans).
        for (var f = 0; f < 4; f++)
            for (var h = 0; h < holds[f].Count; h++)
            {
                var hold = holds[f][h];
                var until = h + 1 < holds[f].Count ? holds[f][h + 1].Start : double.MaxValue;
                var cut = hold.Cut;
                for (var g = 0; g < 4; g++)
                {
                    if (g == f) continue;
                    foreach (var other in holds[g])
                    {
                        if (other.Start <= hold.Start + 0.002) continue;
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
        for (var f = 0; f < 4; f++) _holds[f] = [.. holds[f]];
        _taps = [.. taps];
        _starts = new double[notes.Length];
        _ends = new double[notes.Length];
        var latest = double.MinValue;
        for (var i = 0; i < notes.Length; i++)
        {
            _starts[i] = notes[i].Time;
            _ends[i] = latest = Math.Max(latest, notes[i].Time + notes[i].Sustain);
        }
        _positions = fingering.Positions;
        _picks = [.. picking.Events.Select(e => e.Time)];
    }

    /// <summary>How long a finger takes from one place to another: longer for further, as a hand moves.</summary>
    private static double Travel(float frets, float strings) => Math.Clamp(0.05 + 0.03 * Math.Abs(frets) + 0.015 * Math.Abs(strings), 0.05, 0.28);

    /// <summary>The hand at <paramref name="time"/>.</summary>
    public void At(double time, ref HandPose pose)
    {
        for (var f = 0; f < 4; f++) Finger(_holds[f], time, ref pose[f]);
        Finger(_taps, time, ref pose.Tap);
        // The picking hand is back at the strings for its next stroke (a tap still sounding comes first).
        if (pose.Tap.Placed > 0 && pose.Tap.Note < 0)
        {
            var stroke = ChartData.LowerBound(_picks, time, static t => t);
            if (stroke < _picks.Length)
            {
                var free = (float)Ease((_picks[stroke] - time - 0.04) / 0.2);
                pose.Tap.Placed = Math.Min(pose.Tap.Placed, free);
                pose.Tap.Press = Math.Min(pose.Tap.Press, free);
            }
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
        pose = new FingerPose { Note = -1 };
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
            if (hasNext)
            {
                ref readonly var next = ref holds[n];
                var again = next.Fret == on.EndFret && Math.Abs(next.String - on.String) < 0.5f;
                release = Math.Min(release, again ? next.Start : next.Start - Strike - Travel(next.Fret - on.EndFret, next.String - on.String));
            }
            release = Math.Max(release, on.Start + Touch);
            var slid = on.EndFret == on.Fret ? 0 : (float)Slide((time - on.Start) / Math.Max(1e-3, on.End - on.Start));
            var fret = on.Fret + (on.EndFret - on.Fret) * slid;
            if (time < release)
            {
                pose = new FingerPose { Fret = fret, String = on.String, Press = 1, Placed = 1, Note = time <= on.End ? on.Note : -1, Barre = on.Across };
                return;
            }
            var lifted = (float)Ease((time - release) / 0.04);
            if (hasNext && holds[n].Start - release <= Idle)
            {
                // On its way to the next note, then waiting over it: it prepares.
                ref readonly var next = ref holds[n];
                var travel = Math.Max(0.02, Math.Min(Travel(next.Fret - on.EndFret, next.String - on.String), next.Start - Strike - release));
                var u = (float)Ease((time - release) / travel);
                pose = new FingerPose
                {
                    Fret = fret + (next.Fret - fret) * u,
                    String = on.String + (next.String - on.String) * u,
                    Press = Math.Max(1 - lifted, Coming(next, time)),
                    Placed = 1,
                };
                return;
            }
            // Nothing to do for a while: it leaves the string and relaxes.
            var relaxed = (float)Ease((time - release) / Relax);
            pose = new FingerPose { Fret = fret, String = on.String, Press = 1 - lifted, Placed = 1 - relaxed };
        }
        if (!hasNext) return;
        // From relaxed to its next note.
        ref readonly var to = ref holds[n];
        var placed = (float)Ease((time - (to.Start - Approach)) / Relax);
        if (placed <= pose.Placed) return;
        pose = new FingerPose { Fret = to.Fret, String = to.String, Press = Coming(to, time), Placed = placed };
    }

    /// <summary>A finger comes down on its note just before it.</summary>
    private static float Coming(in Hold next, double time) => (float)Ease((time - (next.Start - Strike)) / Strike);

    private static double Ease(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * u * (u * (u * 6 - 15) + 10);
    }

    /// <summary>As the highway draws a slide's tail: a moment on the note, then along, then a moment at the end.</summary>
    private static double Slide(double u) => Ease((u - 0.08) / 0.84);
}

file static class NoteSlides
{
    /// <summary>The fret a note ends on: where it slides to, else its own.</summary>
    public static int SlideEnd(this in Note note) => note.SlideTarget > 0 ? note.SlideTarget : note.Fret;
}
