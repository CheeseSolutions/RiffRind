using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The first pass: the chart's notes as events for a hand, with what rings and what is held as a shape.</summary>
public static partial class FingeringPlanner
{
    /// <summary>A held shape, as the planner needs it: when, a fret and a finger per string, the index finger's fret.</summary>
    internal sealed record HeldShape(double Start, double End, int[] Frets, int[] Fingers, int Position);

    /// <summary>The shapes the hand holds, and per note the one it belongs to (index into the shapes; −1: none).</summary>
    internal sealed record Held(HeldShape[] Shapes, int[] Of)
    {
        /// <summary>The finger the note's shape has for it (−1: the note is in no shape).</summary>
        public int Finger(GuitarNote[] notes, int note) => Of[note] >= 0 ? Shapes[Of[note]].Fingers[notes[note].String] : -1;
    }

    /// <summary>
    /// Which notes are part of a shape held at their time: on a string the shape frets, at its fret, with a finger of
    /// its own. (Rocksmith writes the notes of an arpeggio as single notes without fingers, and the shape over them.)
    /// <paramref name="found"/>: arpeggios the chart doesn't mark, held as well.
    /// </summary>
    internal static Held HeldShapes(GuitarNote[] notes, IReadOnlyList<ChordShape> shapes, IReadOnlyList<ShapeSpan> spans, IReadOnlyList<HeldChord>? found = null)
    {
        var ordered = spans.Where(s => s.Shape >= 0 && s.Shape < shapes.Count).Select(s => (s.Start, s.End, shapes[s.Shape].Frets, shapes[s.Shape].Fingers))
            .Concat((found ?? []).Select(a => (a.Start, a.End, a.Shape.Frets, a.Shape.Fingers))).OrderBy(s => s.Start).ToArray();
        var list = new HeldShape[ordered.Length];
        for (var s = 0; s < ordered.Length; s++)
        {
            var (start, end, frets, fingers) = ordered[s];
            var lowest = -1;
            for (var on = 0; on < frets.Length; on++)
            {
                if (frets[on] > 0 && on < fingers.Length && fingers[on] >= 1
                    && (lowest < 0 || FretHand.Places(frets[on], fingers[on], frets[lowest], fingers[lowest])))
                {
                    lowest = on;
                }
            }

            list[s] = new HeldShape(start, end, frets, fingers, lowest < 0 ? 0 : Math.Max(1, FretHand.Position(frets[lowest], fingers[lowest])));
        }
        // A shape written inside a longer one that has its fingers too (part of a chord strummed by itself while the
        // chord is held) is that shape's hand: the hand doesn't go to where the part alone would have it.
        for (var s = 0; s < list.Length; s++)
        {
            for (var t = 0; t < list.Length; t++)
            {
                if (t == s || list[t].Position <= 0 || list[t].Start > list[s].Start + ShapeSlack || list[t].End < list[s].End - ShapeSlack) continue;
                var part = list[s].End - list[s].Start < list[t].End - list[t].Start;
                for (var on = 0; on < list[s].Frets.Length && part; on++)
                {
                    if (list[s].Frets[on] > 0 && on < list[s].Fingers.Length && list[s].Fingers[on] >= 1)
                        part = on < list[t].Frets.Length && on < list[t].Fingers.Length && list[t].Frets[on] == list[s].Frets[on] && list[t].Fingers[on] == list[s].Fingers[on];
                }

                if (part) { list[s] = list[s] with { Position = list[t].Position }; break; }
            }
        }

        var of = new int[notes.Length];
        var active = new List<int>();
        var next = 0;
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            for (; next < list.Length && list[next].Start <= note.Time + ShapeSlack; next++) active.Add(next);
            var time = note.Time;
            active.RemoveAll(s => list[s].End < time - ShapeSlack);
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

    private sealed partial class Planning
    {
        /// <summary>The notes struck together as events, each with what still rings under it.</summary>
        public void Phrases()
        {
            Array.Fill(_before, -1);
            for (var i = 0; i < notes.Length; i++)
            {
                _own[i] = (sbyte)(useChart && notes[i].Finger is >= 0 and <= 4 ? notes[i].Finger : held?.Finger(notes, i) ?? -1);
                // (A chart's one finger for two strings bent together is the shape's box, not how it is played.)
                if (notes[i].MaxBend > 0)
                {
                    for (var j = i - 1; j >= 0 && notes[j].Time >= notes[i].Time - Chart.Together; j--)
                        if (notes[i].BentWith(notes[j]) && _own[j] == _own[i]) _own[i] = _own[j] = -1;
                }

                if (nextOnString[i] >= 0) _before[nextOnString[i]] = i;
            }
            var ringing = new List<(int Note, double End)>();
            var silentFrom = double.NegativeInfinity;
            var open = false;
            for (var i = 0; i < notes.Length;)
            {
                var j = GuitarChart.StruckWith(notes, i);
                var e = new Event { First = i, Count = j - i, Time = notes[i].Time, Open = new bool[Math.Max(strings, 1)] };
                var struck = new List<int>();
                for (var k = i; k < j; k++)
                {
                    ref readonly var note = ref notes[k];
                    if (Tapped(note)) _picking[k] = true;
                    if (note.Fret == 0 && (uint)note.String < (uint)e.Open.Length) e.Open[note.String] = true;
                    if (!Fretted(note)) continue;
                    struck.Add(k);
                    if (note.SlideTarget > 0 && e.Slide == 0) (e.Slide, e.SlideEnd) = (note.SlideTarget - note.Fret, note.Time + note.Sustain);
                }
                // What still rings: not what has ended (or ends just now: a note written up to the next one), nor a string struck again now.
                ringing.RemoveAll(r => r.End <= e.Time + EndsNow || StruckOn(i, j, notes[r.Note].String));
                while (ringing.Count > MostRinging) ringing.RemoveAt(0);
                if (struck.Count > 0)
                {
                    e.Struck = [.. struck];
                    e.Ring = [.. ringing.Select(r => r.Note)];
                    e.Free = open || e.Time - silentFrom >= Pause;
                    _events.Add(e);
                    open = false;
                }
                else if (e.Open.Any(o => o))
                {
                    open = true;
                }

                for (var k = i; k < j; k++)
                {
                    ref readonly var note = ref notes[k];
                    if (!Fretted(note)) continue;
                    var until = note.Time + note.Sustain;
                    silentFrom = Math.Max(silentFrom, until);
                    // A harmonic rings by itself; a slide is not a shape to hold.
                    if (note.Has(Technique.Harmonic) || note.SlideTarget > 0) continue;
                    if (note.Has(Technique.LetRing))
                    {
                        // Left ringing until its string is played again: for as long as that takes when the same note
                        // comes back (a shape that is held), else for a moment (it isn't kept down under what follows).
                        var next = nextOnString[k];
                        var again = next >= 0 && notes[next].Fret == note.Fret;
                        until = Math.Max(until, Math.Min(next >= 0 ? notes[next].Time : double.MaxValue, note.Time + (again ? RingLongest : RingOnce)));
                    }
                    // A note of a held shape stays down as long as the shape does.
                    ringing.Add((k, held != null && held.Of[k] >= 0 ? Math.Max(until, held.Shapes[held.Of[k]].End) : Math.Min(until, note.Time + RingLongest)));
                }
                i = j;
            }
        }

        private bool StruckOn(int first, int end, int onString)
        {
            for (var k = first; k < end; k++) if (notes[k].String == onString) return true;
            return false;
        }
    }
}
