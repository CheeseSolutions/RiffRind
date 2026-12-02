using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

using static HandTiming;

/// <summary>The holds: which finger is down where, from when, until when.</summary>
public sealed partial class HandIntent
{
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
    /// <summary>Holds ended this long before a shifting hand's fingers set off are not taken along.</summary>
    private const double LongGone = 2;

    /// <summary>
    /// Every finger's holds in time order, from the fingering: a hold per note, or one going on over several (a barre,
    /// a tie, harmonics in a row); when each comes down, when it ends and what cuts it short (a lower note on its
    /// string). Also the picking hand's taps, and per pre-bent note when its string may rise (<paramref name="preBendFrom"/>).
    /// </summary>
    private static (List<FingerHold>[] Holds, List<FingerHold> Taps) CollectHolds(GuitarNote[] notes, Fingering fingering, int[] nextOnString, double[] preBendFrom)
    {
        var taps = new List<FingerHold>();
        // Whether the finger of note i plays, at that moment, a string the hold already lies on (at its fret).
        bool Under(in FingerHold hold, int i)
        {
            var fingers = fingering.Fingers;
            var tapped = fingering.Tapped;
            for (var j = i; j < notes.Length && notes[j].Time - notes[i].Time < GuitarChart.Together; j++)
                if (fingers[j] == fingers[i] && !tapped[j] && notes[j].Fret == hold.Fret
                    && notes[j].String >= hold.String - 0.5f && notes[j].String <= hold.String + hold.Across + 0.5f) return true;
            return false;
        }
        var holds = new List<FingerHold>[4];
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
                if (note.Fret > 0) taps.Add(new FingerHold(note.Time, note.Time + Math.Max(note.Sustain, Touch), off, note.String, note.Fret, note.SlideEnd(), i, Pick: note.Has(Technique.Mute) ? 1 : 0, PullsOff: off < double.MaxValue, Hammered: !note.Has(Technique.Mute)));
                continue;
            }
            var finger = fingering.Fingers[i];
            if (finger is < 1 or > 4) continue;
            var list = holds[finger - 1];
            // Held as long as it sounds, and as long as the fingering keeps it under the notes after it; a harmonic is only touched.
            var harmonic = note.Has(Technique.Harmonic);
            var end = harmonic ? note.Time + HarmonicTouch : Math.Max(note.Time + Math.Max(note.Sustain, Touch), fingering.HeldUntil[i]);
            // A staccato note is stopped by the finger that frets it: it lets the string up and keeps touching it
            // (the time is the synth's: one rule for what is heard and seen).
            var stopped = note.Has(Technique.Staccato) && !harmonic;
            if (stopped)
            {
                var gap = nextOnString[i] >= 0 ? notes[nextOnString[i]].Time - note.Time : double.MaxValue;
                end = Math.Min(end, note.Time + Math.Min(GuitarNote.StaccatoHold, gap / 2));
            }
            // A lower note on the string (by another finger, or the open string) wants this finger off it; so does
            // another finger that takes over its fret.
            var cut = double.MaxValue;
            var pullsOff = false;
            for (var j = nextOnString[i]; j >= 0; j = nextOnString[j])
            {
                if (fingering.Tapped[j]) continue; // a tap further up the string: the finger stays under it
                if (fingering.Fingers[j] == finger) break;
                if (notes[j].Fret > note.SlideEnd()) continue;
                // (Its own fret taken over by another finger: it is gone before that one comes down, however early
                // in its chord that is. Two fingertips don't stand in one place.)
                if (notes[j].Fret == note.SlideEnd()) { cut = notes[j].Time - Strike - LandOver; break; }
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
            list.Add(new FingerHold(start, end, harmonic ? Math.Min(cut, end + HarmonicLeave) : cut, lies, note.Fret, note.SlideEnd(), i, across, Wire: harmonic ? 1 : 0, Light: note.Has(Technique.Mute) ? 1 : 0, Stopped: stopped, Fades: note.SlideTo < 0 && note.UnpitchedSlideTo > 0, PullsOff: pullsOff && !harmonic, Hammered: note.Has(Technique.HammerOn) && !harmonic && start == note.Time));
        }
        return (holds, taps);
    }


    /// <summary>The index's notes at one fret on two neighbouring strings this close in time are one finger laid across both.</summary>
    private const double LieGap = 0.5;

    /// <summary>
    /// The index finger going back and forth between two neighbouring strings at its fret doesn't walk: it lies across
    /// both and stays (the small barre of a pentatonic box: 12th fret of the B and the high E string under one
    /// fingertip's pad). Not where a string under it sounds lower meanwhile, nor for bent, slid or lightly touched notes.
    /// </summary>
    private static void LieAcross(List<FingerHold>[] holds, GuitarNote[] notes)
    {
        var index = holds[0];
        static bool Plain(in FingerHold h, GuitarNote[] notes) =>
            h.Note >= 0 && h.EndFret == h.Fret && h.Wire == 0 && h.Light == 0 && h.Across == 0 && !h.Supports && notes[h.Note].MaxBend <= 0;
        for (var first = 0; first < index.Count;)
        {
            var last = first;
            float low = index[first].String, high = low;
            while (Plain(index[first], notes) && last + 1 < index.Count && Plain(index[last + 1], notes) && index[last + 1].Fret == index[first].Fret
                && index[last + 1].Start - Math.Min(index[last].End, index[last].Cut) <= LieGap
                && Math.Max(high, index[last + 1].String) - Math.Min(low, index[last + 1].String) <= 1)
            {
                last++;
                (low, high) = (Math.Min(low, index[last].String), Math.Max(high, index[last].String));
            }
            // (Coming back to a string it left: passing over two strings once, it walks.)
            var lies = high - low == 1 && last - first >= 2;
            // (No string under it may sound lower while it lies there.)
            double from = index[first].Start, to = index[last].End;
            for (var i = GuitarChart.LowerBound(notes, from - LieGap, static n => n.Time); lies && i < notes.Length && notes[i].Time < to; i++)
                lies = !(notes[i].String >= low && notes[i].String <= high && notes[i].Fret < index[first].Fret && notes[i].Time + notes[i].Sustain > from && !notes[i].Has(Technique.Tap));
            // (Nor may another finger bend or shake one of them meanwhile: a string that moves isn't lain on. The run
            // may still begin after that: tried again from its next hold.)
            var moved = false;
            for (var i = GuitarChart.LowerBound(notes, from - LieGap, static n => n.Time); lies && !moved && i < notes.Length && notes[i].Time < to; i++)
                moved = notes[i].String >= low && notes[i].String <= high && notes[i].Fret != index[first].Fret && notes[i].Time + notes[i].Sustain > from
                    && (notes[i].MaxBend > 0 || notes[i].Has(Technique.Vibrato));
            if (moved) { first++; continue; }
            if (lies)
                for (var h = first; h <= last; h++) index[h] = index[h] with { String = low, Across = 1 };
            first = last + 1;
        }
    }

    /// <summary>
    /// A pull-off needs the finger it goes to down already (Bontempi 2024): that finger is planted with the note
    /// pulled off from, as early as it is free.
    /// </summary>
    private static void PlantAhead(List<FingerHold>[] holds, GuitarNote[] notes, Fingering fingering, int[] nextOnString)
    {
        var before = new int[notes.Length];
        Array.Fill(before, -1);
        for (var i = 0; i < notes.Length; i++)
            if (nextOnString[i] >= 0) before[nextOnString[i]] = i;
        for (var f = 0; f < 4; f++)
            for (var h = 0; h < holds[f].Count; h++)
            {
                var hold = holds[f][h];
                if (hold.Note < 0 || !notes[hold.Note].Has(Technique.PullOff) || hold.Start < notes[hold.Note].Time) continue;
                var from = before[hold.Note];
                // (Pulled off from a tap as well: the fretting finger is under the tap before it lands.)
                if (from < 0 || notes[from].Fret <= hold.Fret || (!fingering.Tapped[from] && fingering.Fingers[from] == f + 1)) continue;
                // A run of pull-offs down the string (4, 2, 1): every finger it goes to is down from its first note.
                while (notes[from].Has(Technique.PullOff) && before[from] >= 0 && notes[before[from]].Fret > notes[from].Fret
                    && (fingering.Tapped[before[from]] || fingering.Fingers[before[from]] != f + 1)) from = before[from];
                var free = h == 0 ? double.MinValue : Math.Min(holds[f][h - 1].End, holds[f][h - 1].Cut) + Strike + Travel(hold.Fret - holds[f][h - 1].EndFret, hold.String - holds[f][h - 1].String);
                var down = Math.Max(notes[from].Time, free);
                if (down < hold.Start) holds[f][h] = hold with { Start = down };
            }
    }

    /// <summary>The fingers that help a bend are free this long around it.</summary>
    private const double HelperBefore = 0.25, HelperAfter = 0.15;
    /// <summary>A finger still busy when a long bend starts joins it this long after it is done, where the bend then
    /// goes on at least this long. [EST]</summary>
    private const double HelperJoins = 0.15, HelperWorth = 0.4;
    /// <summary>A vibrato at least this long is backed by helper fingers like a bend. [EST]</summary>
    private const double VibratoBacked = 0.3;

    /// <summary>
    /// Helper fingers: a bend by the middle, ring or little finger is pushed by the fingers below it as well, on the
    /// same string, as players do (more strength, more control): right behind the bending finger in its own fret
    /// where the fret has room for them (<see cref="HandReach.Fingertips"/>: the fingers close together push best), else a fret
    /// lower. As many help as the bend's force asks of the finger (<see cref="HandLoad.HelpersWanted"/>: none for a
    /// quarter tone it holds easily, all three behind the little finger); a long vibrato has one for control whatever
    /// its force. Only fingers that have nothing else to do around the bend help (the next free one down, then the
    /// one below it); they press and let go with the bending finger, and go with the string (the highway pushes every
    /// finger on it).
    /// A finger bending two strings at once, laid across them (a double-stop bend), is helped by fingers laid across
    /// the same strings (docs/fingering.md, section 3, "Bends over two strings"). A finger that is still on the note
    /// before joins a long bend when it is done there. A note that slides into its bend takes its helpers along; a
    /// long vibrato is backed like a bend.
    /// </summary>
    private static void AddHelpers(List<FingerHold>[] holds, GuitarNote[] notes, HandReach reach, HandLoad load)
    {
        // (A finger that stood behind the bend before on this string is not busy with that: bends one after the
        // other keep their helpers down.)
        bool Free(List<FingerHold> list, double from, double to, float on)
        {
            foreach (var other in list)
                if (other.Start - 0.1 < to && Math.Min(other.End, other.Cut) > from && !(other.Supports && other.String == on)) return false;
            return true;
        }
        for (var f = 1; f < 4; f++)
        {
            // (Over the holds as they were: helpers added below aren't helped in turn.)
            var count = holds[f].Count;
            for (var h = 0; h < count; h++)
            {
                var hold = holds[f][h];
                if (hold.Note < 0 || hold.Wire > 0 || hold.Light > 0) continue;
                var end = Math.Min(hold.End, hold.Cut);
                // A bend, or a vibrato long enough to be one from the wrist (backed like a bend: section 4b).
                if (notes[hold.Note].MaxBend <= 0 && !(notes[hold.Note].Has(Technique.Vibrato) && end - hold.Start >= VibratoBacked)) continue;
                // (Fingers that play other strings at its fret meanwhile take their room in it too: with the little
                // finger on the next string there, the helpers stand a fret behind, not three fingertips to a fret.)
                int helped = 0, fret = hold.Fret, there = 1;
                var wanted = Math.Max(load.HelpersWanted(hold.Note), notes[hold.Note].MaxBend <= 0 ? 1 : 0);
                for (var g = 0; g < 4; g++)
                {
                    if (g == f) continue;
                    foreach (var other in holds[g])
                        if (!other.Supports && other.Fret == fret && other.Start < end && Math.Min(other.End, other.Cut) > hold.Start) { there++; break; }
                }
                for (var g = f - 1; g >= 0 && helped < wanted; g--)
                {
                    // (At the first fret they crowd into it: there is no fret below.)
                    if (there >= reach.Fingertips(fret) && fret > 1) (fret, there) = (fret - 1, 0);
                    there++;
                    var from = hold.Start;
                    if (!Free(holds[g], hold.Start - HelperBefore, end + HelperAfter, hold.String))
                    {
                        // Busy until just before or into the bend: it comes behind when it is done, if that is worth it.
                        var done = double.MinValue;
                        foreach (var other in holds[g])
                            if (other.Start <= hold.Start && !(other.Supports && other.String == hold.String)) done = Math.Max(done, Math.Min(other.End, other.Cut));
                        from = Math.Max(hold.Start, done + HelperJoins);
                        // (Else the next finger down may be free.)
                        if (end - from < HelperWorth || !Free(holds[g], from, end + HelperAfter, hold.String)) continue;
                    }
                    var at = 0;
                    while (at < holds[g].Count && holds[g][at].Start <= from) at++;
                    holds[g].Insert(at, new FingerHold(from, hold.End, hold.Cut, hold.String, fret, fret + hold.EndFret - hold.Fret, hold.Note, Across: hold.Across, Supports: true));
                    helped++;
                }
                load.Helped(hold.Note, helped, end);
            }
        }
    }
}

file static class NoteSlides
{
    /// <summary>The fret a note ends on: where it slides to, else its own.</summary>
    public static int SlideEnd(this in GuitarNote note) => note.SlideTarget > 0 ? note.SlideTarget : note.Fret;
}
