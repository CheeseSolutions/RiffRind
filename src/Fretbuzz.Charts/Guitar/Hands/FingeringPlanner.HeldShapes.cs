using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

public static partial class FingeringPlanner
{
    /// <summary>A held shape of the chart, as the planner needs it: when, a fret and a finger per string, the index finger's fret.</summary>
    internal sealed record HeldShape(double Start, double End, int[] Frets, int[] Fingers, int Position);

    /// <summary>The shapes the chart holds, and per note the one it belongs to (index into the shapes; −1: none).</summary>
    internal sealed record Held(HeldShape[] Shapes, int[] Of)
    {
        /// <summary>The finger the note's shape has for it (−1: the note is in no shape).</summary>
        public int Finger(GuitarNote[] notes, int note) => Of[note] >= 0 ? Shapes[Of[note]].Fingers[notes[note].String] : -1;
    }

    /// <summary>
    /// Which notes are part of a shape the chart holds at their time: on a string the shape frets, at its fret, with
    /// a finger of its own. (Rocksmith writes the notes of an arpeggio as single notes without fingers, and the
    /// shape over them.)
    /// </summary>
    /// <paramref name="found"/>: arpeggios the chart doesn't mark, held as well.
    internal static Held HeldShapes(GuitarNote[] notes, IReadOnlyList<ChordShape> shapes, IReadOnlyList<ShapeSpan> spans, IReadOnlyList<HeldChord>? found = null)
    {
        const double slack = ShapeSlack;
        var ordered = spans.Where(s => s.Shape >= 0 && s.Shape < shapes.Count).Select(s => (s.Start, s.End, shapes[s.Shape].Frets, shapes[s.Shape].Fingers))
            .Concat((found ?? []).Select(a => (a.Start, a.End, a.Shape.Frets, a.Shape.Fingers))).OrderBy(s => s.Start).ToArray();
        var list = new HeldShape[ordered.Length];
        for (var s = 0; s < ordered.Length; s++)
        {
            var (start, end, frets, fingers) = ordered[s];
            int lowest = -1;
            for (var on = 0; on < frets.Length; on++)
                if (frets[on] > 0 && on < fingers.Length && fingers[on] >= 1
                    && (lowest < 0 || FretHand.Places(frets[on], fingers[on], frets[lowest], fingers[lowest]))) lowest = on;
            list[s] = new HeldShape(start, end, frets, fingers, lowest < 0 ? 0 : Math.Max(1, FretHand.Position(frets[lowest], fingers[lowest])));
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
}
