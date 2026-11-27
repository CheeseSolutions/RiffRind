using System.Numerics;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// Symbols on a gem's face, so a technique is read where the eye already is: ▼ hammer-on, ▲ pull-off, ▼ under a bar
/// tap, a light X fret-hand mute, a dark X edged light palm mute, a ring harmonic, two rings pinch harmonic, S/P slap
/// and pop, chevrons for a bend (one per half step, pointing the way the string goes), an arrow toward a slide's target.
/// An accent is a bright frame around the gem (3D). Drawn in 2D over the projected face.
/// </summary>
public sealed partial class HighwayView
{
    private enum FaceMark : byte { None, HammerOn, PullOff, Tap, Mute, PalmMute, Harmonic, Pinch, Slap, Pop, Bend, Slide }

    /// <summary>The symbols on <paramref name="note"/>'s gem at (x, y, z), fading with the distance. <paramref name="moving"/>: the note is sounding at the line (its bend and slide marks are then
    /// already shown by the gem itself and left off).</summary>
    private void GemFace(in Note note, float x, float y, float z, float halfX, float halfY, bool moving = false)
    {
        if (note.Has(Technique.Accent))
            Outline(x, y, z, halfX, halfY, 0.035f, 0.018f, new Vector4(1, 1, 1, 1), _opaque, 0.6f, StringSlope(note.String, _strings, x));
        Span<FaceMark> marks = stackalloc FaceMark[3];
        var n = 0;
        var primary = note.Has(Technique.Mute) ? FaceMark.Mute : note.Has(Technique.PalmMute) ? FaceMark.PalmMute :
            note.Has(Technique.PinchHarmonic) ? FaceMark.Pinch : note.Has(Technique.Harmonic) ? FaceMark.Harmonic :
            note.Has(Technique.Tap) ? FaceMark.Tap : note.Has(Technique.HammerOn) ? FaceMark.HammerOn :
            note.Has(Technique.PullOff) ? FaceMark.PullOff : note.Has(Technique.Slap) ? FaceMark.Slap :
            note.Has(Technique.Pop) ? FaceMark.Pop : FaceMark.None;
        if (primary != FaceMark.None) marks[n++] = primary;
        var bendUp = true;
        var bendSteps = moving ? 0 : BendChevrons(note, out bendUp);
        if (bendSteps > 0) marks[n++] = FaceMark.Bend;
        if (!moving && note.SlideTarget > 0 && note.SlideTarget != note.Fret) marks[n++] = FaceMark.Slide;
        if (n == 0) return;

        var faceZ = z + 0.142f;
        if (!Project(new Vector3(x, y, faceZ), out var c, out _) || !Project(new Vector3(x + halfX, y + halfY, faceZ), out var corner, out _)) return;
        float hw = MathF.Abs(corner.X - c.X), hh = MathF.Abs(c.Y - corner.Y);
        if (hh < 2.5f) return;
        if (note.Fret == 0) hh /= 0.6f; // an open string's gem is flatter: its symbols aren't
        // Fades with the fog, as the gem does.
        var alpha = Math.Clamp((Length + z) / (Length * 0.45f), 0, 1);
        if (alpha <= 0.02f) return;
        var light = new Vector4(1, 1, 1, 0.95f * alpha);
        var dark = new Vector4(0.05f, 0.05f, 0.08f, 0.85f * alpha);
        // Each symbol gets a square-ish slot across the face.
        // Larger than the (flat) gem is tall, so they read from afar; a dark edge keeps them apart from the gem.
        var slot = MathF.Min(hh * 3.2f, 2 * hw / n);
        var s = MathF.Min(hh * (note.Chord >= 0 ? 0.95f : 1.35f), slot * 0.42f); // half a symbol; a chord's gems are stacked close
        var thick = MathF.Max(1.5f, s * 0.2f);
        for (var i = 0; i < n; i++)
        {
            var cx = c.X + (i - (n - 1) / 2f) * slot;
            var cy = c.Y;
            switch (marks[i])
            {
                case FaceMark.HammerOn: Triangle(cx, cy, s, down: true, light, dark); break;
                case FaceMark.PullOff: Triangle(cx, cy, s, down: false, light, dark); break;
                case FaceMark.Tap:
                    Triangle(cx, cy + s * 0.15f, s * 0.8f, down: true, light, dark);
                    _shapes.Line(cx - s, cy - s * 0.85f, cx + s, cy - s * 0.85f, thick, light);
                    break;
                case FaceMark.Mute:
                    Cross(cx, cy, s * 1.3f, s * 1.15f, thick * 2.6f, dark);
                    Cross(cx, cy, s * 1.3f, s * 1.15f, thick * 1.7f, light);
                    break;
                case FaceMark.PalmMute:
                    // The mute's X the other way round: dark, edged light (a dead note's gem is grey besides).
                    Cross(cx, cy, s * 1.1f, s * 0.9f, thick * 1.9f, light);
                    Cross(cx, cy, s * 1.1f, s * 0.9f, thick * 1.1f, dark with { W = alpha });
                    break;
                case FaceMark.Harmonic:
                    Ring(cx, cy, s * 0.85f, thick * 1.5f, dark);
                    Ring(cx, cy, s * 0.85f, thick, light);
                    break;
                case FaceMark.Pinch:
                    Ring(cx, cy, s * 0.95f, thick * 1.2f, light);
                    Ring(cx, cy, s * 0.45f, thick * 1.2f, light);
                    break;
                case FaceMark.Slap or FaceMark.Pop:
                    _text.AddCentered(marks[i] == FaceMark.Slap ? "S" : "P", cx, cy - s * 1.25f, s * 2.6f, light, face: 1);
                    break;
                case FaceMark.Bend:
                    for (var k = 0; k < bendSteps; k++)
                    {
                        // Stacked chevrons, one per half step, pointing the way the string moves.
                        var off = (k - (bendSteps - 1) / 2f) * s * 0.55f * (bendUp ? -1 : 1);
                        Chevron(cx, cy + off, s * 0.8f, s * 0.4f, bendUp, thick, light, dark);
                    }
                    break;
                case FaceMark.Slide:
                    var right = Mirror * (note.SlideTarget - note.Fret) > 0;
                    Arrow(cx, cy, s, right, thick, light, dark, dashed: note.SlideTo < 0);
                    break;
            }
        }
    }

