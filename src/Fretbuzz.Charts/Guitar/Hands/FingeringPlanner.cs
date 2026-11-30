using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>
/// Works out a fingering for a chart: the path of hand positions and fingers that costs the least (a dynamic
/// programme over the notes struck together, in time order). The chart's own fingers are kept where they are
/// plausible, and its hand positions (Rocksmith anchors) pull the hand to them; the rest follows what players do:
/// <list type="bullet">
/// <item>The chart's held shapes (Rocksmith handshapes: a chord, an arpeggio, a double stop picked string by string)
/// are held as the chart fingers them, for as long as it says: every finger down from the start, the notes after
/// them played around the shape with the fingers that are free.</item>
/// <item>Notes left ringing (let ring, or still sustained) are held under the notes after them: the hand holds the
/// shape and adds or lifts fingers, instead of fingering every note by itself. Letting them go costs.</item>
/// <item>Fingers are in fret order; several may share a fret (lower string, lower finger) or one lie across it
/// (a barre); a fret further than a finger per fret is a stretch (the index stretches more gladly than the pinky).</item>
/// <item>A shift costs mostly for lifting the hand, less with time; a slide carries the hand along and keeps its
/// finger; a string keeps its finger from note to note (a shape slides along the neck).</item>
/// <item>Hammer-ons and pull-offs stay in one position on different fingers; bends want the ring finger;
/// harmonics the index; tapped notes are the picking hand's.</item>
/// </list>
/// Chords without fingers and nothing ringing under them get <see cref="ChordFingerings.Assign"/>'s.
/// </summary>
public static partial class FingeringPlanner
{

    /// <summary>A way to hold an event: the index finger's fret, and a finger for each of <see cref="Notes"/> (chart
    /// note indices: the event's fretted notes and the ones still ringing that it keeps).</summary>
    private readonly record struct Hold(int Position, int[] Notes, sbyte[] Fingers, float Cost)
    {
        public sbyte FingerOf(int note)
        {
            for (var k = 0; k < Notes.Length; k++) if (Notes[k] == note) return Fingers[k];
            return -1;
        }
    }

    private sealed class Event
    {
        public int First, Count;
        public double Time;
        /// <summary>Earlier notes still ringing at this event (not on a string struck now).</summary>
        public int[] Ring = [];
        public List<Hold> Holds = [];
        public bool Fixed;
        /// <summary>How many frets a slide of this event carries the hand (0: none), and when it arrives.</summary>
        public int Slide;
        public double SlideEnd;
        public float[] Best = [];
        public int[] From = [];
    }

    /// <summary>
    /// Fingers <paramref name="notes"/> (sorted by time, then string). <paramref name="useChart"/>: keep the chart's
    /// fingers and follow its hand positions; false works everything out (to measure the planner against charts that
    /// have them).
    /// </summary>
    /// <paramref name="shapes"/>, <paramref name="spans"/>: the chart's chord shapes and when the hand holds them
    /// (<see cref="GuitarPart.Shapes"/>, <see cref="GuitarPart.ShapeSpans"/>).
    /// <paramref name="arpeggios"/>: chords picked string by string that the chart doesn't mark (<see cref="Arpeggios.Find"/>):
    /// held like the chart's shapes (the ones it marks are read from <paramref name="spans"/>).
    public static Fingering Plan(GuitarNote[] notes, int strings, HandPosition[] hands, int[] nextOnString, IReadOnlyList<ChordShape>? shapes = null, IReadOnlyList<ShapeSpan>? spans = null, bool useChart = true,
        IReadOnlyList<HeldChord>? arpeggios = null, HandReach? reach = null)
    {
        reach ??= HandReach.Frets;
        var found = arpeggios?.Where(a => !a.FromChart).ToArray() ?? [];
        var held = (useChart && shapes != null && spans != null) || found.Length > 0
            ? HeldShapes(notes, useChart ? shapes ?? [] : [], useChart ? spans ?? [] : [], found) : null;
        var first = Plan(notes, strings, hands, nextOnString, useChart, null, held, reach);
        // A player fingers a chord the same way every time, and its notes picked one by one are the chord too: the
        // fingers of the song's full chords are its habits, and a second pass leans on them.
        // (The chords around a note, not the whole song's: the same fret is another finger's in another chord.)
        var habits = new Habits();
        for (var i = 0; i < notes.Length;)
        {
            var j = GuitarChart.StruckWith(notes, i);
            var fretted = 0;
            for (var k = i; k < j; k++) if (first.Fingers[k] >= 1 && !first.Tapped[k]) fretted++;
            if (fretted >= ChordNotes)
                for (var k = i; k < j; k++)
                    if (first.Fingers[k] >= 1 && !first.Tapped[k])
                    {
                        if (!habits.TryGetValue((notes[k].String, notes[k].Fret), out var list)) habits[(notes[k].String, notes[k].Fret)] = list = [];
                        list.Add(new Habitual(notes[k].Time, first.Fingers[k], first.PositionAt(notes[k].Time)));
                    }
            i = j;
        }
        if (habits.Count == 0) return first;
        return Plan(notes, strings, hands, nextOnString, useChart, habits, held, reach);
    }

