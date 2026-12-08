using System.Numerics;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// The tremolo bar on the highway: a line of its own, not on any string. It runs toward the player beside the
/// strings, on the bridge's side of the picture (where the bar is), a row past the last string, and swings toward
/// the nut as far as the bar is pushed in (the other way when it is pulled up). It is there a little before each use
/// and a little after: one reads when the bar is used and how far, whatever rings (a chord moved by the bar has one
/// line, not a mark per note), and a player without a bar leaves it alone. Notes and their tails stay where they
/// are: up and down is a bend's.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The line is there this long before a use of the bar and this long after, and fades in and out over
    /// this long at its ends (seconds).</summary>
    private const double BarLineBefore = 1.0, BarLineAfter = 0.5, BarLineFade = 0.3;
    /// <summary>Where the line rests from the picture's edge on the bridge's side, and how far it swings along the
    /// neck with the bar pushed all the way (world units; less and less per semitone, <see cref="BarTravel"/>).</summary>
    private const float BarLineIn = 0.7f, BarLineSwing = 1.6f;
    /// <summary>Its half width (a held note's tail is 0.07) and the size of the knob where it meets now.</summary>
    private const float BarLineWidth = 0.11f, BarLineKnob = 0.19f;
    /// <summary>The line lies at least this far above the floor the strings stand on (world units).</summary>
    private const float BarLineAboveFloor = 0.04f;

    /// <summary>When the line is shown (each use with its time before and after, those that touch joined), and per
    /// use the moment it is deepest.</summary>
    private (double From, double To)[] _barSpans = [];
    private double[] _barDeepest = [];

    private void PlanBarLine()
    {
        var spans = new List<(double From, double To)>();
        _barDeepest = new double[_bar.Uses.Length];
        for (var u = 0; u < _bar.Uses.Length; u++)
        {
            var use = _bar.Uses[u];
            var (from, to) = (use.Start - BarLineBefore, use.End + BarLineAfter);
            if (spans.Count > 0 && from <= spans[^1].To) spans[^1] = (spans[^1].From, Math.Max(spans[^1].To, to));
            else spans.Add((from, to));
            var deepest = use.First;
            for (var p = use.First; p <= use.Last; p++)
                if (Math.Abs(_bar.Points[p].Semitones) > Math.Abs(_bar.Points[deepest].Semitones)) deepest = p;
            _barDeepest[u] = _bar.Points[deepest].Time;
        }
        _barSpans = [.. spans];
    }

    /// <summary>Where the bar's line is at <paramref name="t"/>.</summary>
    private Vector3 BarLinePoint(double t, double time)
    {
        var x = _camX + Mirror * (_halfView - BarLineIn + BarLineSwing * BarTravel((float)_bar.At(t)));
        // (A row past the last string on the picture's lower side, on the floor where there is no room for one.)
        float first = StringY(0, _strings, x), last = StringY(_strings - 1, _strings, x);
        var row = _strings > 1 ? MathF.Abs(last - first) / (_strings - 1) : StringGap;
        var y = MathF.Max(BarLineAboveFloor, MathF.Min(first, last) - row);
        return new Vector3(x, y, Z(t, time) + LineZ(x, y));
    }

    private void DrawBarLine(double time)
    {
        foreach (var (start, end) in _barSpans)
        {
            if (end <= time || start >= time + Ahead) continue;
            double from = Math.Max(start, time), to = Math.Min(end, time + Ahead);
            var count = Math.Clamp((int)Math.Ceiling((to - from) / 0.01), 1, MaxTailPieces);
            var step = (to - from) / count;
            var (t0, p0) = (from, BarLinePoint(from, time));
            for (var k = 0; k < count; k++)
            {
                var t1 = k == count - 1 ? to : from + (k + 1) * step;
                var p1 = BarLinePoint(t1, time);
                var mid = (t0 + t1) / 2;
                var shown = (float)(Songs.Easing.Smooth((mid - start) / BarLineFade) * Songs.Easing.Smooth((end - mid) / BarLineFade));
                var dz = MathF.Min(-1e-4f, p1.Z - p0.Z);
                var skewX = (p1.X - p0.X) / dz;
                var width = BarLineWidth * MathF.Min(2.5f, MathF.Sqrt(1 + skewX * skewX));
                var centre = (p0 + p1) / 2;
                // (Paper-thin, like a tail's halo: translucent boxes blend their end faces into a ladder of stripes.)
                _translucent.Add(centre, new Vector3(width, 0.0005f, -dz / 2), ViewColors.Bar with { W = shown }, skewX, glow: 0.12f);
                _translucent.Add(centre with { Y = centre.Y - 0.02f }, new Vector3(width * 2.2f, 0.0005f, -dz / 2), ViewColors.Bar with { W = 0.16f * shown }, skewX, glow: 0.6f);
                (t0, p0) = (t1, p1);
            }
            // Where the bar is now.
            if (start <= time)
            {
                var now = BarLinePoint(time, time);
                var shown = (float)(Songs.Easing.Smooth((time - start) / BarLineFade) * Songs.Easing.Smooth((end - time) / BarLineFade));
                _translucent.Add(now, new Vector3(BarLineKnob, 0.05f, 0.05f), ViewColors.Bar with { W = shown }, glow: 0.3f);
            }
        }
        // How far each use goes, in steps, at its deepest.
        for (var u = 0; u < _bar.Uses.Length; u++)
        {
            var at = _barDeepest[u];
            if (at < time || at - time > 3.5) continue;
            var amount = NoteMarks.BarSteps(_bar.Uses[u].Depth);
            if (amount.Length == 0) continue;
            var p = BarLinePoint(at, time);
            if (!Project(p with { Y = p.Y + 0.2f }, out var screen, out var scale)) continue;
            var px = Math.Clamp(22 * scale, 11, 34) * _textScale * 0.85f;
            _text.AddCentered(amount, screen.X, screen.Y, px, ViewColors.Bar, face: 1);
        }
    }
}