    /// <summary>Chevrons for a bend: one per half step (up to 3), and whether the string goes up (a pre-bend that is
    /// released goes down).</summary>
    private static int BendChevrons(in Note note, out bool up)
    {
        up = true;
        if (note.MaxBend <= 0) return 0;
        var start = PreBend(note);
        var last = note.Bend is { Length: > 0 } b ? b[^1].Semitones : note.MaxBend;
        var span = note.MaxBend - start;
        if (start > 0 && last < start - 0.25) { up = false; span = start - last; }
        else if (span < 0.25) return 0; // held pre-bent: the gem's height says it
        return Math.Clamp((int)Math.Round(span), 1, 3);
    }

    /// <summary>The bend a note is struck with (a pre-bend), in semitones; 0 for a note struck straight.</summary>
    internal static double PreBend(in Note note) =>
        note.Bend is { Length: > 0 } bend && bend[0].Time <= note.Time + 1e-3 ? Math.Max(0, bend[0].Semitones) : 0;

    private void Triangle(float cx, float cy, float s, bool down, Vector4 light, Vector4 dark)
    {
        var d = down ? 1 : -1;
        var o = s * 0.25f;
        _shapes.Quad(new(cx - s - o, cy - d * (s * 0.8f + o * 0.6f)), new(cx + s + o, cy - d * (s * 0.8f + o * 0.6f)), new(cx, cy + d * (s * 0.9f + o)), new(cx, cy + d * (s * 0.9f + o)), dark);
        _shapes.Quad(new(cx - s, cy - d * s * 0.8f), new(cx + s, cy - d * s * 0.8f), new(cx, cy + d * s * 0.9f), new(cx, cy + d * s * 0.9f), light);
    }

    private void Cross(float cx, float cy, float w, float h, float thick, Vector4 color)
    {
        _shapes.Line(cx - w, cy - h, cx + w, cy + h, thick, color);
        _shapes.Line(cx - w, cy + h, cx + w, cy - h, thick, color);
    }

    private void Ring(float cx, float cy, float r, float thick, Vector4 color)
    {
        const int Segments = 16;
        float px = cx + r, py = cy;
        for (var i = 1; i <= Segments; i++)
        {
            var a = i * MathF.Tau / Segments;
            float qx = cx + r * MathF.Cos(a), qy = cy + r * MathF.Sin(a);
            _shapes.Line(px, py, qx, qy, thick, color);
            (px, py) = (qx, qy);
        }
    }

    private void Chevron(float cx, float cy, float w, float h, bool up, float thick, Vector4 light, Vector4 dark)
    {
        var d = up ? -1 : 1; // screen y grows downward
        _shapes.Line(cx - w, cy - d * h / 2, cx, cy + d * h / 2, thick * 1.6f, dark);
        _shapes.Line(cx, cy + d * h / 2, cx + w, cy - d * h / 2, thick * 1.6f, dark);
        _shapes.Line(cx - w, cy - d * h / 2, cx, cy + d * h / 2, thick, light);
        _shapes.Line(cx, cy + d * h / 2, cx + w, cy - d * h / 2, thick, light);
    }

    private void Arrow(float cx, float cy, float s, bool right, float thick, Vector4 light, Vector4 dark, bool dashed)
    {
        var d = right ? 1 : -1;
        float x0 = cx - d * s * 1.1f, x1 = cx + d * s * 1.1f;
        _shapes.Line(x0, cy, x1, cy, thick * 1.6f, dark);
        if (dashed) // an unpitched slide: the pressure trails off
        {
            for (var k = 0; k < 3; k++)
            {
                float a = x0 + d * s * 0.75f * k, b = a + d * s * 0.45f;
                _shapes.Line(a, cy, b, cy, thick, light);
            }
        }
        else _shapes.Line(x0, cy, x1, cy, thick, light);
        _shapes.Quad(new(x1 + d * thick, cy), new(x1 - d * s * 0.7f, cy - s * 0.7f), new(x1 - d * s * 0.7f, cy + s * 0.7f), new(x1 - d * s * 0.7f, cy + s * 0.7f), light);
    }
}
