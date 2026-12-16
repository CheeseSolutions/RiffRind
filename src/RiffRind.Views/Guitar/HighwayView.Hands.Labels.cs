using System.Numerics;
using RiffRind.Body;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Views.Body;

namespace RiffRind.Views.Guitar;

/// <summary>The finger numbers on the strings: the hand's own and the chart's.</summary>
public sealed partial class HighwayView
{
    private static readonly string[] FingerDigits = ["1", "2", "3", "4"];

    /// <summary>
    /// Which finger presses where: a white disc with the finger's number on each pressed string (1 index to 4 little
    /// finger), drawn over everything at the strings (the hand, the notes); a finger lying across strings (a barre) is
    /// a bar over all of them with its number in the middle.
    /// </summary>
    private void DrawFingerLabels(int strings)
    {
        for (var f = 0; f < 4; f++)
        {
            var alpha = (float)Easing.Smooth(_fingerPress[f] * 1.5f) * _handPresence;
            if (alpha <= 0.02f) continue;
            var x = _fingerTips[f].X;
            int first = _fingerFirst[f], last = _fingerLast[f];
            // (With its string where a bend pushes it.)
            var y = _fingerTips[f].Y;
            var from = new Vector3(x, y, LineZ(x, y));
            var to = from;
            if (last != first && _fingerPress[f] * Math.Clamp(MathF.Abs(_fingerNear[f].Y - _fingerTips[f].Y) / (GapAt(x) * 0.5f), 0, 1) > 0.05f)
            {
                var y2 = StringY(last, strings, x);
                to = new Vector3(x, y2, LineZ(x, y2));
            }
            FingerLabel(FingerDigits[f], from, to, LabelRadius(first, strings, x), alpha);
        }
    }

    /// <summary>
    /// The finger labels without the ghost hands, from the fingering plan: on each string's note while it is held, in
    /// the middle of its fret (along with its slide and its bend), from <see cref="PressLead"/> before it; a finger on
    /// several strings at one fret (a barre) is one bar. A tapped note is T.
    /// </summary>
    private void ChartFingerLabels(GuitarChart chart, double time)
    {
        // Per string: 1–4 the finger, TapLabel a tapped note, 0 nothing.
        const int TapLabel = 5;
        var n = chart.Strings;
        Span<int> finger = stackalloc int[n];
        Span<float> along = stackalloc float[n], alpha = stackalloc float[n];
        finger.Clear();
        alpha.Clear();
        var fingers = chart.Fingering.Fingers;
        var tapped = chart.Fingering.Tapped;
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PressLead) break;
            var s = note.String;
            if ((uint)s >= (uint)n || note.Fret <= 0) continue;
            var f = tapped[i] ? TapLabel : fingers[i];
            if (f is < 1 or > TapLabel) continue;
            var a = HeldDown(chart, i, time);
            // (The string's latest note wins, a coming one once it is nearer than the one before is held.)
            if (a <= 0.02f || (note.Time > time && alpha[s] >= a)) continue;
            finger[s] = f;
            alpha[s] = a;
            along[s] = note.Time > time ? _fretScale.Middle(note.Fret) : Mirror * TailX(note, FretX(note.Fret), Math.Min(time, note.Time + note.Sustain));
        }
        ReadOnlySpan<Vector2> pulls = _pulls.AsSpan(0, n);
        for (var s = 0; s < n; s++)
        {
            if (finger[s] == 0) continue;
            // A barre: the same finger at the same place on further strings, drawn once from the first to the last.
            var last = s;
            for (var t = s + 1; t < n; t++)
                if (finger[t] == finger[s] && finger[s] != TapLabel && MathF.Abs(along[t] - along[s]) < 0.01f) { last = t; finger[t] = 0; }
            var x = Mirror * along[s];
            float y0 = StringY(s, n, x) + pulls[s].Y, y1 = StringY(last, n, x) + pulls[last].Y;
            FingerLabel(finger[s] == TapLabel ? "T" : FingerDigits[finger[s] - 1], new Vector3(x, y0, LineZ(x, y0)), new Vector3(x, y1, LineZ(x, y1)),
                LabelRadius(s, n, x), alpha[s]);
        }
    }

    /// <summary>How far a finger label covers string <paramref name="s"/> at <paramref name="fret"/> (0–1): a finger of the
    /// ghost hand lies there, or the chart's note there is held (<see cref="ChartFingerLabels"/>).</summary>
    private float FingerLabelOn(GuitarChart chart, int s, int fret, double time)
    {
        if (!Options.FingerNumbers || fret <= 0) return 0;
        var on = 0f;
        for (var f = 0; _handsLaid && f < 4; f++)
        {
            if (s < Math.Min(_fingerFirst[f], _fingerLast[f]) || s > Math.Max(_fingerFirst[f], _fingerLast[f])) continue;
            if (MathF.Abs(_fingerTips[f].X - FretX(fret)) < _fretScale.Width(fret) / 2)
                on = MathF.Max(on, (float)Easing.Smooth(_fingerPress[f] * 1.5f) * _handPresence);
        }
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PressLead) break;
            if (note.String == s && note.Fret == fret) on = MathF.Max(on, HeldDown(chart, i, time));
        }
        return Math.Clamp(on, 0, 1);
    }

    /// <summary>A finger label's radius in pixels: as big as the space between the strings at the hand allows.</summary>
    private float LabelRadius(int s, int strings, float x)
    {
        var other = s + 1 < strings ? s + 1 : s - 1;
        if (other < 0 || !Project(new Vector3(x, StringY(s, strings, x), 0), out var a, out _)
            || !Project(new Vector3(x, StringY(other, strings, x), 0), out var b, out _))
        {
            return 9 * _textScale;
        }

        return Math.Clamp(Vector2.Distance(a, b) * 0.5f, 9 * _textScale, 22 * _textScale);
    }

    /// <summary>A finger label from <paramref name="from"/> to <paramref name="to"/> (the same point: a disc).</summary>
    private void FingerLabel(string text, Vector3 from, Vector3 to, float radius, float alpha)
    {
        if (alpha <= 0.02f || !Project(from, out var a, out _) || !Project(to, out var b, out _)) return;
        _shapes.Capsule(a, b, radius + 1.5f * _textScale, Colors.FingerLabelEdge with { W = Colors.FingerLabelEdge.W * alpha });
        _shapes.Capsule(a, b, radius, Colors.FingerLabel with { W = Colors.FingerLabel.W * alpha });
        var middle = (a + b) / 2;
        _text.AddCentered(text, middle.X, middle.Y + radius * 0.05f, radius * 1.45f, Colors.FingerDigit with { W = Colors.FingerDigit.W * alpha }, face: 1);
    }
}