    /// <summary>A chord had this note under <see cref="Finger"/> at <see cref="Time"/>, with the hand at <see cref="Position"/>.</summary>
    private readonly record struct Habitual(double Time, sbyte Finger, int Position);

    /// <summary>Per string and fret: the chords that hold it, in time order.</summary>
    private sealed class Habits : Dictionary<(int String, int Fret), List<Habitual>>
    {
        private readonly Dictionary<(int String, int Fret), sbyte> _usual = [];

        /// <summary>The finger the song's chords have on the note most often (0: none holds it).</summary>
        public sbyte Usual(in GuitarNote note)
        {
            if (_usual.TryGetValue((note.String, note.Fret), out var finger)) return finger;
            if (TryGetValue((note.String, note.Fret), out var list)) finger = list.GroupBy(h => h.Finger).MaxBy(g => g.Count())!.Key;
            return _usual[(note.String, note.Fret)] = finger;
        }

        /// <summary>The finger of the nearest chord that holds the note within <see cref="HabitNear"/> of it (0: none).</summary>
        public sbyte Nearest(in GuitarNote note)
        {
            var before = Near(note, false, out var b);
            var after = Near(note, true, out var a);
            if (!before && !after) return 0;
            return !after || (before && note.Time - b.Time <= a.Time - note.Time) ? b.Finger : a.Finger;
        }

        /// <summary>How the chord before the note (and the one after it) holds it, when there is one near.</summary>
        public bool Near(in GuitarNote note, bool after, out Habitual habit)
        {
            habit = default;
            if (!TryGetValue((note.String, note.Fret), out var list)) return false;
            int next = 0, end = list.Count;
            while (next < end)
            {
                var mid = (next + end) / 2;
                if (list[mid].Time <= note.Time + GuitarChart.Together) next = mid + 1; else end = mid;
            }
            var at = after ? next : next - 1;
            if (at < 0 || at >= list.Count || Math.Abs(list[at].Time - note.Time) > HabitNear) return false;
            habit = list[at];
            return true;
        }
    }

