using System.Diagnostics;
using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Views.Guitar;

/// <summary>Chords and notes: gems, tails, verdict effects, the note to play and the marks over them.</summary>
public sealed partial class HighwayView
{
    // (Every view's: NoteLook.)
    private const double RingPeriod = NoteLook.RingPeriod, Effect = NoteLook.Effect, Linger = NoteLook.Linger, Wait = NoteLook.Wait;
    private const double TremoloDash = 0.045;
    /// <summary>How far a vibrato pushes the string at its widest (a bend of a semitone lifts it 0.16).</summary>
    private const float VibratoLift = 0.1f, BendLift = 0.16f;
    /// <summary>The bar's travel is half of all it has at this many semitones (<see cref="BarTravel"/>).</summary>
    private const float BarHalf = 3.3f;
    private const int MaxTailPieces = 600;
    /// <summary>How deep a gem is and how round its edges are (world units); how round a chord frame's corners are (a share of its shorter side).</summary>
    private const float GemDepth = 0.14f, GemRound = 0.04f, ChordRound = 0.22f;

    /// <summary>
    /// A note's gem: a bead of its colour at (x, y, z), tilted with its string. <paramref name="glow"/>: how much it
    /// shines of itself; <paramref name="halo"/>: how much light it throws around itself (near the line, sounding).
    /// </summary>
    private void Gem(float x, float y, float z, float halfX, float halfY, Vector4 color, float slope, float glow = 0, float halo = 0)
    {
        _opaque.Add(new Vector3(x, y, z), new Vector3(halfX, halfY, GemDepth), color, glow: glow, slopeY: slope, shape: BoxShape.Rounded, surface: Surfaces.Note(GemRound));
        if (halo > 0 && Options.Glow)
            _light.Add(new Vector3(x, y, z), new Vector3(halfX + 0.2f, halfY + 0.16f, 0.001f), color with { W = 0.5f * halo }, slopeY: slope, shape: BoxShape.Soft, surface: Surfaces.Soft());
    }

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
            // A pane with rounded corners and a fine bright edge around it, tilted with its strings.
            var tilt = (lowSlope + highSlope) / 2;
            _translucent.Add(center, half, dense ? ViewColors.ChordPaneDense : ViewColors.ChordPane, slopeY: tilt, shape: BoxShape.Soft, surface: Surfaces.Soft(feather: 0.04f, round: ChordRound));
            _translucent.Add(center, half, ViewColors.ChordEdge, slopeY: tilt, shape: BoxShape.Soft, surface: Surfaces.Soft(feather: 0.03f, round: ChordRound, ring: 0.035f));
            if (Options.Theory && !chart.ChordRepeats[c] && chord.Time > time && chart.Theory.ChordNames[c] is { Length: > 0 } name
                && Project(center with { Y = center.Y + half.Y + 0.25f }, out var p, out var scale))
            {
                var size = Math.Clamp(26 * scale, 10, 40) * _textScale;
                _text.AddCentered(name, p.X, p.Y, size, new Vector4(1, 1, 1, 1), face: 1, edge: true);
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
            else y += (float)note.PreBend * BendLift * BendSign(chart, i);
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
            Gem(x, y, z, halfX, halfY, color, slope, glow: 0.2f * glow, halo: glow);
            GemFace(note, x, y, z, halfX, halfY);
            if (note.Fret > 0 && note.Time > time)
            {
                // Its shadow on the lane ties the gem to its fret while it flies, and a faint line of its colour to its string.
                _translucent.Add(new Vector3(x, -0.0125f, z), new Vector3(halfX * 1.15f, 0.001f, 0.2f), ViewColors.Shadow, shape: BoxShape.FloorSoft, surface: Surfaces.Soft());
                _translucent.Add(new Vector3(x, -0.012f, z), new Vector3(halfX, 0.003f, 0.012f), color with { W = 0.3f });
            }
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
        Gem(x, y, z, halfX, halfY, color, slope, glow: 0.15f, halo: 0.7f);
        GemFace(note, x, y, z, halfX, halfY, moving: true);
    }

