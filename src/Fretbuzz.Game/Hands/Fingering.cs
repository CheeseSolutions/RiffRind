using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Hands;

/// <summary>The fretting hand's index finger is at <see cref="Fret"/> from <see cref="Time"/> (a finger per fret from there).</summary>
public readonly record struct HandShift(double Time, int Fret);

/// <summary>
/// How a chart is fingered (the ghost hands, the tab's finger digits): a finger per note and where the fretting hand
/// is over time. Built once per track by <see cref="FingeringPlanner"/>.
/// </summary>
public sealed class Fingering
{
    /// <summary>Per chart note: the fretting finger, 1–4 (index–pinky), 0 the thumb, −1 none (an open string, a note
    /// tapped by the picking hand).</summary>
    public sbyte[] Fingers { get; }
    /// <summary>Per chart note: played on the neck by the picking hand (tapped).</summary>
    public bool[] Picking { get; }
    /// <summary>Per chart note: the finger is the chart's own, not worked out.</summary>
    public bool[] FromChart { get; }
    /// <summary>Where the fretting hand is, in time order (at least one entry when the chart has a fretted note).</summary>
    public HandShift[] Positions { get; }
    /// <summary>Per chart note: until when its finger holds it at least (a note left ringing under the notes after it).</summary>
    public double[] HeldUntil { get; }
    /// <summary>Per chart note: from when its finger is down (before the note itself, where the hand takes a whole
    /// shape at once and the picking goes through it string by string).</summary>
    public double[] HeldFrom { get; }
    /// <summary>Per chart note: the strings its finger lies across at the note, lowest and highest (both the note's
    /// own string unless the finger is a barre of a held shape).</summary>
    public sbyte[] LiesFrom { get; }
    public sbyte[] LiesTo { get; }

    internal Fingering(sbyte[] fingers, bool[] picking, bool[] fromChart, HandShift[] positions, double[] heldUntil, double[] heldFrom, sbyte[] liesFrom, sbyte[] liesTo)
    {
        HeldUntil = heldUntil;
        HeldFrom = heldFrom;
        LiesFrom = liesFrom;
        LiesTo = liesTo;
        Fingers = fingers;
        Picking = picking;
        FromChart = fromChart;
        Positions = positions;
    }