    private static Fingering Plan(GuitarNote[] notes, int strings, HandPosition[] hands, int[] nextOnString, bool useChart, Habits? habits, Held? held, HandReach reach)
    {
        // The chart's own finger per note: the note's, else its held shape's (−1: none).
        var own = new sbyte[notes.Length];
        for (var i = 0; i < notes.Length; i++)
            own[i] = (sbyte)(useChart && notes[i].Finger is >= 0 and <= 4 ? notes[i].Finger : held?.Finger(notes, i) ?? -1);
        var fingers = new sbyte[notes.Length];
        var picking = new bool[notes.Length];
        var fromChart = new bool[notes.Length];
        var heldUntil = new double[notes.Length];
        Array.Fill(fingers, (sbyte)-1);
        // The note before each note on its string (slides and ties lead into it).
        var before = new int[notes.Length];
        Array.Fill(before, -1);
        for (var i = 0; i < notes.Length; i++)
        {
            heldUntil[i] = notes[i].Time;
            if (nextOnString[i] >= 0) before[nextOnString[i]] = i;
        }

        var events = new List<Event>();
        var ringing = new List<(int Note, double End)>();
        for (var i = 0; i < notes.Length;)
        {
            var j = GuitarChart.StruckWith(notes, i);
            var e = new Event { First = i, Count = j - i, Time = notes[i].Time };
            for (var k = i; k < j; k++)
            {
                if (Tapped(notes[k])) picking[k] = true;
                if (Fretted(notes[k]) && notes[k].SlideTarget > 0 && e.Slide == 0)
                {
                    e.Slide = notes[k].SlideTarget - notes[k].Fret;
                    e.SlideEnd = notes[k].Time + notes[k].Sustain;
                }
            }
            // What still rings: not what has ended (or ends just now: a note written up to the next one), nor a string struck again now.
            ringing.RemoveAll(r => r.End <= e.Time + EndsNow || Struck(notes, i, j, notes[r.Note].String));
            while (ringing.Count > MostRinging) ringing.RemoveAt(0);
            e.Ring = [.. ringing.Select(r => r.Note)];
            Candidates(e, notes, strings, useChart ? hands : [], useChart, own, held, habits, reach);
            // Where the chart fingers only some of the notes, those fingers are still what it wants.
            if (!e.Fixed)
                for (var h = 0; h < e.Holds.Count; h++)
                {
                    var hold = e.Holds[h];
                    var against = 0;
                    for (var k = 0; k < hold.Notes.Length; k++)
                        if (hold.Notes[k] >= e.First && own[hold.Notes[k]] >= 1 && own[hold.Notes[k]] != hold.Fingers[k]) against++;
                    if (against > 0) e.Holds[h] = hold with { Cost = hold.Cost + against * AgainstChart };
                }
            if (e.Holds.Count > 0) events.Add(e);
            for (var k = i; k < j; k++)
            {
                ref readonly var note = ref notes[k];
                // A harmonic rings by itself; a slide is not a shape to hold.
                if (!Fretted(note) || note.Has(Technique.Harmonic) || note.SlideTarget > 0) continue;
                var until = note.Time + note.Sustain;
                if (note.Has(Technique.LetRing))
                {
                    // Left ringing until its string is played again: for as long as that takes when the same note
                    // comes back (a shape that is held), else for a moment (it isn't kept down under what follows).
                    var next = nextOnString[k];
                    var again = next >= 0 && notes[next].Fret == note.Fret;
                    until = Math.Max(until, Math.Min(next >= 0 ? notes[next].Time : double.MaxValue, note.Time + (again ? RingLongest : RingOnce)));
                }
                // A note of a shape the chart holds stays down as long as the shape does.
                ringing.Add((k, held != null && held.Of[k] >= 0 ? Math.Max(until, held.Shapes[held.Of[k]].End) : Math.Min(until, note.Time + RingLongest)));
            }
            i = j;
        }

        // The cheapest path through the events' holds.
        for (var n = 0; n < events.Count; n++)
        {
            var e = events[n];
            e.Best = new float[e.Holds.Count];
            e.From = new int[e.Holds.Count];
            for (var h = 0; h < e.Holds.Count; h++)
            {
                e.Best[h] = e.Holds[h].Cost;
                if (habits != null)
                    for (var k = 0; k < e.Holds[h].Notes.Length; k++)
                    {
                        // A shape (a chord, a power chord) is fingered as the song's chords usually finger its notes;
                        // a note picked alone as the chord near it has it, if one is near (a solo's notes 20 s after a
                        // chord that had the middle finger on one of them are the solo's, not the chord's).
                        ref readonly var note = ref notes[e.Holds[h].Notes[k]];
                        var usual = e.Holds[h].Notes.Length >= 2 ? habits.Usual(note) : habits.Nearest(note);
                        if (usual > 0 && usual != e.Holds[h].Fingers[k]) e.Best[h] += Habit;
                    }
                e.From[h] = -1;
                if (n == 0) continue;
                var p = events[n - 1];
                var best = float.MaxValue;
                for (var g = 0; g < p.Holds.Count; g++)
                {
                    var cost = p.Best[g] + Move(p, p.Holds[g], e, e.Holds[h], notes, before, own, held);
                    if (cost < best) (best, e.From[h]) = (cost, g);
                }
                e.Best[h] += best;
            }
        }
        var positions = new List<HandShift>();
        if (events.Count > 0)
        {
            var last = events[^1];
            var at = 0;
            for (var h = 1; h < last.Holds.Count; h++) if (last.Best[h] < last.Best[at]) at = h;
            var chosen = new int[events.Count];
            for (var n = events.Count - 1; n >= 0; n--)
            {
                chosen[n] = at;
                at = events[n].From[at];
            }
            for (var n = 0; n < events.Count; n++)
            {
                var e = events[n];
                var hold = e.Holds[chosen[n]];
                for (var k = 0; k < hold.Notes.Length; k++)
                {
                    var note = hold.Notes[k];
                    heldUntil[note] = Math.Max(heldUntil[note], e.Time);
                    if (note < e.First) continue;
                    fingers[note] = hold.Fingers[k];
                    fromChart[note] = e.Fixed;
                }
                if (positions.Count == 0 || positions[^1].Fret != hold.Position) positions.Add(new HandShift(e.Time, hold.Position));
                // (Where a slide takes the hand, unless other notes are played before it gets there.)
                if (e.Slide != 0 && hold.Position + e.Slide >= 1 && (n + 1 >= events.Count || e.SlideEnd <= events[n + 1].Time)) positions.Add(new HandShift(Math.Max(e.SlideEnd, e.Time + 1e-3), hold.Position + e.Slide));
            }
        }
        // The chart's held shapes: every finger is down from the shape's start to its end, a finger on several
        // strings lies across them. (Not while its string still plays something else.)
        var heldFrom = new double[notes.Length];
        var liesFrom = new sbyte[notes.Length];
        var liesTo = new sbyte[notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            heldFrom[i] = notes[i].Time;
            liesFrom[i] = liesTo[i] = (sbyte)notes[i].String;
            if (held == null || held.Of[i] < 0 || fingers[i] != held.Finger(notes, i)) continue;
            var shape = held.Shapes[held.Of[i]];
            heldUntil[i] = Math.Max(heldUntil[i], shape.End);
            for (var on = 0; on < Math.Min(shape.Frets.Length, shape.Fingers.Length); on++)
                if (shape.Fingers[on] == fingers[i] && shape.Frets[on] == notes[i].Fret)
                {
                    liesFrom[i] = (sbyte)Math.Min(liesFrom[i], on);
                    liesTo[i] = (sbyte)Math.Max(liesTo[i], on);
                }
            var from = shape.Start;
            var lead = before[i];
            if (lead >= 0 && (notes[lead].Fret != notes[i].Fret || fingers[lead] != fingers[i]))
                from = notes[lead].Time >= shape.Start - ShapeSlack ? notes[i].Time : Math.Max(from, notes[lead].Time + notes[lead].Sustain);
            // (A slide starts at its note.)
            if (notes[i].SlideTarget <= 0) heldFrom[i] = Math.Min(notes[i].Time, from);
        }
        return new Fingering(fingers, picking, fromChart, [.. positions.OrderBy(p => p.Time)], heldUntil, heldFrom, liesFrom, liesTo) { Reach = reach };
    }

    private static bool Struck(GuitarNote[] notes, int first, int end, int onString)
    {
        for (var k = first; k < end; k++) if (notes[k].String == onString) return true;
        return false;
    }

    /// <summary>Tapped by the picking hand.</summary>
    private static bool Tapped(in GuitarNote note) => note.Has(Technique.Tap) && !note.Has(Technique.FretHandTap);
    private static bool Fretted(in GuitarNote note) => note.Fret > 0 && !Tapped(note);
}
