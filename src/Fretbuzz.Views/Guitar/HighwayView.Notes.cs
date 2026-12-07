using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using System.Diagnostics;
using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Songs;

namespace Fretbuzz.Views.Guitar;

/// <summary>Chords and notes: gems, tails, verdict effects, the note to play and the marks over them.</summary>
public sealed partial class HighwayView
{
    // (Every view's: NoteLook.)
    private const double RingPeriod = NoteLook.RingPeriod, Effect = NoteLook.Effect, Linger = NoteLook.Linger, Wait = NoteLook.Wait;
    private const double TremoloDash = 0.045;
    /// <summary>How far a vibrato pushes the string at its widest (a bend of a semitone lifts it 0.16).</summary>
    private const float VibratoLift = 0.1f, BendLift = 0.16f;
    /// <summary>How far the bar moves a tail, down for a dive: at most <see cref="BarDrop"/>, half of it at
    /// <see cref="BarHalf"/> semitones (a dive of an octave mustn't sink a tail through the strings below).</summary>
    private const float BarDrop = 0.4f, BarHalf = 3.3f;
    /// <summary>How much of the bar's colour a tail the bar moves takes, at a whole step and more.</summary>
    private const float BarTint = 0.55f;
    private const int MaxTailPieces = 600;

    private void DrawChords(GuitarChart chart, double time)
    {
        for (var c = chart.FirstChord(time); c < chart.Chords.Length; c++)
        {
            var chord = chart.Chords[c];
            if (chord.Time > time + Ahead) break;
            if (chord.Time < time - 0.1) continue;
            var (minF, maxF, minS, maxS) = chart.ChordFrames[c];
            var (fromFret, toFret) = maxF < 0 ? Neck.OpenSpan(chart, chord.Time) : (minF - 1, maxF);
            float x0 = FretLineX(fromFret), x1 = FretLineX(toFret), cx = (x0 + x1) / 2;
            var y0 = StringY(minS, chart.Strings, cx);
            var y1 = StringY(maxS, chart.Strings, cx);
            var z = Z(chord.Time, time);
            var dense = (chord.Style & ChordStyle.HighDensity) != 0;
            // On the board's curve: deep enough to hold its outer gems, which lie behind the middle ones.
            var cy = (y0 + y1) / 2;
            float zMiddle = LineZ(cx, cy), zEdge = MathF.Min(LineZ(cx, y0), LineZ(cx, y1));
            var center = new Vector3(cx, cy, z + (zMiddle + zEdge) / 2);
            var half = new Vector3(MathF.Abs(x1 - x0) / 2 + 0.06f, MathF.Abs(y1 - y0) / 2 + 0.12f, 0.05f + (zMiddle - zEdge) / 2);
            // The edges tilt with the strings they run along (the strings fan out).
            float slope0 = StringSlope(minS, chart.Strings, cx), slope1 = StringSlope(maxS, chart.Strings, cx);
            var (lowSlope, highSlope) = y0 <= y1 ? (slope0, slope1) : (slope1, slope0);
            _translucent.Add(center, half, dense ? new Vector4(0.85f, 0.85f, 1f, 0.22f) : new Vector4(0.9f, 0.9f, 1f, 0.1f), slopeY: (lowSlope + highSlope) / 2);
            // Frame edges, each at its string's depth.
            var edge = new Vector4(0.9f, 0.9f, 1f, 1f);
            var low = center.Y - half.Y;
            var high = center.Y + half.Y;
            _opaque.Add(new Vector3(cx, low, z + LineZ(cx, low)), new Vector3(half.X, 0.012f, 0.05f), edge, glow: 0.4f, slopeY: lowSlope);
            _opaque.Add(new Vector3(cx, high, z + LineZ(cx, high)), new Vector3(half.X, 0.012f, 0.05f), edge, glow: 0.4f, slopeY: highSlope);
            if (Options.Theory && !chart.ChordRepeats[c] && chord.Time > time && chart.Theory.ChordNames[c] is { Length: > 0 } name
                && Project(center with { Y = center.Y + half.Y + 0.25f }, out var p, out var scale))
            {
                var size = Math.Clamp(26 * scale, 10, 40) * _textScale;
                _text.AddCentered(name, p.X, p.Y, size, new Vector4(1, 1, 1, 1), face: 1);
                if (Options.Numerals && chart.Theory.ChordNumerals[c] is { Length: > 0 } numeral)
                    _text.Add(numeral, p.X + _text.Font.Width(name, size, 1) / 2 + size * 0.2f, p.Y - size * 0.4f, size * 0.62f, ViewColors.Mark, face: 1);
            }
        }
    }