    /// <summary>The index finger's fret at <paramref name="time"/> (the first position before it; 1 without any).</summary>
    public int PositionAt(double time)
    {
        var i = ChartData.LowerBound(Positions, time + 1e-6, static p => p.Time) - 1;
        return i >= 0 ? Positions[i].Fret : Positions.Length > 0 ? Positions[0].Fret : 1;
    }
}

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
public static class FingeringPlanner
{
    private const double Together = 0.002;
    private const float IndexStretch = 1.2f, PinkyStretch = 1.5f, PinkyUse = 0.25f, AnchorPull = 2.5f, BrokenLegato = 6f, BrokenSlide = 8f, Hop = 1.2f,
        ShiftBase = 1.5f, ShiftFret = 0.5f, Impossible = 20f, LetGo = 0.8f, Guide = 0.4f, Squeeze = 0.05f, GuidedShift = 0.3f, Restruck = 1f, Reshaped = 1.2f, Known = 1f, Habit = 0.6f, PinkyBarre = 1.5f,
        BendHop = 1.5f, BendBarre = 4f, Crossed = 2f, Order = 0.5f, Tucked = 0.3f, NearChord = 0.25f, LaidLater = 0.3f;
    /// <summary>A chord's fingers are the habit for its notes picked alone this long before and after it.</summary>
    private const double HabitNear = 8;
    private const double ShiftTime = 0.5, RingLongest = 4, RingOnce = 1, GuideTime = 0.5;
    private const int Keep = 28;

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
    /// (<see cref="Track.Shapes"/>, <see cref="Track.ShapeSpans"/>).
    /// <paramref name="arpeggios"/>: chords picked string by string that the chart doesn't mark (<see cref="Arpeggios.Find"/>):
    /// held like the chart's shapes (the ones it marks are read from <paramref name="spans"/>).
    public static Fingering Plan(Note[] notes, int strings, HandPosition[] hands, int[] nextOnString, IReadOnlyList<ChordShape>? shapes = null, IReadOnlyList<ShapeSpan>? spans = null, bool useChart = true,
        IReadOnlyList<HeldChord>? arpeggios = null)
    {
        var found = arpeggios?.Where(a => !a.FromChart).ToArray() ?? [];
        var held = (useChart && shapes != null && spans != null) || found.Length > 0
            ? HeldShapes(notes, useChart ? shapes ?? [] : [], useChart ? spans ?? [] : [], found) : null;
        var first = Plan(notes, strings, hands, nextOnString, useChart, null, held);
        // A player fingers a chord the same way every time, and its notes picked one by one are the chord too: the
        // fingers of the song's full chords are its habits, and a second pass leans on them.
        // (The chords around a note, not the whole song's: the same fret is another finger's in another chord.)
        var habits = new Habits();
        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time <= Together) j++;
            var fretted = 0;
            for (var k = i; k < j; k++) if (first.Fingers[k] >= 1 && !first.Picking[k]) fretted++;
            if (fretted >= 3)
                for (var k = i; k < j; k++)
                    if (first.Fingers[k] >= 1 && !first.Picking[k])
                    {
                        if (!habits.TryGetValue((notes[k].String, notes[k].Fret), out var list)) habits[(notes[k].String, notes[k].Fret)] = list = [];
                        list.Add(new Habitual(notes[k].Time, first.Fingers[k], first.PositionAt(notes[k].Time)));
                    }
            i = j;
        }
        if (habits.Count == 0) return first;
        return Plan(notes, strings, hands, nextOnString, useChart, habits, held);
    }

    /// <summary>A chord had this note under <see cref="Finger"/> at <see cref="Time"/>, with the hand at <see cref="Position"/>.</summary>
    private readonly record struct Habitual(double Time, sbyte Finger, int Position);

    /// <summary>Per string and fret: the chords that hold it, in time order.</summary>
    private sealed class Habits : Dictionary<(int String, int Fret), List<Habitual>>
    {
        private readonly Dictionary<(int String, int Fret), sbyte> _usual = [];

        /// <summary>The finger the song's chords have on the note most often (0: none holds it).</summary>
        public sbyte Usual(in Note note)
        {
            if (_usual.TryGetValue((note.String, note.Fret), out var finger)) return finger;
            if (TryGetValue((note.String, note.Fret), out var list)) finger = list.GroupBy(h => h.Finger).MaxBy(g => g.Count())!.Key;
            return _usual[(note.String, note.Fret)] = finger;
        }

        /// <summary>The finger of the nearest chord that holds the note within <see cref="HabitNear"/> of it (0: none).</summary>
        public sbyte Nearest(in Note note)
        {
            var before = Near(note, false, out var b);
            var after = Near(note, true, out var a);
            if (!before && !after) return 0;
            return !after || (before && note.Time - b.Time <= a.Time - note.Time) ? b.Finger : a.Finger;
        }

        /// <summary>How the chord before the note (and the one after it) holds it, when there is one near.</summary>
        public bool Near(in Note note, bool after, out Habitual habit)
        {
            habit = default;
            if (!TryGetValue((note.String, note.Fret), out var list)) return false;
            int next = 0, end = list.Count;
            while (next < end)
            {
                var mid = (next + end) / 2;
                if (list[mid].Time <= note.Time + Together) next = mid + 1; else end = mid;
            }
            var at = after ? next : next - 1;
            if (at < 0 || at >= list.Count || Math.Abs(list[at].Time - note.Time) > HabitNear) return false;
            habit = list[at];
            return true;
        }
    }

    /// <summary>A held shape of the chart, as the planner needs it: when, a fret and a finger per string, the index finger's fret.</summary>
    public sealed record HeldShape(double Start, double End, int[] Frets, int[] Fingers, int Position);

    /// <summary>The shapes the chart holds, and per note the one it belongs to (index into the shapes; −1: none).</summary>
    public sealed record Held(HeldShape[] Shapes, int[] Of)
    {
        /// <summary>The finger the note's shape has for it (−1: the note is in no shape).</summary>
        public int Finger(Note[] notes, int note) => Of[note] >= 0 ? Shapes[Of[note]].Fingers[notes[note].String] : -1;
    }

    /// <summary>
    /// Which notes are part of a shape the chart holds at their time: on a string the shape frets, at its fret, with
    /// a finger of its own. (Rocksmith writes the notes of an arpeggio as single notes without fingers, and the
    /// shape over them.)
    /// </summary>
    /// <paramref name="found"/>: arpeggios the chart doesn't mark, held as well.
    public static Held HeldShapes(Note[] notes, IReadOnlyList<ChordShape> shapes, IReadOnlyList<ShapeSpan> spans, IReadOnlyList<HeldChord>? found = null)
    {
        const double slack = 0.005;
        var ordered = spans.Where(s => s.Shape >= 0 && s.Shape < shapes.Count).Select(s => (s.Start, s.End, shapes[s.Shape].Frets, shapes[s.Shape].Fingers))
            .Concat((found ?? []).Select(a => (a.Start, a.End, a.Frets, a.Fingers))).OrderBy(s => s.Start).ToArray();
        var list = new HeldShape[ordered.Length];
        for (var s = 0; s < ordered.Length; s++)
        {
            var (start, end, frets, fingers) = ordered[s];
            int lowest = -1;
            for (var on = 0; on < frets.Length; on++)
                if (frets[on] > 0 && on < fingers.Length && fingers[on] >= 1
                    && (lowest < 0 || frets[on] < frets[lowest] || (frets[on] == frets[lowest] && fingers[on] < fingers[lowest]))) lowest = on;
            list[s] = new HeldShape(start, end, frets, fingers, lowest < 0 ? 0 : Math.Max(1, frets[lowest] - (fingers[lowest] - 1)));
        }
        var of = new int[notes.Length];
        var active = new List<int>();
        var next = 0;
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            for (; next < list.Length && list[next].Start <= note.Time + slack; next++) active.Add(next);
            var time = note.Time;
            active.RemoveAll(s => list[s].End < time - slack);
            of[i] = -1;
            if (!Fretted(note)) continue;
            // (Of shapes over each other, the one that began last.)
            for (var a = active.Count - 1; a >= 0 && of[i] < 0; a--)
            {
                var shape = list[active[a]];
                if ((uint)note.String < (uint)shape.Frets.Length && note.String < shape.Fingers.Length && shape.Frets[note.String] == note.Fret && shape.Fingers[note.String] is >= 1 and <= 4) of[i] = active[a];
            }
        }
        return new Held(list, of);
    }

    private static Fingering Plan(Note[] notes, int strings, HandPosition[] hands, int[] nextOnString, bool useChart, Habits? habits, Held? held)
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
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time <= Together) j++;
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
            ringing.RemoveAll(r => r.End <= e.Time + 0.08 || Struck(notes, i, j, notes[r.Note].String));
            while (ringing.Count > 3) ringing.RemoveAt(0);
            e.Ring = [.. ringing.Select(r => r.Note)];
            Candidates(e, notes, strings, useChart ? hands : [], useChart, own, held, habits);
            // Where the chart fingers only some of the notes, those fingers are still what it wants.
            if (!e.Fixed)
                for (var h = 0; h < e.Holds.Count; h++)
                {
                    var hold = e.Holds[h];
                    var against = 0;
                    for (var k = 0; k < hold.Notes.Length; k++)
                        if (hold.Notes[k] >= e.First && own[hold.Notes[k]] >= 1 && own[hold.Notes[k]] != hold.Fingers[k]) against++;
                    if (against > 0) e.Holds[h] = hold with { Cost = hold.Cost + against * 2 * Known };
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
                from = notes[lead].Time >= shape.Start - 0.005 ? notes[i].Time : Math.Max(from, notes[lead].Time + notes[lead].Sustain);
            // (A slide starts at its note.)
            if (notes[i].SlideTarget <= 0) heldFrom[i] = Math.Min(notes[i].Time, from);
        }
        return new Fingering(fingers, picking, fromChart, [.. positions.OrderBy(p => p.Time)], heldUntil, heldFrom, liesFrom, liesTo);
    }

    private static bool Struck(Note[] notes, int first, int end, int onString)
    {
        for (var k = first; k < end; k++) if (notes[k].String == onString) return true;
        return false;
    }

    /// <summary>Tapped by the picking hand.</summary>
    private static bool Tapped(in Note note) => note.Has(Technique.Tap) && !note.Has(Technique.FretHandTap);
    private static bool Fretted(in Note note) => note.Fret > 0 && !Tapped(note);

    /// <summary>The ways to hold an event's notes, each with what it costs by itself.</summary>
    private static void Candidates(Event e, Note[] notes, int strings, HandPosition[] hands, bool useChart, sbyte[] own, Held? held, Habits? habits)
    {
        var struck = new List<int>();
        int low = int.MaxValue, high = 0;
        var open = new bool[Math.Max(strings, 1)];
        for (var k = 0; k < e.Count; k++)
        {
            ref readonly var note = ref notes[e.First + k];
            if (note.Fret == 0 && (uint)note.String < (uint)open.Length) open[note.String] = true;
            if (!Fretted(note)) continue;
            struck.Add(e.First + k);
            low = Math.Min(low, note.Fret);
            high = Math.Max(high, note.Fret);
        }
        if (struck.Count == 0) return;
        var anchor = Anchor(hands, e.Time);
        float PullAt(int position) => anchor > 0 ? AnchorPull * Math.Abs(position - anchor) : 0;
        float Pull(Hold hold) => PullAt(hold.Position);

        // The chart's own fingers, when every fretted note has one and a hand can hold them.
        if (ChartFingers(struck, notes, own) is { } chart)
        {
            e.Fixed = true;
            // (Notes of one held shape: the hand is where the whole shape has it, whichever of its notes is played.)
            var shape = held?.Of[struck[0]] ?? -1;
            for (var k = 1; k < struck.Count && shape >= 0; k++) if (held!.Of[struck[k]] != shape) shape = -1;
            e.Holds.Add(new Hold(shape >= 0 && held!.Shapes[shape].Position > 0 ? held.Shapes[shape].Position : PositionOf(struck, notes, chart), [.. struck], chart, 0));
            return;
        }
        // What the hand keeps down of a shape the chart holds, under these notes: with the shape's own fingers.
        bool Pinned(int note) => note < e.First && held != null && held.Of[note] >= 0 && own[note] >= 1;
        sbyte[] Pins(int[] set) => [.. set.Select(i => Pinned(i) ? own[i] : (sbyte)0)];
        // A chord: the fingers a chord book would give the shape.
        if (struck.Count >= 3)
        {
            var frets = new int[Math.Max(strings, 1)];
            Array.Fill(frets, -1);
            for (var k = 0; k < e.Count; k++)
            {
                ref readonly var note = ref notes[e.First + k];
                if ((uint)note.String < (uint)frets.Length) frets[note.String] = Tapped(note) ? -1 : note.Fret;
            }
            var perString = new int[frets.Length];
            if (ChordFingerings.Assign(frets, perString) && struck.All(i => (uint)notes[i].String < (uint)perString.Length && perString[notes[i].String] >= 1))
            {
                sbyte[] hold = [.. struck.Select(i => (sbyte)perString[notes[i].String])];
                var position = PositionOf(struck, notes, hold);
                e.Holds.Add(new Hold(position, [.. struck], hold, PullAt(position) - (e.Ring.Length > 0 ? Known : 0)));
                // (More notes than there are other ways worth trying.)
                if (struck.Count > 4) return;
                // Nothing rings: the book's way first, the others (dearer) for a hand that keeps most of its fingers
                // where they were (a sus4 out of the chord adds the little finger).
                if (e.Ring.Length == 0)
                {
                    var others = new List<Hold>();
                    Enumerate([.. struck], notes, 2 * Known, others, open, null, e.First);
                    foreach (var other in others.OrderBy(h => h.Cost + Pull(h)).Take(Keep)) e.Holds.Add(other with { Cost = other.Cost + Pull(other) });
                    return;
                }
            }
        }
        // Every way fingers can hold the notes: with what still rings held under them, and letting it go.
        var found = new List<Hold>();
        if (e.Ring.Length > 0 && struck.Count + e.Ring.Length <= 4)
        {
            int[] all = [.. e.Ring, .. struck];
            Enumerate(all, notes, 0, found, open, Pins(all), e.First);
            // The shape they make together, as a chord book fingers it, is the one hands know.
            // (Not with a hammered or pulled-off note among them: that one is added to a shape, it doesn't make one.)
            if (all.Length >= 3 && !all.Any(i => notes[i].Has(Technique.HammerOn) || notes[i].Has(Technique.PullOff)))
            {
                var frets = new int[Math.Max(strings, 1)];
                Array.Fill(frets, -1);
                foreach (var i in all) if ((uint)notes[i].String < (uint)frets.Length) frets[notes[i].String] = notes[i].Fret;
                var book = new int[frets.Length];
                if (ChordFingerings.Assign(frets, book))
                    for (var h = 0; h < found.Count; h++)
                    {
                        var known = true;
                        for (var k = 0; k < all.Length && known; k++) known = (uint)notes[all[k]].String < (uint)book.Length && book[notes[all[k]].String] == found[h].Fingers[k];
                        if (known) found[h] = found[h] with { Cost = found[h].Cost - Known };
                    }
            }
        }
        // (And with one of the ringing notes let go: its finger may be the one that is needed.)
        if (e.Ring.Length >= 2 && struck.Count + e.Ring.Length - 1 <= 4)
            foreach (var dropped in e.Ring)
                if (!Pinned(dropped)) Enumerate([.. e.Ring.Where(r => r != dropped), .. struck], notes, 0, found, open, Pins([.. e.Ring.Where(r => r != dropped), .. struck]), e.First);
        // (A held shape isn't let go for a note the free fingers reach.)
        if (struck.Count <= 4 && !(found.Count > 0 && e.Ring.Any(Pinned))) Enumerate([.. struck], notes, 0, found, open, null, e.First);
        // A note or two picked out of a chord played around them: as the chord has them, the hand where the chord
        // has it (a D chord's high string under the middle finger, the hand not a fret lower for it).
        // (With nothing held under them: what rings is fingered together with them above.)
        if (habits != null && struck.Count <= 2 && e.Ring.Length == 0)
            for (var after = 0; after < 2; after++)
            {
                var fingers = new sbyte[struck.Count];
                int position = 0, k = 0;
                var cost = 0f;
                for (; k < struck.Count && habits.Near(notes[struck[k]], after == 1, out var habit) && (k == 0 || habit.Position == position); k++)
                {
                    (fingers[k], position) = (habit.Finger, habit.Position);
                    cost += 0.02f * (habit.Finger - 1) + (habit.Finger == 4 ? PinkyUse : 0) + BendCost(notes[struck[k]], habit.Finger);
                }
                if (k < struck.Count || position < 1) continue;
                // (Two of them: of one chord, so on two fingers in fret order, or under one lying across.)
                if (struck.Count == 2 && (fingers[0] == fingers[1] ? notes[struck[0]].Fret != notes[struck[1]].Fret : Math.Sign(fingers[1] - fingers[0]) * Math.Sign(notes[struck[1]].Fret - notes[struck[0]].Fret) < 0)) continue;
                found.Add(new Hold(position, [.. struck], fingers, cost));
            }
        foreach (var hold in found.OrderBy(h => h.Cost + Pull(h)).Take(Keep)) e.Holds.Add(hold with { Cost = hold.Cost + Pull(hold) });
        if (e.Holds.Count == 0)
        {
            // Wider than a hand: lowest note the index, highest the pinky, the rest in between.
            sbyte[] hold = [.. struck.Select(i => (sbyte)Math.Clamp(1 + (notes[i].Fret - low) * 3 / Math.Max(1, high - low), 1, 4))];
            e.Holds.Add(new Hold(low, [.. struck], hold, 4));
        }
    }

    /// <summary>Every assignment of fingers to <paramref name="set"/> a hand can make, with its cost, into <paramref name="found"/>.</summary>
    /// <paramref name="open"/>: the strings that sound open with them (a finger can't lie across those).
    /// <paramref name="pins"/>: per note the finger that has it already (0: any).
    /// <paramref name="first"/>: the event's first note (the notes before it are held from earlier).
    private static void Enumerate(int[] set, Note[] notes, float extra, List<Hold> found, bool[] open, sbyte[]? pins, int first)
    {
        var assigned = new sbyte[set.Length];
        // A finger lying across strings stops every string between its notes at its fret: none of them may sound
        // lower there (an open string, another finger's note behind it).
        bool Lies()
        {
            for (var a = 0; a < set.Length; a++)
                for (var b = a + 1; b < set.Length; b++)
                {
                    if (assigned[a] != assigned[b]) continue;
                    int from = Math.Min(notes[set[a]].String, notes[set[b]].String), until = Math.Max(notes[set[a]].String, notes[set[b]].String);
                    for (var on = from + 1; on < until; on++) if ((uint)on < (uint)open.Length && open[on]) return false;
                    for (var q = 0; q < set.Length; q++)
                        if (notes[set[q]].String > from && notes[set[q]].String < until && notes[set[q]].Fret < notes[set[a]].Fret) return false;
                }
            return true;
        }
        void Next(int k, float cost)
        {
            if (k == set.Length)
            {
                if (!Lies()) return;
                // The index finger's fret, from the lowest note; and the same hold with the hand a fret higher (the
                // index reaching back) or lower (the pinky reaching up).
                int lowest = 0, highest = 0;
                for (var m = 1; m < set.Length; m++)
                {
                    if (notes[set[m]].Fret < notes[set[lowest]].Fret || (notes[set[m]].Fret == notes[set[lowest]].Fret && assigned[m] < assigned[lowest])) lowest = m;
                    if (notes[set[m]].Fret > notes[set[highest]].Fret) highest = m;
                }
                var position = notes[set[lowest]].Fret - (assigned[lowest] - 1);
                sbyte[] copy = [.. assigned];
                if (position >= 1) found.Add(new Hold(position, set, copy, cost + extra));
                if (assigned[lowest] == 1) found.Add(new Hold(position + 1, set, copy, cost + extra + IndexStretch));
                if (assigned[highest] == 4 && position >= 2 && notes[set[highest]].Fret - (position - 1) <= 4) found.Add(new Hold(position - 1, set, copy, cost + extra + PinkyStretch));
                // No index finger down: the hand may as well be a fret further up, its lowest finger tucked in toward
                // the index's fret (two fingers side by side on one fret, one after the other; the middle finger on a
                // D chord's high string with the hand where the chord has it).
                if (assigned[lowest] >= 2) found.Add(new Hold(position + 1, set, copy, cost + extra + Tucked));
                return;
            }
            ref readonly var note = ref notes[set[k]];
            for (sbyte finger = 1; finger <= 4; finger++)
            {
                if (pins != null && pins[k] > 0 && pins[k] != finger) continue;
                var c = cost + 0.02f * (finger - 1) + (finger == 4 ? PinkyUse : 0) + BendCost(note, finger);
                if (note.Has(Technique.Harmonic)) c += finger switch { 1 => 0f, 3 => 0.2f, 2 => 0.4f, _ => 0.8f };
                var ok = true;
                for (var m = 0; m < k && ok; m++)
                {
                    ref readonly var other = ref notes[set[m]];
                    var g = assigned[m];
                    if (g == finger)
                    {
                        // One finger on two notes: lying across one fret.
                        if (other.Fret != note.Fret) ok = false;
                        // (The index lies flat by nature; another finger does it when it has to, the little one hardly ever.)
                        else c += (Math.Abs(other.String - note.String) == 1 ? 0.3f : 0.6f) + (finger == 1 ? 0 : finger == 4 ? PinkyBarre : 0.35f)
                            // (To keep a note ringing under the next one, only the index lies down gladly: another
                            // finger goes over to the next string.)
                            + (finger != 1 && (set[m] < first) != (set[k] < first) ? LaidLater : 0)
                            // (A finger that bends one string doesn't hold another still.)
                            + ((other.MaxBend > 0) != (note.MaxBend > 0) ? BendBarre : 0);
                        continue;
                    }
                    // Fingers in fret order; on one fret the lower string has the lower finger.
                    int frets = (note.Fret - other.Fret) * Math.Sign(finger - g), apart = Math.Abs(finger - g);
                    if (frets < 0) { ok = false; break; }
                    if (frets == 0 && Math.Sign(note.String - other.String) != Math.Sign(finger - g)) c += 0.8f;
                    if (frets > apart + 1) { ok = false; break; }
                    if (frets == apart + 1) c += Math.Min(finger, g) >= 3 ? PinkyStretch : IndexStretch;
                    else if (frets < apart) c += Squeeze * (apart - frets);
                }
                if (!ok) continue;
                // A finger lying across strings with another finger's note on a string between them is harder to hold.
                for (var m = 0; m < k; m++)
                {
                    if (assigned[m] != finger) continue;
                    int from = Math.Min(notes[set[m]].String, note.String), until = Math.Max(notes[set[m]].String, note.String);
                    for (var q = 0; q < k; q++)
                        if (assigned[q] != finger && notes[set[q]].String > from && notes[set[q]].String < until) c += 0.6f;
                }
                assigned[k] = finger;
                Next(k + 1, c);
            }
        }
        Next(0, 0);
    }

    /// <summary>What a bend or a vibrato costs on a finger: the ring finger bends best, with the fingers behind it helping.</summary>
    private static float BendCost(in Note note, int finger)
    {
        var weight = note.MaxBend > 0 ? (note.MaxBend > 1.2 ? 1.5f : 1f) : note.Has(Technique.Vibrato) ? 0.4f : 0f;
        return weight * finger switch { 3 => 0f, 2 => 0.3f, 1 => 0.8f, _ => 1.4f };
    }

    /// <summary>The chart's fingers for an event's fretted notes, or null when one has none or no hand holds them like that.</summary>
    private static sbyte[]? ChartFingers(List<int> struck, Note[] notes, sbyte[] own)
    {
        var hold = new sbyte[struck.Count];
        for (var k = 0; k < hold.Length; k++)
        {
            if (own[struck[k]] is < 0 or > 4) return null;
            hold[k] = own[struck[k]];
        }
        // A higher finger is never on a lower fret (the thumb aside), and four fingers span five frets at most.
        for (var a = 0; a < hold.Length; a++)
            for (var b = 0; b < hold.Length; b++)
            {
                if (hold[a] < 1 || hold[b] < 1) continue;
                int fa = notes[struck[a]].Fret, fb = notes[struck[b]].Fret;
                if (hold[a] > hold[b] && fa < fb) return null;
                if (hold[a] == hold[b] && fa != fb) return null;
                if (Math.Abs(fa - fb) > Math.Abs(hold[a] - hold[b]) + 2) return null;
            }
        return hold;
    }

    private static int PositionOf(List<int> struck, Note[] notes, sbyte[] hold)
    {
        // Where the index finger is, counted from the lowest fretted note (fingers squeezed onto fewer frets than
        // they span don't pull the hand down the neck).
        var position = int.MaxValue;
        var lowest = -1;
        for (var k = 0; k < hold.Length; k++)
            if (hold[k] >= 1 && (lowest < 0 || notes[struck[k]].Fret < notes[struck[lowest]].Fret || (notes[struck[k]].Fret == notes[struck[lowest]].Fret && hold[k] < hold[lowest]))) lowest = k;
        if (lowest >= 0) position = notes[struck[lowest]].Fret - (hold[lowest] - 1);
        if (position == int.MaxValue)
            for (var k = 0; k < hold.Length; k++)
                if (hold[k] == 0) position = Math.Min(position, notes[struck[k]].Fret);
        return Math.Max(1, position == int.MaxValue ? 1 : position);
    }

    private static int Anchor(HandPosition[] hands, double time)
    {
        if (hands.Length == 0) return 0;
        var i = ChartData.LowerBound(hands, time + 1e-6, static h => h.Time) - 1;
        return hands[Math.Max(0, i)].Fret;
    }

    /// <summary>The hand moves along its strings with the fingers it has on them (a guide finger, a shape sliding).</summary>
    private static bool Guided(Hold a, Event to, Hold b, Note[] notes)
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
    private static float Move(Event from, Hold a, Event to, Hold b, Note[] notes, int[] before, sbyte[] own, Held? held)
    {
        var dt = Math.Max(0.02, to.Time - from.Time);
        // A slide has carried the hand along.
        var arrived = a.Position + from.Slide;
        var shift = Math.Abs(b.Position - arrived);
        var struckFretted = 0;
        foreach (var i in b.Notes) if (i >= to.First) struckFretted++;
        // Lifting the hand at all is most of it (one shift of three frets, not three of one), and nearly free after a rest.
        var cost = shift == 0 ? 0f : (ShiftBase + ShiftFret * shift) * (float)Math.Clamp(ShiftTime / dt, 0.15, 4);
        if (shift != 0 && Guided(a, to, b, notes)) cost *= GuidedShift;
        // (A chord a fret further along is formed by the fingers: the hand hardly moves for it. From F to D the
        // index goes up a fret; the D isn't held with the fingers the F leaves in place, to spare the hand the way.)
        var formed = shift == 1 && struckFretted >= 3;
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
                if (joined && finger != led) cost += to.Count >= 3 && !previous.Has(Technique.LinkNext) ? Guide : BrokenSlide;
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
                if (struckFretted < 3 && shift <= 1 && dt < 1 && a.Fingers[j] >= 1 && Math.Sign(finger - a.Fingers[j]) * Math.Sign(apart) < 0) cost += Crossed;
                // On one fret the lower string has the lower finger, one after the other as well as together.
                if (struckFretted < 3 && dt < 1 && a.Fingers[j] >= 1 && a.Fingers[j] != finger && other.Fret == note.Fret && other.SlideTarget <= 0 && Math.Sign(note.String - other.String) * Math.Sign(finger - a.Fingers[j]) < 0) cost += Order;
                if (other.String == note.String)
                {
                    // A string keeps its finger when the hand moves along it (a shape slides along the neck).
                    // (A finger glides along its string from note to note in a quick change; with time between the
                    // notes the hand lifts and any finger may take the next one.)
                    if (a.Fingers[j] != finger && shift != 0 && !formed && dt < GuideTime && !note.Has(Technique.HammerOn) && !note.Has(Technique.PullOff)) cost += Guide;
                    // The same note struck again is under the same finger; a shape left ringing moves along the neck
                    // as it is, and isn't fingered anew in place.
                    if (a.Fingers[j] != finger && other.Fret == note.Fret && other.SlideTarget <= 0 && dt < 1) cost += Restruck * common;
                    if (a.Fingers[j] != finger && other.Fret != note.Fret && shift != 0 && !formed && dt < 1 && note.Has(Technique.LetRing) && other.Has(Technique.LetRing)) cost += Reshaped;
                    continue;
                }
                // One finger hopping to another string in a hurry (a roll onto the neighbouring string at the same fret is easier).
                // (In a line of single notes; a chord change moves every finger anyway.)
                if (dt < 0.25 && a.Fingers[j] == finger && to.Count == 1)
                    cost += other.Fret + from.Slide == note.Fret && Math.Abs(other.String - note.String) == 1 ? Hop * 0.4f : Hop;
                // The finger that has bent a string doesn't go over to the next one at the same fret: another finger
                // takes that note (bend with the ring finger, the little finger above it).
                if (dt < 1 && a.Fingers[j] == finger && other.Fret == note.Fret && Math.Abs(other.String - note.String) == 1 && other.MaxBend > 0 && note.MaxBend <= 0)
                    cost += BendHop;
            }
        }
        return cost;
    }
}
