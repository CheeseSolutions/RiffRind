using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>
/// Works out how a chart is fingered (docs/fingering.md, ADR 0021). The fretting hand's state is which finger is
/// where and where the hand is; a fingering is the cheapest path of such states over the chart's events. In passes:
/// <list type="number">
/// <item><b>Phrases</b>: the notes struck together are an event; what still rings under it, what the chart or the
/// notes themselves hold as a shape, whether the hand was free before it.</item>
/// <item><b>Shapes</b>: every way a hand can hold an event, each with what it asks of the hand: fingers stretched
/// or crowded (millimetres on a real neck, <see cref="HandReach"/>), the weaker fingers, barres, the finger a bend
/// wants (<see cref="FingeringStyle"/>).</item>
/// <item><b>Path</b>: the cheapest way through them. Going from one state to the next costs what moves: the hand
/// (less with time, with a finger that stays on its string, over an open string or a pause), each finger from
/// where it last was, fingers crossing; what a technique needs is a rule (a slide keeps its finger, a hammer-on
/// has a lower finger behind it).</item>
/// <item><b>Figures</b>: what comes more than once is fingered the same way each time (a second run of the path).</item>
/// <item><b>Intent</b>: what the hand does with it (<see cref="HandIntent"/>).</item>
/// </list>
/// The chart's own fingers are kept where a hand can hold them, and its hand positions pull the hand to them.
/// </summary>
public static partial class FingeringPlanner
{
    /// <summary>
    /// Fingers <paramref name="notes"/> (sorted by time, then string). <paramref name="useChart"/>: keep the chart's
    /// fingers and follow its hand positions; false works everything out (to measure the planner against charts that
    /// have them). <paramref name="shapes"/>, <paramref name="spans"/>: the chart's chord shapes and when the hand
    /// holds them. <paramref name="arpeggios"/>: chords picked string by string that the chart doesn't mark
    /// (<see cref="Arpeggios.Find"/>), held like the chart's shapes. <paramref name="forces"/>: what the strings ask
    /// of the hand (which finger bends, how many stand behind it, how the thumb holds the neck).
    /// </summary>
    public static Fingering Plan(GuitarNote[] notes, int strings, HandPosition[] hands, int[] nextOnString, StringForces forces, IReadOnlyList<ChordShape>? shapes = null, IReadOnlyList<ShapeSpan>? spans = null, bool useChart = true,
        IReadOnlyList<HeldChord>? arpeggios = null, HandReach? reach = null, FingeringStyle? style = null)
    {
        var found = arpeggios?.Where(a => !a.FromChart).ToArray() ?? [];
        var held = (useChart && shapes != null && spans != null) || found.Length > 0
            ? HeldShapes(notes, useChart ? shapes ?? [] : [], useChart ? spans ?? [] : [], found) : null;
        var planning = new Planning(notes, strings, useChart ? hands : [], nextOnString, useChart, held, reach ?? HandReach.Guitar, style ?? FingeringStyle.Rock, forces);
        planning.Phrases();
        planning.Shapes();
        var path = planning.Path(null);
        if (planning.Figures(path) is { } figures) path = planning.Path(figures);
        var fingering = planning.Result(path);
        // The plan's later stages, each reading the ones before: what the strings ask of these fingers, what the
        // hand does about it (the intent gives the load its helpers), which way each bent string goes.
        fingering.Load = new HandLoad(notes, fingering, forces);
        fingering.Intent = HandIntent.Of(notes, fingering, nextOnString, strings);
        fingering.Bends(HandIntent.BendDirections(notes, fingering, strings));
        return fingering;
    }

    /// <summary>For the tools (<c>Takes --fingering --explain</c>): prints what every search from now on weighed for
    /// the events between two times (<paramref name="ways"/>: with the moves from the holds before). Null stops it.</summary>
    public static void Explain(double start, double end, Action<string>? print, bool ways = false) =>
        Planning.Trace = print == null ? null : (planning, figures) =>
        {
            print(figures == null ? "the first search:" : "the search with the part's figures:");
            foreach (var line in planning.Explain(start, end, ways)) print(line);
        };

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

    /// <summary>Where a finger last was: a note it played, the strings it lay on (one, or from <see cref="String"/> to
    /// <see cref="To"/> across them), its fret (where a slide took it), where the hand was then, and when.
    /// <see cref="Fret"/> 0: not used yet.</summary>
    private struct Finger
    {
        public int Note, Position;
        public sbyte String, To, Fret;
        public double Struck;
    }

    private sealed class Event
    {
        public int First, Count;
        public double Time;
        /// <summary>The fretted notes struck now, and the earlier ones still ringing (not on a string struck now).</summary>
        public int[] Struck = [], Ring = [];
        /// <summary>The strings that sound open now.</summary>
        public bool[] Open = [];
        public List<Hold> Holds = [];
        /// <summary>The chart fingers every note of it.</summary>
        public bool Fixed;
        /// <summary>How many frets a slide of this event carries the hand (0: none), and when it arrives.</summary>
        public int Slide;
        public double SlideEnd;
        /// <summary>The hand had nothing to hold before it: an open string sounded, or nothing did for a while.</summary>
        public bool Free;
        // The search: per hold the cheapest way to it, where it came from, and where that leaves every finger (five
        // per hold, index 0 unused).
        public float[] Best = [];
        public int[] From = [];
        public Finger[] Memory = [];
    }

