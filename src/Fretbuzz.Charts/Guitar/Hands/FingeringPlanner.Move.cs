using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>What going from one event's hold to the next costs.</summary>
public static partial class FingeringPlanner
{
    /// <summary>The hand moves along its strings with the fingers it has on them (a guide finger, a shape sliding).</summary>
    private static bool Guided(Hold a, Event to, Hold b, GuitarNote[] notes)
    {
        var guided = false;
        for (var k = 0; k < b.Notes.Length; k++)
        {
            if (b.Notes[k] < to.First) return false; // something is held: no slide
            for (var j = 0; j < a.Notes.Length; j++)
            {
                if (notes[a.Notes[j]].String != notes[b.Notes[k]].String) continue;
                if (a.Fingers[j] != b.Fingers[k]) return false;
                guided = true;
            }
        }
        return guided;
    }

    /// <summary>What it costs to go from one event's hold to the next event's.</summary>
    private static float Move(Event from, Hold a, Event to, Hold b, GuitarNote[] notes, int[] before, sbyte[] own, Held? held)
    {
        var dt = Math.Max(Instant, to.Time - from.Time);
        // A slide has carried the hand along.
        var arrived = a.Position + from.Slide;
        var shift = Math.Abs(b.Position - arrived);
        var struckFretted = 0;
        foreach (var i in b.Notes) if (i >= to.First) struckFretted++;
        // Lifting the hand at all is most of it (one shift of three frets, not three of one), and nearly free after a rest.
        var cost = shift == 0 ? 0f : (ShiftBase + ShiftFret * shift) * (float)Math.Clamp(ShiftTime / dt, RestedShift, HurriedShift);
        if (shift != 0 && Guided(a, to, b, notes)) cost *= GuidedShift;
        // (A chord a fret further along is formed by the fingers: the hand hardly moves for it. From F to D the
        // index goes up a fret; the D isn't held with the fingers the F leaves in place, to spare the hand the way.)
        var formed = shift == 1 && struckFretted >= ChordNotes;
        if (formed && !Guided(a, to, b, notes)) cost *= NearChord;
        // Letting go of what still rings costs, unless the hand moves on (then nothing can be held).
        if (shift == 0)
            foreach (var ringing in to.Ring)
                if (b.FingerOf(ringing) < 0) cost += LetGo;
        // How many of the notes are the ones the hand was on already (same string, same fret): the more of the shape
        // stays, the less a finger changes its note.
        var common = 0;
        for (var k = 0; k < b.Notes.Length; k++)
            for (var j = 0; j < a.Notes.Length; j++)
                if (notes[a.Notes[j]].String == notes[b.Notes[k]].String && notes[a.Notes[j]].Fret == notes[b.Notes[k]].Fret && notes[a.Notes[j]].SlideTarget <= 0) { common++; break; }
        for (var k = 0; k < b.Notes.Length; k++)
        {
            var i = b.Notes[k];
            var finger = b.Fingers[k];
            if (i < to.First)
            {
                // Still held from before: by the finger that has it; what was let go doesn't come back.
                // (A note of a shape the chart holds is down all along, under the shape's finger.)
                if (held != null && held.Of[i] >= 0 && own[i] == finger) continue;
                var had = a.FingerOf(i);
                if (had != finger && !(had < 0 && from.Fixed)) cost += Impossible;
                continue;
            }
            if (finger < 0) continue;
            ref readonly var note = ref notes[i];
            var lead = before[i];
            var led = lead >= 0 ? a.FingerOf(lead) : (sbyte)-1;
            var joined = false;
            if (led >= 0)
            {
                ref readonly var previous = ref notes[lead];
                // The end of a slide or a tie: the same finger, where the slide brought it.
                joined = previous.Has(Technique.LinkNext) || (previous.SlideTarget == note.Fret && previous.SlideTarget > 0);
                // (A chord struck where a slide ends is a shape of its own: the hand forms it anew.)
                if (joined && finger != led) cost += to.Count >= ChordNotes && !previous.Has(Technique.LinkNext) ? Guide : BrokenSlide;
                // A hammered note is a finger coming down: not one that holds another string already.
                if (note.Has(Technique.HammerOn))
                    for (var m = 0; m < b.Notes.Length; m++)
                        if (b.Notes[m] < to.First && b.Fingers[m] == finger) cost += BrokenLegato;
                // Hammer-ons and pull-offs: within one position, another finger for another fret.
                if (!joined && (note.Has(Technique.HammerOn) || note.Has(Technique.PullOff)))
                {
                    if (shift != 0) cost += BrokenLegato;
                    if (note.Fret != previous.Fret && finger == led) cost += BrokenLegato;
                }
            }
            for (var j = 0; j < a.Notes.Length; j++)
            {
                ref readonly var other = ref notes[a.Notes[j]];
                if (b.FingerOf(a.Notes[j]) >= 0) continue; // still held
                // (Not into a chord: its fingers are all placed anew.)
                // With the hand in its place, the fingers stay in fret order from one note to the next as well.
                var apart = note.Fret - (other.SlideTarget > 0 ? other.SlideTarget : other.Fret);
                if (struckFretted < ChordNotes && shift <= 1 && dt < InPassage && a.Fingers[j] >= 1 && Math.Sign(finger - a.Fingers[j]) * Math.Sign(apart) < 0) cost += Crossed;
                // On one fret the lower string has the lower finger, one after the other as well as together.
                if (struckFretted < ChordNotes && dt < InPassage && a.Fingers[j] >= 1 && a.Fingers[j] != finger && other.Fret == note.Fret && other.SlideTarget <= 0 && Math.Sign(note.String - other.String) * Math.Sign(finger - a.Fingers[j]) < 0) cost += Order;
                if (other.String == note.String)
                {
                    // A string keeps its finger when the hand moves along it (a shape slides along the neck).
                    // (A finger glides along its string from note to note in a quick change; with time between the
                    // notes the hand lifts and any finger may take the next one.)
                    if (a.Fingers[j] != finger && shift != 0 && !formed && dt < GuideTime && !note.Has(Technique.HammerOn) && !note.Has(Technique.PullOff)) cost += Guide;
                    // The same note struck again is under the same finger; a shape left ringing moves along the neck
                    // as it is, and isn't fingered anew in place.
                    if (a.Fingers[j] != finger && other.Fret == note.Fret && other.SlideTarget <= 0 && dt < InPassage) cost += Restruck * common;
                    if (a.Fingers[j] != finger && other.Fret != note.Fret && shift != 0 && !formed && dt < InPassage && note.Has(Technique.LetRing) && other.Has(Technique.LetRing)) cost += Reshaped;
                    continue;
                }
                // One finger hopping to another string in a hurry (a roll onto the neighbouring string at the same fret is easier).
                // (In a line of single notes; a chord change moves every finger anyway.)
                if (dt < Hurry && a.Fingers[j] == finger && to.Count == 1)
                    cost += other.Fret + from.Slide == note.Fret && Math.Abs(other.String - note.String) == 1 ? Hop * Roll : Hop;
                // The finger that has bent a string doesn't go over to the next one at the same fret: another finger
                // takes that note (bend with the ring finger, the little finger above it).
                if (dt < InPassage && a.Fingers[j] == finger && other.Fret == note.Fret && Math.Abs(other.String - note.String) == 1 && other.MaxBend > 0 && note.MaxBend <= 0)
                    cost += BendHop;
            }
        }
        return cost;
    }
}
