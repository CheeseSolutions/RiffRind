using System.Numerics;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// The tremolo bar on the highway: a gauge of its own lying on the floor, not on any string and not shaped like a
/// note. Beside the frets that are played while the bar is used (fixed to the neck there: it comes toward the player
/// with the notes, it doesn't follow the camera), a thin rail says where the bar rests, and a band grows from it
/// toward the nut as far as the bar is pushed in (the other way when it is pulled up), with a bright edge. It is there
/// a little before each use and a little after: one reads when the bar is used and how far, whatever rings (a chord
/// moved by the bar has one gauge, not a mark per note), and a player without a bar leaves it alone. Notes and their
/// tails stay where they are: up and down is a bend's.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The gauge is there this long before a use of the bar and this long after, and fades in and out over
    /// this long at its ends (seconds).</summary>
    private const double BarLineBefore = 1.0, BarLineAfter = 0.5, BarLineFade = 0.3;
    /// <summary>Where the bar's rest is from the wire of the highest fret played meanwhile, toward the bridge, and how
    /// far the band reaches along the neck with the bar pushed all the way (world units; less and less per semitone,
    /// <see cref="BarTravel"/>): a whole dive stops short of the notes' lanes.</summary>
    private const float BarLineBeside = 2.3f, BarLineSwing = 1.6f;
    /// <summary>Half widths of the band's edge and of the rest's rail, and the size of the knob where the edge meets now.</summary>
    private const float BarLineEdge = 0.05f, BarLineRail = 0.02f, BarLineKnob = 0.14f;
    /// <summary>How solid the band is between the rail and the edge, and the rail itself.</summary>
    private const float BarLineFill = 0.38f, BarLineRailShown = 0.55f;
    /// <summary>The gauge lies this far above the floor the strings stand on (world units).</summary>
    private const float BarLineAboveFloor = 0.03f;

    /// <summary>When the gauge is shown (each use with its time before and after, those that touch joined) and the
    /// highest fret played meanwhile, and per use the moment it is deepest.</summary>
    private (double From, double To, int Fret)[] _barSpans = [];
    private double[] _barDeepest = [];

    private void PlanBarLine(GuitarChart chart)
    {
        var spans = new List<(double From, double To, int Fret)>();
        _barDeepest = new double[_bar.Uses.Length];
        for (var u = 0; u < _bar.Uses.Length; u++)
        {
            var use = _bar.Uses[u];
            var (from, to) = (use.Start - BarLineBefore, use.End + BarLineAfter);
            if (spans.Count > 0 && from <= spans[^1].To) spans[^1] = (spans[^1].From, Math.Max(spans[^1].To, to), 0);
            else spans.Add((from, to, 0));
            var deepest = use.First;
            for (var p = use.First; p <= use.Last; p++)
                if (Math.Abs(_bar.Points[p].Semitones) > Math.Abs(_bar.Points[deepest].Semitones)) deepest = p;
            _barDeepest[u] = _bar.Points[deepest].Time;
        }
        for (var k = 0; k < spans.Count; k++)
        {
            var (from, to, _) = spans[k];
            // (With only open strings ringing: beside the hand's frets.)
            var fret = 0;
            foreach (var note in chart.Notes)
                if (note.Time <= to && note.Time + note.Sustain >= from) fret = Math.Max(fret, Math.Max(note.Fret, note.SlideTarget));
            spans[k] = (from, to, fret > 0 ? fret : chart.Fingering.PositionAt((from + to) / 2) + 3);
        }
        _barSpans = [.. spans];
    }

    /// <summary>Where the bar's rest is at <paramref name="t"/>, for a gauge beside <paramref name="fret"/>, and how
    /// far along the neck the bar is from it.</summary>
    private Vector3 BarLinePoint(int fret, double t, double time, out float pushed)
    {
        var x = FretLineX(fret) + Mirror * BarLineBeside;
        pushed = Mirror * BarLineSwing * BarTravel((float)_bar.At(t));
        return new Vector3(x, BarLineAboveFloor, Z(t, time));
    }

    private void DrawBarLine(double time)
    {
        foreach (var (start, end, fret) in _barSpans)
        {
            if (end <= time || start >= time + Ahead) continue;
            double from = Math.Max(start, time), to = Math.Min(end, time + Ahead);
            float Shown(double t) => (float)(Songs.Easing.Smooth((t - start) / BarLineFade) * Songs.Easing.Smooth((end - t) / BarLineFade));
            var count = Math.Clamp((int)Math.Ceiling((to - from) / 0.01), 1, MaxTailPieces);
            var step = (to - from) / count;
            var t0 = from;
            var p0 = BarLinePoint(fret, from, time, out var pushed0);
            for (var k = 0; k < count; k++)
            {
                var t1 = k == count - 1 ? to : from + (k + 1) * step;
                var p1 = BarLinePoint(fret, t1, time, out var pushed1);
                var shown = Shown((t0 + t1) / 2);
                var dz = MathF.Min(-1e-4f, p1.Z - p0.Z);
                var half = -dz / 2;
                var skew = (pushed1 - pushed0) / dz;
                var (rest, pushed) = ((p0 + p1) / 2, (pushed0 + pushed1) / 2);
                // (Paper-thin: translucent boxes blend their end faces into a ladder of stripes.)
                // The rail where the bar rests, the band from it to where the bar is, and the band's edge.
                _translucent.Add(rest, new Vector3(BarLineRail, 0.0005f, half), ViewColors.Bar with { W = BarLineRailShown * shown });
                if (MathF.Abs(pushed) > 1e-3f)
                    _translucent.Add(rest with { X = rest.X + pushed / 2 }, new Vector3(MathF.Abs(pushed) / 2, 0.0005f, half), ViewColors.Bar with { W = BarLineFill * shown }, skew / 2);
                var width = BarLineEdge * MathF.Min(2.5f, MathF.Sqrt(1 + skew * skew));
                _translucent.Add(rest with { X = rest.X + pushed, Y = rest.Y + 0.004f }, new Vector3(width, 0.0005f, half), ViewColors.Bar with { W = shown }, skew, glow: 0.15f);
                (t0, p0, pushed0) = (t1, p1, pushed1);
            }
            // Where the bar is now.
            if (start <= time)
            {
                var now = BarLinePoint(fret, time, time, out var pushed);
                _translucent.Add(now with { X = now.X + pushed, Y = now.Y + 0.03f }, new Vector3(BarLineKnob, 0.03f, 0.05f), ViewColors.Bar with { W = Shown(time) }, glow: 0.3f);
            }
        }
        // How far each use goes, in steps, at its deepest.
        for (var u = 0; u < _bar.Uses.Length; u++)
        {
            var at = _barDeepest[u];
            if (at < time || at - time > 3.5) continue;
            var amount = NoteMarks.BarSteps(_bar.Uses[u].Depth);
            if (amount.Length == 0) continue;
            var span = Array.FindIndex(_barSpans, s => s.From <= at && at <= s.To);
            if (span < 0) continue;
            var p = BarLinePoint(_barSpans[span].Fret, at, time, out var pushed);
            if (!Project(p with { X = p.X + pushed, Y = p.Y + 0.25f }, out var screen, out var scale)) continue;
            var px = Math.Clamp(22 * scale, 11, 34) * _textScale;
            _text.AddCentered(amount, screen.X, screen.Y, px, ViewColors.Bar, face: 1);
        }
    }
}