    /// <summary>
    /// The verdict's effect at the now line (<paramref name="k"/>: 0 → 1 over <see cref="Effect"/>; <see cref="JudgedLook"/>).
    /// A hit: the gem flares white and rises out of its place as it shrinks, its colour flashes along the string, a ring
    /// opens around it and its light falls on the board. A miss: a red mark on the string, and the gem, dimmed, slides
    /// on past the line.
    /// </summary>
    private void JudgedEffect(bool hit, float x, float y, float z, float slope, float halfX, Vector4 color, float k, double age)
    {
        var at = new Vector3(x, y, z + GemDepth + 0.01f);
        if (hit)
        {
            if (k < 0.5f)
            {
                var g = k / 0.5f;
                Gem(x, y + 0.12f * g, z, halfX * (1 - 0.45f * g), 0.085f * (1 - 0.6f * g), Vector4.Lerp(Vector4.One, color, g), slope, glow: 1 - g);
            }
            JudgedLook.Hit(_light, at, halfX, color, k, standing: true, slope);
            if (Options.Glow) JudgedLook.Pool(_light, new Vector3(x, 0.003f, 0.18f), halfX * 1.8f, 0.5f, ViewColors.Hit with { W = 0.4f * (1 - k) * (1 - k) });
        }
        else
        {
            JudgedLook.Miss(_light, at, halfX, k, standing: true, slope);
            Gem(x, y - 0.4f * k * k, z + (float)age * Speed, halfX * 0.9f, 0.07f, ViewColors.Missed, slope);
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
        Gem(x, y, z, halfX, halfY, color, slope, glow: 0.1f, halo: atLine ? 0.8f : 0.3f);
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
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1, edge: true);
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
        var halo = color with { W = 0.3f };
        var slides = note.SlideTarget > 0;
        var vibrato = note.Has(Technique.Vibrato);
        var tremolo = note.Has(Technique.Tremolo);
        var curved = slides || note.MaxBend > 0 || vibrato;
        // Short enough pieces that a curve looks like one: ~18 to a vibrato's wave, 50 a second on a bend or a slide.
        var step = vibrato ? 0.01 : curved ? 0.02 : tremolo ? TremoloDash / 2 : to - from;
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
                _opaque.Add(center, new Vector3(width, 0.03f, half + 0.003f), tailColor, skewX, skewY: skewY, shape: BoxShape.RodZ, surface: Surfaces.Tail);
                // Its light under it: a strip that fades out across, each piece ending where the next begins.
                if (Options.Glow) _light.Add(center with { Y = center.Y - 0.02f }, new Vector3(width * 2.8f, 0.0005f, half), halo, skewX, skewY: skewY, shape: BoxShape.FloorStrip, surface: Surfaces.Soft());
            }
            (t0, p0, z0) = (t1, p1, z1);
        }
    }

    /// <summary>Where a tail is at chart time <paramref name="t"/>: the gem's place (x, y and the board's depth there),
    /// moved along the neck by the slide, lifted by the bend and the vibrato.</summary>
    private Vector3 TailPoint(in GuitarNote note, float x, double t, float toward)
    {
        x = TailX(note, x, t);
        var y = StringY(note.String, _strings, x) + Lift(note, t) * toward;
        return new Vector3(x, y, LineZ(x, y));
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
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, px, white, face: 1, edge: true);
        }
        TechniqueMarks(note, index, p.X, p.Y - px * 1.05f, px);
    }

    /// <summary>
    /// A note's technique marks stacked upward from <paramref name="y"/> (centre of the lowest row) over
    /// <paramref name="x"/> (the gem's face carries the rest, <see cref="GemFace"/>): a bend arrow with the amount ("full", "½"), a vibrato
    /// wave, tremolo slashes.
    /// <paramref name="px"/>: the fret number's size.
    /// </summary>
    private void TechniqueMarks(in GuitarNote note, int index, float x, float y, float px)
    {
        var size = px * 0.85f;
        var row = px * 0.95f;
        var thick = MathF.Max(1.5f, size * 0.12f);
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
        {
            for (var k = -1; k <= 1; k++)
            {
                var tx = x + k * size * 0.28f;
                _shapes.Line(tx - size * 0.14f, y + size * 0.22f, tx + size * 0.14f, y - size * 0.22f, thick, ViewColors.Mark);
            }
        }
    }
}
