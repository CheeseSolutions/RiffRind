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

    internal Fingering(sbyte[] fingers, bool[] picking, bool[] fromChart, HandShift[] positions)
    {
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
/// Works out a fingering for a chart: the path of hand positions that costs the least (a dynamic programme over the
/// notes struck together, in time order). The chart's own fingers are kept where they are plausible, and its hand
/// positions (Rocksmith anchors) pull the hand to them; the rest follows what players do:
/// a finger per fret from the index finger's fret, a stretch of one fret below or above it at a price (the index
/// stretches more gladly than the pinky), shifts cost more the less time there is for them, a slide carries the hand
/// along and keeps its finger, hammer-ons and pull-offs stay in one position, bends want the ring finger, tapped
/// notes are the picking hand's. Chords without fingers get <see cref="ChordFingerings.Assign"/>'s.
/// </summary>
public static class FingeringPlanner
{
    private const double Together = 0.002;
    private const float IndexStretch = 1.2f, PinkyStretch = 1.5f, PinkyUse = 0.25f, AnchorPull = 2.5f, BrokenLegato = 6f, BrokenSlide = 8f, Hop = 1.2f,
        ShiftBase = 1.5f, ShiftFret = 0.5f;
    private const double ShiftTime = 0.5;

    /// <summary>A way to hold the notes of one event: the index finger's fret and a finger per note of the event.</summary>
    private readonly record struct Hold(int Position, sbyte[] Fingers, float Cost);

    private sealed class Event
    {
        public int First, Count;
        public double Time;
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
    public static Fingering Plan(Note[] notes, int strings, HandPosition[] hands, int[] nextOnString, bool useChart = true)
    {
        var fingers = new sbyte[notes.Length];
        var picking = new bool[notes.Length];
        var fromChart = new bool[notes.Length];
        Array.Fill(fingers, (sbyte)-1);
        // The note before each note on its string (slides and ties lead into it).
        var before = new int[notes.Length];
        Array.Fill(before, -1);
        for (var i = 0; i < notes.Length; i++)
            if (nextOnString[i] >= 0) before[nextOnString[i]] = i;

        var events = new List<Event>();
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
            Candidates(e, notes, strings, useChart ? hands : [], useChart);
            if (e.Holds.Count > 0) events.Add(e);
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
                e.From[h] = -1;
                if (n == 0) continue;
                var p = events[n - 1];
                var best = float.MaxValue;
                for (var g = 0; g < p.Holds.Count; g++)
                {
                    var cost = p.Best[g] + Move(p, p.Holds[g], e, e.Holds[h], notes, before);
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
                for (var k = 0; k < e.Count; k++)
                {
                    fingers[e.First + k] = hold.Fingers[k];
                    fromChart[e.First + k] = e.Fixed && hold.Fingers[k] >= 0;
                }
                if (positions.Count == 0 || positions[^1].Fret != hold.Position) positions.Add(new HandShift(e.Time, hold.Position));
                if (e.Slide != 0 && hold.Position + e.Slide >= 1) positions.Add(new HandShift(Math.Max(e.SlideEnd, e.Time + 1e-3), hold.Position + e.Slide));
            }
        }
        return new Fingering(fingers, picking, fromChart, [.. positions.OrderBy(p => p.Time)]);
    }

    /// <summary>Tapped by the picking hand.</summary>
    private static bool Tapped(in Note note) => note.Has(Technique.Tap) && !note.Has(Technique.FretHandTap);
    private static bool Fretted(in Note note) => note.Fret > 0 && !Tapped(note);

    /// <summary>The ways to hold an event's notes, each with what it costs by itself.</summary>
    private static void Candidates(Event e, Note[] notes, int strings, HandPosition[] hands, bool useChart)
    {
        int fretted = 0, low = int.MaxValue, high = 0;
        for (var k = 0; k < e.Count; k++)
        {
            ref readonly var note = ref notes[e.First + k];
            if (!Fretted(note)) continue;
            fretted++;
            low = Math.Min(low, note.Fret);
            high = Math.Max(high, note.Fret);
        }
        if (fretted == 0) return;
        var anchor = Anchor(hands, e.Time);

        // The chart's own fingers, when every fretted note has one and a hand can hold them.
        if (useChart && ChartFingers(e, notes) is { } own)
        {
            e.Fixed = true;
            e.Holds.Add(new Hold(PositionOf(e, notes, own), own, 0));
            return;
        }
        // A chord: the fingers a chord book would give the shape.
        if (fretted >= 3)
        {
            var frets = new int[Math.Max(strings, 1)];
            Array.Fill(frets, -1);
            for (var k = 0; k < e.Count; k++)
            {
                ref readonly var note = ref notes[e.First + k];
                if ((uint)note.String < (uint)frets.Length) frets[note.String] = Tapped(note) ? -1 : note.Fret;
            }
            var perString = new int[frets.Length];
            if (ChordFingerings.Assign(frets, perString))
            {
                var hold = new sbyte[e.Count];
                for (var k = 0; k < e.Count; k++)
                {
                    ref readonly var note = ref notes[e.First + k];
                    hold[k] = Fretted(note) && (uint)note.String < (uint)perString.Length ? (sbyte)perString[note.String] : (sbyte)-1;
                }
                var position = PositionOf(e, notes, hold);
                e.Holds.Add(new Hold(position, hold, anchor > 0 ? AnchorPull * Math.Abs(position - anchor) : 0));
                return;
            }
        }
        // One or two notes (or a chord no rule fingers): a finger per fret from each position that reaches them.
        for (var position = Math.Max(1, high - 4); position <= low + 1; position++)
        {
            var hold = new sbyte[e.Count];
            var cost = anchor > 0 ? AnchorPull * Math.Abs(position - anchor) : 0f;
            var ok = true;
            for (var k = 0; k < e.Count && ok; k++)
            {
                ref readonly var note = ref notes[e.First + k];
                hold[k] = -1;
                if (!Fretted(note)) continue;
                var finger = note.Fret - position + 1;
                if (finger == 0) { finger = 1; cost += IndexStretch; }
                else if (finger == 5) { finger = 4; cost += PinkyStretch; }
                else if (finger is < 1 or > 4) { ok = false; break; }
                if (finger == 4) cost += PinkyUse;
                cost += 0.02f * (finger - 1); // nothing else to go by: the stronger finger
                cost += BendCost(note, finger);
                // Two notes under one finger: a small barre on one fret, impossible on two.
                for (var j = 0; j < k; j++)
                {
                    if (hold[j] != finger) continue;
                    ref readonly var other = ref notes[e.First + j];
                    if (other.Fret != note.Fret) ok = false;
                    else cost += Math.Abs(other.String - note.String) == 1 ? 0.3f : 1f;
                }
                hold[k] = (sbyte)finger;
            }
            if (ok) e.Holds.Add(new Hold(position, hold, cost));
        }
        if (e.Holds.Count == 0)
        {
            // Wider than a hand: lowest note the index, highest the pinky, the rest in between.
            var hold = new sbyte[e.Count];
            for (var k = 0; k < e.Count; k++)
            {
                ref readonly var note = ref notes[e.First + k];
                hold[k] = Fretted(note) ? (sbyte)Math.Clamp(1 + (note.Fret - low) * 3 / Math.Max(1, high - low), 1, 4) : (sbyte)-1;
            }
            e.Holds.Add(new Hold(low, hold, 4));
        }
    }

    /// <summary>What a bend or a vibrato costs on a finger: the ring finger bends best, with the fingers behind it helping.</summary>
    private static float BendCost(in Note note, int finger)
    {
        var weight = note.MaxBend > 0 ? (note.MaxBend > 1.2 ? 1.5f : 1f) : note.Has(Technique.Vibrato) ? 0.4f : 0f;
        return weight * finger switch { 3 => 0f, 2 => 0.3f, 1 => 0.8f, _ => 1.4f };
    }

    /// <summary>The chart's fingers for an event, or null when a fretted note has none or no hand holds them like that.</summary>
    private static sbyte[]? ChartFingers(Event e, Note[] notes)
    {
        var hold = new sbyte[e.Count];
        for (var k = 0; k < e.Count; k++)
        {
            ref readonly var note = ref notes[e.First + k];
            hold[k] = -1;
            if (!Fretted(note)) continue;
            if (note.Finger is < 0 or > 4) return null;
            hold[k] = (sbyte)note.Finger;
        }
        // A higher finger is never on a lower fret (the thumb aside), and four fingers span five frets at most.
        for (var a = 0; a < e.Count; a++)
            for (var b = 0; b < e.Count; b++)
            {
                if (hold[a] < 1 || hold[b] < 1) continue;
                int fa = notes[e.First + a].Fret, fb = notes[e.First + b].Fret;
                if (hold[a] > hold[b] && fa < fb) return null;
                if (hold[a] == hold[b] && fa != fb) return null;
                if (Math.Abs(fa - fb) > Math.Abs(hold[a] - hold[b]) + 2) return null;
            }
        return hold;
    }

    private static int PositionOf(Event e, Note[] notes, sbyte[] hold)
    {
        var position = int.MaxValue;
        for (var k = 0; k < e.Count; k++)
            if (hold[k] >= 1) position = Math.Min(position, notes[e.First + k].Fret - (hold[k] - 1));
        if (position == int.MaxValue)
            for (var k = 0; k < e.Count; k++)
                if (hold[k] == 0) position = Math.Min(position, notes[e.First + k].Fret);
        return Math.Max(1, position == int.MaxValue ? 1 : position);
    }

    private static int Anchor(HandPosition[] hands, double time)
    {
        if (hands.Length == 0) return 0;
        var i = ChartData.LowerBound(hands, time + 1e-6, static h => h.Time) - 1;
        return hands[Math.Max(0, i)].Fret;
    }

    /// <summary>What it costs to go from one event's hold to the next event's.</summary>
    private static float Move(Event from, Hold a, Event to, Hold b, Note[] notes, int[] before)
    {
        var dt = Math.Max(0.02, to.Time - from.Time);
        // A slide has carried the hand along.
        var arrived = a.Position + from.Slide;
        var shift = Math.Abs(b.Position - arrived);
        // A shift costs more the less time there is for it.
        // Lifting the hand at all is most of it (one shift of three frets, not three of one), and nearly free after a rest.
        var cost = shift == 0 ? 0f : (ShiftBase + ShiftFret * shift) * (float)Math.Clamp(ShiftTime / dt, 0.15, 4);
        for (var k = 0; k < to.Count; k++)
        {
            var i = to.First + k;
            if (b.Fingers[k] < 0) continue;
            ref readonly var note = ref notes[i];
            var lead = before[i];
            var led = lead >= from.First && lead < from.First + from.Count ? a.Fingers[lead - from.First] : (sbyte)-1;
            if (led >= 0)
            {
                ref readonly var previous = ref notes[lead];
                // The end of a slide or a tie: the same finger, where the slide brought it.
                var joined = previous.Has(Technique.LinkNext) || (previous.SlideTarget == note.Fret && previous.SlideTarget > 0);
                if (joined && b.Fingers[k] != led) cost += BrokenSlide;
                // Hammer-ons and pull-offs: within one position, another finger for another fret.
                if (!joined && (note.Has(Technique.HammerOn) || note.Has(Technique.PullOff)))
                {
                    if (shift != 0) cost += BrokenLegato;
                    if (note.Fret != previous.Fret && b.Fingers[k] == led) cost += BrokenLegato;
                }
            }
            // One finger hopping to another string in a hurry (a roll onto the neighbouring string at the same fret is easier).
            if (dt < 0.25)
                for (var j = 0; j < from.Count; j++)
                {
                    if (a.Fingers[j] != b.Fingers[k]) continue;
                    ref readonly var other = ref notes[from.First + j];
                    if (other.String == note.String) continue;
                    cost += other.Fret + from.Slide == note.Fret && Math.Abs(other.String - note.String) == 1 ? Hop * 0.4f : Hop;
                }
        }
        return cost;
    }
}