    private void DrawNotes(GuitarChart chart, double time)
    {
        var strings = chart.Strings;
        for (var i = chart.FirstNote(time); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + Ahead) break;
            var end = note.Time + note.Sustain;
            var look = NoteLook.Of(Results, chart, i, time);
            var age = time - note.Time;
            // How long the gem stays at the line. Waiting for the notes: the note to play stays until it is played,
            // nothing else lingers (notes the song passes without judging them are no misses).
            var keep = look.State switch
            {
                null => Linger,
                NoteState.Pending => look.Expected ? double.MaxValue : look.Following ? Linger : Wait,
                _ => look.JudgedAge < Effect ? double.MaxValue : 0,
            };
            if (age > keep && (note.Sustain < 0.05 || end < time)) continue;
            var dense = note.Chord >= 0 && note.Chord < chart.Chords.Length && (chart.Chords[note.Chord].Style & ChordStyle.HighDensity) != 0;
            var color = note.Has(Technique.Mute) ? ViewColors.Muted : StringColor(note.String, strings);
            if (look.State == NoteState.Miss) color = ViewColors.Missed;
            float x, halfX;
            if (note.Fret == 0)
            {
                var (from, to) = Neck.OpenSpan(chart, note.Time);
                float a = FretLineX(from), b = FretLineX(to);
                x = (a + b) / 2;
                halfX = MathF.Abs(b - a) / 2 - 0.05f;
            }
            else
            {
                x = FretX(note.Fret);
                halfX = _fretScale.Width(note.Fret) * 0.4f;
            }
            var y = StringY(note.String, strings, x);

            var tail = color;
            if (note.Sustain >= 0.05 && end > time)
            {
                var technique = Results is { } r && look.State is not null ? r.Technique[i] : NoteState.Pending;
                tail = technique switch
                {
                    NoteState.Miss => ViewColors.Missed,
                    NoteState.Hit => Vector4.Lerp(color, ViewColors.Hit, 0.6f),
                    _ => color,
                };
                DrawTail(note, x, tail, time, BendSign(chart, i));
            }
            // A sustained note: once struck, its gem rides the head of the tail at the line for the whole sustain,
            // where the finger is (along a slide, up with a bend or a vibrato).
            var riding = age >= 0 && end > time && note.Sustain >= 0.05;
            if (riding) Ride(note, ref x, ref y, ref halfX, time, BendSign(chart, i));
            // A pre-bent note flies in at the height it is struck at; so does a pre-dived one.
            else y += (float)note.PreBend * BendLift * BendSign(chart, i) + BarMove(note.Time);
            var lineZ = LineZ(x, y); // where the board's curve puts it
            var slope = StringSlope(note.String, strings, x); // and how its string tilts there
            if (look.Judged && age >= 0)
            {
                if (look.JudgedAge is >= 0 and < Effect) JudgedEffect(look.State == NoteState.Hit, x, y, lineZ, slope, halfX, color, (float)(look.JudgedAge / Effect), age);
                if (riding && look.State != NoteState.Miss) RidingGem(note, x, y, lineZ, slope, halfX, tail);
                continue;
            }
            if (look.Expected)
            {
                ExpectedNote(note, i, look, x, y, lineZ, slope, halfX, color, time);
                continue;
            }
            if (riding)
            {
                RidingGem(note, x, y, lineZ, slope, halfX, tail);
                continue;
            }
            if (dense || age > keep) continue;

            var z = Z(Math.Max(note.Time, time), time) + lineZ;
            var glow = MathF.Max(0, 1 - MathF.Abs((float)(note.Time - time)) / 0.12f);
            var halfY = Neck.GemHalfHeight(note);
            if (note.Has(Technique.Ghost)) halfX *= 0.7f;
            if (note.Fret == 0) halfY *= 0.6f;
            _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, halfY, 0.14f), color, glow: glow, slopeY: slope);
            GemFace(note, x, y, z, halfX, halfY);
            if (note.Fret > 0 && note.Time > time) // a faint line on the floor ties the gem to its fret while it flies
                _translucent.Add(new Vector3(x, -0.012f, z), new Vector3(halfX, 0.003f, 0.012f), color with { W = 0.3f });
            if (note.Time > time) Labels(note, i, x, y, z, time);
        }
    }

    /// <summary>Moves a struck note's gem (<paramref name="x"/>, <paramref name="y"/>, its width) to where its tail is
    /// at the line: along the slide, as wide as the fret it is passing, and up with the bend and the vibrato.</summary>
    private void Ride(in GuitarNote note, ref float x, ref float y, ref float halfX, double time, float toward)
    {
        var p = TailPoint(note, x, time, toward);
        if (note.SlideTarget > 0 && note.Fret > 0)
        {
            halfX = _fretScale.Width((float)note.FretAt(time)) * 0.4f;
        }
        (x, y) = (p.X, p.Y);
    }

    /// <summary>The gem of a sounding sustained note, at the line where its tail is (<see cref="Ride"/>).</summary>
    private void RidingGem(in GuitarNote note, float x, float y, float z, float slope, float halfX, Vector4 color)
    {
        var halfY = Neck.GemHalfHeight(note);
        if (note.Fret == 0) halfY *= 0.6f;
        if (note.Has(Technique.Ghost)) halfX *= 0.7f;
        _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, halfY, 0.14f), color, glow: 0.3f, slopeY: slope);
        GemFace(note, x, y, z, halfX, halfY, moving: true);
    }

    /// <summary>
    /// The verdict's effect at the now line (<paramref name="k"/>: 0 → 1 over <see cref="Effect"/>). A hit: the gem
    /// flares white in its string colour and a green burst grows from its fret, the string lights up. A miss: a red
    /// flash and the gem, dimmed, slides on past the line.
    /// </summary>
    private void JudgedEffect(bool hit, float x, float y, float z, float slope, float halfX, Vector4 color, float k, double age)
    {
        var fade = (1 - k) * (1 - k);
        if (hit)
        {
            if (k < 0.35f)
            {
                var g = k / 0.35f;
                _opaque.Add(new Vector3(x, y, z), new Vector3(halfX * (1 - 0.3f * g), 0.085f * (1 - 0.5f * g), 0.14f), Vector4.Lerp(new Vector4(1, 1, 1, 1), color, g), glow: 1, slopeY: slope);
            }
            _translucent.Add(new Vector3(x, y, z), new Vector3(halfX * (1.1f + 0.9f * k), 0.12f + 0.35f * k, 0.12f + 0.12f * k), ViewColors.Hit with { W = 0.85f * fade }, glow: 1, slopeY: slope);
            _translucent.Add(new Vector3(x, -0.005f, 0), new Vector3(halfX * (1.2f + 0.6f * k), 0.006f, 0.3f + 0.4f * k), ViewColors.Hit with { W = 0.6f * fade }, glow: 1);
            _opaque.Add(new Vector3(x, y, z), new Vector3(halfX * 1.25f, 0.03f, 0.03f), Vector4.Lerp(ViewColors.Hit, color, k), glow: 1 - k, slopeY: slope);
        }
        else
        {
            _translucent.Add(new Vector3(x, y, z), new Vector3(halfX * (1.05f + 0.3f * k), 0.12f + 0.1f * k, 0.12f), ViewColors.Miss with { W = 0.9f * fade }, glow: 1, slopeY: slope);
            _opaque.Add(new Vector3(x, y, z), new Vector3(halfX * 1.25f, 0.03f, 0.03f), ViewColors.Miss, glow: 1 - k, slopeY: slope);
            _opaque.Add(new Vector3(x, y - 0.4f * k * k, z + (float)age * Speed), new Vector3(halfX * 0.9f, 0.07f, 0.12f), ViewColors.Missed, slopeY: slope);
        }
    }

    /// <summary>
    /// The note to play while the song waits for it: its own colour and size (a washed-out, swollen gem hid which string
    /// it was on), a crisp outline that sends rings outward while the song stands still, and its whole string lit at
    /// the line. A wrong attack flashes the outline of every note of it that wasn't heard (on a chord, the string that
    /// is missing), the others stay calm. Its fret number and techniques above it.
    /// </summary>
    private void ExpectedNote(in GuitarNote note, int index, in NoteLook look, float x, float y, float lineZ, float slope, float halfX, Vector4 color, double time)
    {
        var z = Z(Math.Max(note.Time, time), time) + lineZ;
        var atLine = note.Time <= time + 0.02;
        // The song's time stands still while it waits: the rings run on a steady clock.
        var phase = NoteLook.RingPhase;
        var wrong = look.Wrong;
        var halfY = Neck.GemHalfHeight(note);
        if (note.Fret == 0) halfY *= 0.6f;
        // Saturated: lighter shades of the string colours look alike (pale orange, pale yellow, pale pink).
        var bright = color with { W = 1 };
        _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, halfY, 0.14f), color, glow: 0.25f, slopeY: slope); // glow whitens: little of it
        GemFace(note, x, y, z, halfX, halfY);
        if (atLine)
        {
            // The string to play on, lit end to end, and the fret under the note.
            DrawString(note.String, _strings, 0, 0, 0.032f, 0.032f, bright, _opaque, 0.2f, front: 0.001f, how: Vibration.Now);
            _translucent.Add(new Vector3(x, -0.005f, 0), new Vector3(halfX * 1.2f, 0.006f, 0.5f), color with { W = 0.55f }, glow: 0.3f);
            // The outline, and while the song waits a ring leaving it every RingPeriod.
            Outline(x, y, lineZ + 0.16f, halfX, halfY, 0.05f, 0.026f, bright, _opaque, 0.2f, slope);
            if (look.Waiting)
                Outline(x, y, lineZ + 0.16f, halfX, halfY, 0.05f + 0.25f * phase, 0.02f, color with { W = 0.9f * (1 - phase) * (1 - phase) }, _translucent, 0.2f, slope);
            if (wrong > 0)
            {
                Outline(x, y, lineZ + 0.17f, halfX, halfY, 0.07f + 0.1f * (1 - wrong), 0.03f, ViewColors.Wrong with { W = wrong }, _translucent, 0.4f, slope);
                DrawString(note.String, _strings, 0, 0, 0.045f, 0.045f, ViewColors.Wrong with { W = 0.8f * wrong }, _translucent, 0.4f, front: 0.002f, how: Vibration.Now);
            }
        }
        if (!Project(new Vector3(x, y + 0.24f, z), out var p, out var scale)) return;
        var px = Math.Clamp(26 * scale, 14, 40) * _textScale * (atLine ? 1.2f : 1);
        var white = new Vector4(1, 1, 1, 1);
        if (note.Fret > 0 || atLine)
        {
            note.Fret.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1);
        }
        TechniqueMarks(note, index, p.X, p.Y - px * 1.05f, px);
    }

    /// <summary>A rectangle's outline in the strings' plane: four thin bars <paramref name="pad"/> outside the box.</summary>
    private static void Outline(float x, float y, float z, float halfX, float halfY, float pad, float thick, Vector4 color, BoxBatch batch, float glow, float slope = 0)
    {
        float w = halfX + pad, h = halfY + pad;
        // Tilted with the note's string: the long sides run along it, the short ones move with it.
        batch.Add(new Vector3(x, y + h, z), new Vector3(w + thick, thick, thick), color, glow: glow, slopeY: slope);
        batch.Add(new Vector3(x, y - h, z), new Vector3(w + thick, thick, thick), color, glow: glow, slopeY: slope);
        batch.Add(new Vector3(x - w, y - slope * w, z), new Vector3(thick, h, thick), color, glow: glow);
        batch.Add(new Vector3(x + w, y + slope * w, z), new Vector3(thick, h, thick), color, glow: glow);
    }

    /// <summary>
    /// A sustained note's tail: one continuous path from the gem back along the sustain, drawn as boxes laid end to
    /// end and sheared so each one ends where the next begins. Slides ease out of the fret and into the target along
    /// the (narrowing) neck, bends lift the tail along their curve, vibrato swells into a smooth wave, tremolo breaks
    /// the tail into dashes. A soft glow runs under it.
    /// </summary>
    private void DrawTail(in GuitarNote note, float x, Vector4 color, double time, float toward)
    {
        var from = Math.Max(note.Time, time);
        var to = Math.Min(note.Time + note.Sustain, time + Ahead);
        if (to <= from) return;
        var tailColor = color * new Vector4(0.75f, 0.75f, 0.75f, 1);
        var halo = color with { W = 0.16f };
        var slides = note.SlideTarget > 0;
        var vibrato = note.Has(Technique.Vibrato);
        var tremolo = note.Has(Technique.Tremolo);
        var (barLow, barHigh) = _bar.Range(from, to);
        var barred = barHigh - barLow >= GuitarBar.Rest;
        var curved = slides || note.MaxBend > 0 || vibrato || barred;
        // Short enough pieces that a curve looks like one: ~18 to a vibrato's wave, 50 a second on a bend or a slide
        // (or the bar, whose dips are quick).
        var step = vibrato ? 0.01 : barred ? 0.01 : curved ? 0.02 : tremolo ? TremoloDash / 2 : to - from;
        var count = (int)Math.Ceiling((to - from) / step - 1e-6);
        if (count > MaxTailPieces) step = (to - from) / (count = MaxTailPieces);
        var t0 = from;
        var p0 = TailPoint(note, x, t0, toward);
        var z0 = Z(t0, time) + p0.Z;
        for (var k = 0; k < count; k++)
        {
            var t1 = k == count - 1 ? to : from + (k + 1) * step;
            var p1 = TailPoint(note, x, t1, toward);
            var z1 = Z(t1, time) + p1.Z;
            // Tremolo: dashes fixed to the note, so they scroll with it.
            if (!tremolo || (int)(((t0 + t1) / 2 - note.Time) / TremoloDash) % 2 == 0)
            {
                var dz = MathF.Min(-1e-4f, z1 - z0);
                var skewX = (p1.X - p0.X) / dz;
                var skewY = (p1.Y - p0.Y) / dz;
                // A box sheared sideways is thinner across its path: widen it back (up to a point).
                var width = 0.07f * MathF.Min(2.5f, MathF.Sqrt(1 + skewX * skewX));
                var center = new Vector3((p0.X + p1.X) / 2, (p0.Y + p1.Y) / 2, (z0 + z1) / 2);
                var half = -dz / 2;
                // Moved by the bar: in the bar's colour, as far as it is moved.
                var pieceColor = barred ? Vector4.Lerp(tailColor, ViewColors.Bar, BarTint * (float)Math.Min(1, Math.Abs(_bar.At((t0 + t1) / 2)) / 2)) : tailColor;
                _opaque.Add(center, new Vector3(width, 0.03f, half + 0.003f), pieceColor, skewX, skewY: skewY);
                // Paper-thin: translucent boxes blend all their faces, and the end faces of a thicker halo showed as
                // a ladder of stripes along a curving tail.
                _translucent.Add(center with { Y = center.Y - 0.02f }, new Vector3(width * 2.2f, 0.0005f, half), halo, skewX, glow: 0.6f, skewY: skewY);
            }
            (t0, p0, z0) = (t1, p1, z1);
        }
    }

    /// <summary>Where a tail is at chart time <paramref name="t"/>: the gem's place (x, y and the board's depth there),
    /// moved along the neck by the slide, lifted by the bend and the vibrato, and down (or up) with the bar.</summary>
    private Vector3 TailPoint(in GuitarNote note, float x, double t, float toward)
    {
        x = TailX(note, x, t);
        var y = StringY(note.String, _strings, x) + Lift(note, t) * toward + BarMove(t);
        return new Vector3(x, y, LineZ(x, y));
    }

    /// <summary>How far the bar moves what sounds at <paramref name="t"/> on the screen: down for a dive, up when
    /// pulled (the pitch's way, whichever way the strings are drawn), less and less per semitone.</summary>
    private float BarMove(double t)
    {
        var semitones = (float)_bar.At(t);
        // (tanh is half way at atanh ½.)
        return semitones == 0 ? 0 : BarDrop * MathF.Tanh(semitones / BarHalf * 0.5493f);
    }

    /// <summary>Where along the neck (x) a note's tail is at <paramref name="t"/>: moved by the slide.</summary>
    private float TailX(in GuitarNote note, float x, double t)
    {
        if (!note.Slides) return x;
        var slideTo = note.SlideTarget;
        var e = (float)note.SlideShare(t);
        // Along the neck in frets, so the slide covers the wide low frets as a real one does.
        return note.Fret > 0 ? FretX(note.Fret + (slideTo - note.Fret) * e) : x + (FretX(slideTo) - x) * e;
    }

    /// <summary>Which way on the screen note <paramref name="i"/>'s string goes when it is bent or shaken (1 up, −1
    /// down): the way the plan has the hand bend it (<see cref="Fingering.BendToward"/>: toward the higher or the
    /// lower strings), wherever those are drawn.</summary>
    private float BendSign(GuitarChart chart, int i)
    {
        var toward = chart.Fingering.BendToward;
        var way = (uint)i < (uint)toward.Length && toward[i] != 0 ? toward[i] : Music.Guitar.FretHand.BendToward(chart.Notes[i].String, chart.Strings);
        return StringY(1, 2, 0) > StringY(0, 2, 0) ? way : -way;
    }

    /// <summary>How far a note's string is pushed at <paramref name="t"/>, either way: the bend and the vibrato (also
    /// where the string at the now line is pushed to, <see cref="StringPulls"/>).</summary>
    private static float Lift(in GuitarNote note, double t)
    {
        var lift = (float)note.BendAt(t) * BendLift;
        return lift + (float)note.VibratoAt(t) * VibratoLift;
    }

    /// <summary>Fret number and technique marks above an approaching gem.</summary>
    private void Labels(in GuitarNote note, int index, float x, float y, float z, double time)
    {
        if (note.Time - time > 3.5) return;
        if (!Project(new Vector3(x, y + 0.2f, z), out var p, out var scale)) return;
        var px = Math.Clamp(22 * scale, 11, 34) * _textScale;
        var white = new Vector4(1, 1, 1, 0.95f);
        if (Options.FretNumbersOnNotes && note.Fret > 0)
        {
            note.Fret.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1);
        }
        TechniqueMarks(note, index, p.X, p.Y - px * 1.05f, px);
    }

    /// <summary>
    /// A note's technique marks stacked upward from <paramref name="y"/> (centre of the lowest row) over
    /// <paramref name="x"/> (the gem's face carries the rest, <see cref="GemFace"/>): a bend arrow with the amount ("full", "½"), a vibrato
    /// wave, tremolo slashes, and the bar's mark on the note a use of the bar moves first (<see cref="BarMark"/>).
    /// <paramref name="px"/>: the fret number's size.
    /// </summary>
    private void TechniqueMarks(in GuitarNote note, int index, float x, float y, float px)
    {
        var size = px * 0.85f;
        var row = px * 0.95f;
        var thick = MathF.Max(1.5f, size * 0.12f);
        if ((uint)index < (uint)_barMarks.Length && _barMarks[index] is >= 0 and var use)
        {
            BarMark(_bar.Uses[use], x, y, size, thick);
            y -= row;
        }
        if (note.MaxBend > 0)
        {
            var amount = NoteMarks.BendSteps(note.MaxBend);
            var textWidth = _text.Font.Width(amount, size, 1);
            float icon = size * 0.7f, gap = size * 0.12f;
            var left = x - (icon + gap + textWidth) / 2;
            // A string pushed up: right along the fret, then curving up into the head.
            float x0 = left, y0 = y + size * 0.42f, x1 = left + icon * 0.75f, y1 = y - size * 0.2f, head = size * 0.3f;
            float px0 = x0, py0 = y0;
            for (var i = 1; i <= 8; i++)
            {
                var t = i / 8f;
                var u = 1 - t;
                float qx = u * u * x0 + 2 * u * t * x1 + t * t * x1, qy = u * u * y0 + 2 * u * t * y0 + t * t * y1;
                _shapes.Line(px0, py0, qx, qy, thick, ViewColors.Bend);
                (px0, py0) = (qx, qy);
            }
            _shapes.Quad(new(x1, y1 - head), new(x1 + head * 0.7f, y1 + 0.5f), new(x1 - head * 0.7f, y1 + 0.5f), new(x1 - head * 0.7f, y1 + 0.5f), ViewColors.Bend);
            _text.Add(amount, left + icon + gap, y - size * 0.62f, size, ViewColors.Bend, face: 1);
            y -= row;
        }
        if (note.Has(Technique.Vibrato))
        {
            // A smooth wave, two periods.
            float width = size * 1.5f, amp = size * 0.16f, left = x - width / 2, prevX = left, prevY = y;
            for (var i = 1; i <= 16; i++)
            {
                var t = i / 16f;
                float wx = left + width * t, wy = y - amp * MathF.Sin(t * MathF.PI * 4);
                _shapes.Line(prevX, prevY, wx, wy, thick, ViewColors.Mark);
                (prevX, prevY) = (wx, wy);
            }
            y -= row;
        }
        if (note.Has(Technique.Tremolo))
            for (var k = -1; k <= 1; k++)
            {
                var tx = x + k * size * 0.28f;
                _shapes.Line(tx - size * 0.14f, y + size * 0.22f, tx + size * 0.14f, y - size * 0.22f, thick, ViewColors.Mark);
            }
    }

    /// <summary>
    /// The mark of a use of the bar: its shape drawn small (a droop and back for a dip, a droop that stays for a dive,
    /// a rise for a pull, a wide wave for a shake, struck low for a pre-dive) and how far it goes (-1, +½), in the
    /// bar's colour.
    /// </summary>
    private void BarMark(in BarUse use, float x, float y, float size, float thick)
    {
        var amount = NoteMarks.BarSteps(use.Depth);
        var textWidth = _text.Font.Width(amount, size, 1);
        float icon = size * 1.1f, gap = size * 0.12f, amp = size * 0.34f;
        var left = x - (icon + gap + textWidth) / 2;
        float px0 = left, py0 = y;
        for (var i = 0; i <= 12; i++)
        {
            var t = i / 12f;
            var v = use.Shape switch
            {
                BarShape.Vibrato => MathF.Sin(t * MathF.PI * 4) * 0.6f,
                BarShape.Dive => -(float)Songs.Easing.Smooth(t * 1.6),
                BarShape.Predive => -(float)Songs.Easing.Smooth((1 - t) * 1.6),
                BarShape.Pull => MathF.Sin(t * MathF.PI),
                _ => -MathF.Sin(t * MathF.PI),
            };
            float qx = left + icon * t, qy = y - v * amp;
            if (i > 0) _shapes.Line(px0, py0, qx, qy, thick, ViewColors.Bar);
            (px0, py0) = (qx, qy);
        }
        _text.Add(amount, left + icon + gap, y - size * 0.62f, size, ViewColors.Bar, face: 1);
    }
}