    private sealed partial class Planning(GuitarNote[] notes, int strings, HandPosition[] hands, int[] nextOnString, bool useChart, Held? held, HandReach reach, FingeringStyle style, StringForces forces)
    {
        private readonly HandStrength _strength = HandStrength.Of(reach.Size);
        private readonly List<Event> _events = [];
        /// <summary>Per note: the chart's own finger (the note's, else its held shape's; −1 none), tapped by the
        /// picking hand, the note before it on its string (−1 none).</summary>
        private readonly sbyte[] _own = new sbyte[notes.Length];
        private readonly bool[] _picking = new bool[notes.Length];
        private readonly int[] _before = new int[notes.Length];

        /// <summary>Lays the path out as a <see cref="Fingering"/>.</summary>
        public Fingering Result(int[] path)
        {
            var fingers = new sbyte[notes.Length];
            var fromChart = new bool[notes.Length];
            var heldUntil = new double[notes.Length];
            Array.Fill(fingers, (sbyte)-1);
            for (var i = 0; i < notes.Length; i++) heldUntil[i] = notes[i].Time;
            var positions = new List<HandShift>();
            for (var n = 0; n < _events.Count; n++)
            {
                var e = _events[n];
                var hold = e.Holds[path[n]];
                for (var k = 0; k < hold.Notes.Length; k++)
                {
                    var note = hold.Notes[k];
                    heldUntil[note] = Math.Max(heldUntil[note], e.Time);
                    if (note < e.First) continue;
                    fingers[note] = hold.Fingers[k];
                    fromChart[note] = e.Fixed;
                }
                if (positions.Count == 0 || positions[^1].Fret != hold.Position)
                {
                    // (A pre-bent note's finger is down ahead of the note, and pushes the string up before the stroke:
                    // the hand is there by then. It went on its way with its fingers already pressing in the new
                    // position, and they leapt there within two frames.)
                    var by = e.Time;
                    foreach (var note in hold.Notes)
                        if (note >= e.First && notes[note].PreBent) by = e.Time - HandIntent.PreBendDown;
                    positions.Add(new HandShift(e.Time, hold.Position) { By = by });
                }
                // (Where a slide takes the hand, unless other notes are played before it gets there.)
                if (e.Slide != 0 && hold.Position + e.Slide >= 1 && (n + 1 >= _events.Count || e.SlideEnd <= _events[n + 1].Time)) positions.Add(new HandShift(Math.Max(e.SlideEnd, e.Time + 1e-3), hold.Position + e.Slide) { Free = e.Time });
            }
            // The held shapes: every finger is down from the shape's start to its end, a finger on several strings
            // lies across them. (Not while its string still plays something else.)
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
                {
                    if (shape.Fingers[on] == fingers[i] && shape.Frets[on] == notes[i].Fret && !Others(i, on))
                    {
                        liesFrom[i] = (sbyte)Math.Min(liesFrom[i], on);
                        liesTo[i] = (sbyte)Math.Max(liesTo[i], on);
                    }
                }

                var from = shape.Start;
                var lead = _before[i];
                if (lead >= 0 && (notes[lead].Fret != notes[i].Fret || fingers[lead] != fingers[i]))
                    from = notes[lead].Time >= shape.Start - ShapeSlack ? notes[i].Time : Math.Max(from, notes[lead].Time + notes[lead].Sustain);
                // (A slide starts at its note.)
                if (notes[i].SlideTarget <= 0) heldFrom[i] = Math.Min(notes[i].Time, from);
            }
            // (Whether the plan has another finger on that string of the shape where the chart's shape has this one: two
            // strings bent together, which the plan gives a finger each.)
            bool Others(int i, int on)
            {
                for (var j = i - 1; j >= 0 && notes[j].Time >= notes[i].Time - Chart.Together; j--) if (notes[j].String == on && fingers[j] != fingers[i]) return true;
                for (var j = i + 1; j < notes.Length && notes[j].Time <= notes[i].Time + Chart.Together; j++) if (notes[j].String == on && fingers[j] != fingers[i]) return true;
                return false;
            }
            // From when the hand may leave for each position: once the notes it frets where it is are done, held
            // shapes and all; their whole length where the shift still has its time, else from the last one's touch.
            // (A slide's shift is the slide: from its start.)
            var shifts = positions.OrderBy(p => p.Time).ToArray();
            for (var p = 1; p < shifts.Length; p++)
            {
                if (!double.IsNegativeInfinity(shifts[p].Free)) continue;
                var (last, rung) = (double.NegativeInfinity, double.NegativeInfinity);
                for (var i = GuitarChart.LowerBound(notes, shifts[p].Time - 1e-9, static n => n.Time) - 1; i >= 0 && notes[i].Time >= shifts[p - 1].Time - 1e-9; i--)
                {
                    if (fingers[i] < 1) continue;
                    last = Math.Max(last, notes[i].Time);
                    rung = Math.Max(rung, Math.Max(notes[i].Time + notes[i].Sustain, heldUntil[i]));
                }
                shifts[p] = shifts[p] with { Free = Math.Max(last, Math.Min(rung, shifts[p].By - GuitarHandTiming.ShiftRoom(shifts[p].Fret - shifts[p - 1].Fret))) };
            }
            return new Fingering(fingers, _picking, fromChart, shifts, heldUntil, heldFrom, liesFrom, liesTo) { Reach = reach, Style = style };
        }
    }

    /// <summary>Tapped by the picking hand.</summary>
    private static bool Tapped(in GuitarNote note) => note.Has(Technique.Tap) && !note.Has(Technique.FretHandTap);
    private static bool Fretted(in GuitarNote note) => note.Fret > 0 && !Tapped(note);
}
