using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Views.Guitar;

/// <summary>The neck and what lies on it: frets, inlays, the strings at the now line, hand positions, scales, beats.</summary>
public sealed partial class HighwayView
{
    /// <summary>Where the fret markers lie: on the floor between the strings and the fret numbers.</summary>
    private const float MarkerZ = 0.3f, NumberZ = 0.64f;
    /// <summary>The fretboard in front of the strings, from just behind them to past the fret numbers. The distances in front
    /// of the strings are times the camera's zoom, so the board ends at the picture's edge however wide the picture is.</summary>
    private const float BoardNear = 0.84f, BoardFar = -0.06f;
    private static ReadOnlySpan<int> MarkerFrets => [3, 5, 7, 9, 12, 15, 17, 19, 21, 24];
    /// <summary>The neck's middle and half its width this frame (set by <see cref="DrawNeck"/>).</summary>
    private float _neckCenter, _neckHalf = 10;
    /// <summary>The neck's frets this frame (set by <see cref="DrawNeck"/>).</summary>
    private int _frets = 24;

    private void DrawNeck(GuitarChart chart, double time)
    {
        var frets = _frets;
        var mid = -Length / 2 + 0.5f;
        var half = Length / 2 + 0.5f;
        var neckCenter = _neckCenter = (FretLineX(0) + FretLineX(frets)) / 2;
        var neckHalf = _neckHalf = _fretScale.Wire(frets) / 2 + 0.25f;
        _opaque.Add(new Vector3(neckCenter, -0.08f, mid), new Vector3(neckHalf, 0.05f, half), Colors.Lane);
        // (A rail along each edge: the lane is a thing with an end, not a patch of the backdrop.)
        foreach (var side in (ReadOnlySpan<float>)[-1, 1])
            _opaque.Add(new Vector3(neckCenter + side * neckHalf, -0.024f, mid), new Vector3(0.012f, 0.008f, half), Colors.LaneRail, shape: BoxShape.RodZ, surface: Surfaces.Steel);
        for (var f = 0; f <= frets; f++)
        {
            var c = f == 0 ? Colors.NutLane : f % 12 == 0 ? Colors.OctaveFretLane : Colors.FretLane;
            _opaque.Add(new Vector3(FretLineX(f), -0.02f, mid), new Vector3(f == 0 ? 0.05f : 0.015f, 0.012f, half), c);
        }
        // The fret markers: a faint lane on the usual frets all the way down the highway.
        foreach (var f in MarkerFrets)
        {
            if (f > frets) break;
            _opaque.Add(new Vector3(FretX(f), -0.028f, mid), new Vector3(_fretScale.Width(f) / 2 - 0.02f, 0.004f, half), Colors.MarkerLane);
        }
        // Where the hand is looked for, the neck itself: a fretboard in front of the strings with its fret wires and
        // inlays (two on the octaves), and every wire standing up as a fret bar on the board's side of the strings, with the inlays
        // between the strings as on a real fretboard.
        float near = (BoardNear + (Options.Hands ? HandBoard : 0)) * _zoom, markerZ = MarkerZ * _zoom;
        float boardZ = (near + BoardFar) / 2, boardHalf = (near - BoardFar) / 2;
        Vector4 wood = Colors.Wood, wire = Colors.Wire, bone = Colors.Bone, inlay = Colors.Inlay;
        // The board in front, from the nut to its end past the last fret.
        _opaque.Add(new Vector3(Mirror * (_boardEnd - 0.05f) / 2, -0.03f, boardZ), new Vector3((_boardEnd + 0.05f) / 2, 0.03f, boardHalf), wood, surface: Surfaces.Board);
        // Its binding along the edge under the strings, and the strings' and the hand's shadow on it there.
        _opaque.Add(new Vector3(Mirror * (_boardEnd - 0.05f) / 2, -0.028f, BoardFar - 0.012f), new Vector3((_boardEnd + 0.05f) / 2, 0.03f, 0.012f), Colors.Binding, surface: Surfaces.Bone);
        _translucent.Add(new Vector3(Mirror * (_boardEnd - 0.05f) / 2, 0.0015f, 0.1f), new Vector3((_boardEnd + 0.05f) / 2, 0.001f, 0.22f), Colors.Shadow, shape: BoxShape.FloorSoft,
            surface: Surfaces.Soft(feather: 1, round: 0));
        for (var f = 0; f <= frets; f++)
        {
            var w = f == 0 ? 0.05f : 0.022f;
            _opaque.Add(new Vector3(FretLineX(f), 0.008f, boardZ), new Vector3(w, 0.014f, boardHalf), f == 0 ? bone : wire, shape: BoxShape.RodZ, surface: f == 0 ? Surfaces.Bone : Surfaces.Steel);
            // (Seen through the neck the wires pass in front of the strings: slimmer, so the strings read.)
            FretBar(FretLineX(f), chart.Strings, w * (f == 0 || _face < 0 ? 0.7f : 0.5f), f == 0 ? bone : wire, nut: f == 0);
        }
        // Gaps between strings for the inlays: the middle one, and a quarter in from each side for the octaves' pairs.
        var gaps = chart.Strings - 2;
        int single = gaps / 2, pair = (int)Math.Round(gaps * 0.25, MidpointRounding.ToZero);
        foreach (var f in MarkerFrets)
        {
            if (f > frets) break;
            var x = FretX(f);
            var w = _fretScale.Width(f);
            var r = 0.12f * MathF.Min(1, w);
            var size = new Vector3(r, 0.004f, r);
            if (f % 12 == 0)
            {
                _opaque.Add(new Vector3(x - 0.22f * w, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc, surface: Surfaces.Pearl);
                _opaque.Add(new Vector3(x + 0.22f * w, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc, surface: Surfaces.Pearl);
            }
            else
            {
                _opaque.Add(new Vector3(x, 0.002f, markerZ), size, inlay, shape: BoxShape.FloorDisc, surface: Surfaces.Pearl);
            }

            if (gaps < 0) continue;
            var dot = MathF.Min(0.065f, 0.09f * w);
            if (f % 12 == 0)
            {
                Dot(x, GapY(pair, chart.Strings, x), dot, inlay);
                Dot(x, GapY(gaps - pair, chart.Strings, x), dot, inlay);
            }
            else
            {
                Dot(x, GapY(single, chart.Strings, x), dot, inlay);
            }
        }
        DrawEnds(chart.Strings);
        // The strings at the now line, pulled where a bend or a vibrato pushes them, shimmering where they ring: the
        // string as it is now, and a faint blur as far as it swings either way.
        var pulls = _pulls.AsSpan(0, chart.Strings);
        for (var s = 0; s < chart.Strings; s++)
        {
            var thick = NeckGeometry.StringHalf(s, chart.Strings);
            var color = StringColor(s, chart.Strings);
            // A string is a round wire in its own colour: the low ones wound, as the instrument's set has them.
            var made = StringSurface(chart, s, thick);
            DrawString(s, chart.Strings, pulls[s].X, pulls[s].Y, thick, thick, color, _opaque, StringGlow, how: Vibration.Now, surface: made);
            if (_handsLaid) DrawString(s, chart.Strings, pulls[s].X, pulls[s].Y, thick, thick, color, _stringsOver, StringGlow, how: Vibration.Now, surface: made);
            if (!Rings(s)) continue;
            var blur = color with { W = 0.3f };
            DrawString(s, chart.Strings, pulls[s].X, pulls[s].Y, thick * 0.8f, 0.0005f, blur, _translucent, 0.5f, front: 0.02f, how: Vibration.Above);
            DrawString(s, chart.Strings, pulls[s].X, pulls[s].Y, thick * 0.8f, 0.0005f, blur, _translucent, 0.5f, front: 0.02f, how: Vibration.Below);
        }
    }

    /// <summary>
    /// String <paramref name="s"/> at the now line from behind the nut to past the neck's end, <paramref name="thick"/>
    /// high and <paramref name="deep"/> deep: fanning out toward the bridge with the neck, on the board's curve, and
    /// pushed <paramref name="lift"/> at <paramref name="finger"/> (along the neck from the nut), from where it runs
    /// straight to the nut and to the bridge, and moved by its ring as <paramref name="how"/> says. Drawn in pieces a
    /// fret long (shorter where it rings), each at its depth on the curve.
    /// </summary>
    private void DrawString(int s, int strings, float finger, float lift, float thick, float deep, Vector4 color, BoxBatch batch, float glow,
        float front = 0, Vibration how = Vibration.None, Surface surface = default)
    {
        var row = RowOf(s, strings);
        // From its tuner post to the nut, then a fret at a time, and past the board's end out of the picture.
        var post = Post(row, strings);
        StringPiece(post.X, post.Y, 0, _shape.RowY(row, 0), thick, deep, color, batch, glow, front, _shape.ArchZ(_shape.RowY(row, 0), 0), surface: surface);
        var prev = 0f;
        var presses = PressesOf(s);
        Span<float> corners = stackalloc float[2 + PressesPerString + HeelCorners.Length];
        for (var k = 1; k <= _frets + 1; k++)
        {
            var next = k <= _frets ? _fretScale.Wire(k) : _stringsEnd;
            // The string's corners inside this fret, in order: where a bend pushes it and where fingers press it down.
            var count = 0;
            if (lift != 0 && finger > prev && finger < next) corners[count++] = finger;
            foreach (ref readonly var press in presses)
                if (press.Along > prev && press.Along < next) corners[count++] = press.Along;
            // (Where the pick or a fingertip has it pushed aside.)
            if ((uint)s < (uint)_plucks.Length && _plucks[s] != 0 && _pluckAlong > prev && _pluckAlong < next) corners[count++] = _pluckAlong;
            // (And where a palm mute's heel bends it.)
            if (_heelPress > 0)
            {
                foreach (var c in HeelCorners)
                    if (_heelAlong + c > prev && _heelAlong + c < next) corners[count++] = _heelAlong + c;
            }

            for (var i = 1; i < count; i++)
                for (var j = i; j > 0 && corners[j] < corners[j - 1]; j--) (corners[j], corners[j - 1]) = (corners[j - 1], corners[j]);
            for (var i = 0; i < count; i++)
            {
                if (corners[i] <= prev) continue;
                StringSpan(s, row, prev, corners[i], finger, lift, thick, deep, color, batch, glow, front, how, surface);
                prev = corners[i];
            }
            StringSpan(s, row, prev, next, finger, lift, thick, deep, color, batch, glow, front, how, surface);
            prev = next;
        }
    }

    /// <summary>A stretch of string <paramref name="s"/> between two places along the neck: one straight piece where it is
    /// still, short ones where it rings (broken where the ring starts and at a harmonic's node, so the corners are sharp).</summary>
    private void StringSpan(int s, int row, float along0, float along1, float finger, float lift, float thick, float deep, Vector4 color, BoxBatch batch,
        float glow, float front, Vibration how, Surface surface)
    {
        if (how == Vibration.None || !Rings(s) || along1 <= _rings[s].Start)
        {
            if (how is Vibration.None or Vibration.Now) StringPiece(s, row, along0, along1, finger, lift, thick, deep, color, batch, glow, front, how, surface);
            return;
        }
        ref readonly var ring = ref _rings[s];
        var start = ring.Start;
        if (start > along0)
        {
            // The still part before the ring: only the string itself, the blur has nothing to show there.
            if (how == Vibration.Now) StringPiece(s, row, along0, start, finger, lift, thick, deep, color, batch, glow, front, how, surface);
            along0 = start;
        }
        var node = ring.Node;
        while (along0 < along1)
        {
            var end = MathF.Min(along1, along0 + RingPiece);
            if (node > along0 && node < end) end = node;
            StringPiece(s, row, along0, end, finger, lift, thick, deep, color, batch, glow, front, how, surface);
            along0 = end;
        }
    }

    /// <summary>A straight piece of string <paramref name="s"/> on row <paramref name="row"/> between two places along the neck (from the nut).</summary>
    private void StringPiece(int s, int row, float along0, float along1, float finger, float lift, float thick, float deep, Vector4 color, BoxBatch batch,
        float glow, float front, Vibration how, Surface surface)
    {
        float y0 = _shape.RowY(row, along0) + Pushed(along0, finger, lift) + Vibrated(s, along0, how) + Plucked(s, along0),
            y1 = _shape.RowY(row, along1) + Pushed(along1, finger, lift) + Vibrated(s, along1, how) + Plucked(s, along1);
        var y = (y0 + y1) / 2;
        // Pressed down toward the board where a finger holds it (the board's side is the facing's).
        float d0 = PressDepth(s, along0), d1 = PressDepth(s, along1);
        StringPiece(along0, y0, along1, y1, thick, deep, color, batch, glow, front + _face * (d0 + d1) / 2, _shape.ArchZ(y, (along0 + along1) / 2),
            along1 > along0 ? _face * (d1 - d0) / (along1 - along0) : 0, surface);
    }

    /// <summary>A straight piece of string from (along0, y0) to (along1, y1) at depth <paramref name="z"/> in its
    /// middle, running <paramref name="depthSlope"/> deeper per unit along the neck.</summary>
    private void StringPiece(float along0, float y0, float along1, float y1, float thick, float deep, Vector4 color, BoxBatch batch, float glow, float front, float z,
        float depthSlope = 0, Surface surface = default)
    {
        var half = (along1 - along0) / 2;
        if (half <= 0) return;
        var slope = (y1 - y0) / (along1 - along0);
        var along = along0 + half;
        var y = (y0 + y1) / 2;
        // The slope is per unit along the neck; a left-handed neck runs the other way in x. A tilted box is thinner
        // across its path: thicken it back (the slopes are gentle, this only matters at the first fret).
        batch.Add(new Vector3(Mirror * along, y, z + front), new Vector3(half + thick * MathF.Abs(slope), thick * MathF.Sqrt(1 + slope * slope), deep),
            color, glow: glow, slopeY: Mirror * slope, slopeXZ: Mirror * depthSlope, shape: surface.Radius > 0 ? BoxShape.RodX : BoxShape.Box, surface: surface);
    }

    /// <summary>How much a string at the now line shines of itself (it is a place to look for, not only a wire).</summary>
    private const float StringGlow = 0.18f;

    /// <summary>What string <paramref name="s"/> is: plain steel, or wound where the instrument's set has a wound string
    /// (the windings are drawn several times a real string's size, like the string itself).</summary>
    private static Surface StringSurface(GuitarChart chart, int s, float thick) =>
        chart.Forces.Set.Strings is var wires && (uint)s < (uint)wires.Length && wires[s].Wound ? Surfaces.Wound(1 / (thick * 1.1f)) : Surfaces.Steel;

    /// <summary>How far a string pushed <paramref name="lift"/> at <paramref name="finger"/> is lifted at <paramref name="along"/>:
    /// straight from the nut to the finger and from the finger to the bridge.</summary>
    private float Pushed(float along, float finger, float lift) =>
        lift == 0 || along <= 0 ? 0 : along <= finger ? lift * along / finger : lift * MathF.Max(0, _fretScale.Bridge - along) / (_fretScale.Bridge - finger);

    /// <summary>A fret wire standing up at <paramref name="x"/>, from the floor to above the top string, on the board's
    /// side of the strings and clear of them (<see cref="NeckGeometry.WireZ"/>): in pieces leaning along the board's
    /// curve. The <paramref name="nut"/> stands among the strings: they lie in its slots.</summary>
    private void FretBar(float x, int strings, float halfWidth, Vector4 color, bool nut = false)
    {
        var along = Mirror * x;
        var prev = 0f;
        for (var row = 0; row <= strings; row++)
        {
            var next = row < strings ? _shape.RowY(row, Mirror * x) : _shape.RowY(strings - 1, Mirror * x) + 0.09f;
            // Two leaning pieces per gap, ending where the next begins, so the bar follows the curve.
            const int Pieces = 2;
            var half = (next - prev) / (2 * Pieces);
            for (var k = 0; k < Pieces && half > 0; k++)
            {
                float y0 = prev + half * 2 * k, y1 = y0 + 2 * half;
                float z0 = nut ? LineZ(x, y0) : _shape.WireZ(y0, along), z1 = nut ? LineZ(x, y1) : _shape.WireZ(y1, along);
                _opaque.Add(new Vector3(x, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(halfWidth, half, nut ? 0.03f : NeckGeometry.WireHalf), color, slopeZ: (z1 - z0) / (y1 - y0),
                    shape: BoxShape.RodY, surface: nut ? Surfaces.Bone : Surfaces.Steel);
            }
            prev = next;
        }
    }

    /// <summary>How long a string takes to settle once a bent or shaken note ends.</summary>
    private const double StringRelease = 0.08;
    /// <summary>How long before a pre-bent note its string goes up (at most: not before the note before it ends).</summary>
    private const double PreBendLead = Charts.Guitar.Hands.HandIntent.PreBendDown - Charts.Guitar.Hands.HandIntent.PreBendAfter; // the plan's clock
    /// <summary>How close a bent string comes to the string it pushes along.</summary>
    private const float PushedGap = 0.06f;

    /// <summary>
    /// Where each string is pushed at the now line: (the finger's place along the neck from the nut, the lift), from
    /// the latest note on the string while it bends or shakes; the lift is where its tail is at the line, so the tail
    /// runs into the string's corner. Once the note ends the string settles over <see cref="StringRelease"/>. Open
    /// strings aren't pushed. A lift of 0: a straight string. A string in the way of a bend is pushed along.
    /// </summary>
    private void StringPulls(GuitarChart chart, double time, Span<Vector2> pulls)
    {
        pulls.Clear();
        Span<int> latest = stackalloc int[pulls.Length];
        Span<int> coming = stackalloc int[pulls.Length];
        latest.Fill(-1);
        coming.Fill(-1);
        for (var i = chart.FirstNote(time); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PreBendLead) break;
            if ((uint)note.String >= (uint)latest.Length) continue;
            if (note.Time <= time) latest[note.String] = i; // notes come in time order: the last one wins
            else if (coming[note.String] < 0) coming[note.String] = i;
        }
        for (var s = 0; s < pulls.Length; s++)
        {
            if (latest[s] < 0) continue;
            ref readonly var note = ref chart.Notes[latest[s]];
            if (note.Fret <= 0 || (note.MaxBend <= 0 && !note.Has(Technique.Vibrato))) continue;
            var end = note.Time + note.Sustain;
            var t = Math.Min(time, end);
            // A bend struck again (the next note on the string is at its fret, already bent, and comes while the
            // string would still be on its way): the string is held up between the two, it doesn't settle and rise
            // again; it goes from where this note left it to where the next one wants it.
            if (time > end && coming[s] >= 0 && chart.Notes[coming[s]] is var again && again.Fret == note.Fret && again.PreBend > 0
                && again.Time - end <= PreBendLead && Lift(note, end) is var left && left != 0)
            {
                var held = float.Lerp(left, (float)again.PreBend * BendLift, (float)Easing.Smooth((time - end) / Math.Max(1e-3, again.Time - end)));
                pulls[s] = new Vector2(Mirror * TailX(note, FretX(note.Fret), t), held * BendSign(chart, latest[s]));
                continue;
            }
            var settle = time <= end ? 1 : 1 - Easing.Smooth((time - end) / StringRelease);
            if (settle <= 0) continue;
            pulls[s] = new Vector2(Mirror * TailX(note, FretX(note.Fret), t), Lift(note, t) * (float)settle * BendSign(chart, latest[s]));
        }
        // A pre-bent note: the string goes up before it is struck, once the note before it on the string has ended.
        for (var s = 0; s < pulls.Length; s++)
        {
            if (coming[s] < 0) continue;
            ref readonly var next = ref chart.Notes[coming[s]];
            var bend = next.PreBend;
            if (next.Fret <= 0 || bend <= 0) continue;
            var from = next.Time - PreBendLead;
            // (With the ghost hands, once its finger is down: the finger bends it.)
            if (Options.Hands && coming[s] < chart.Fingering.Intent.PreBendFrom.Length && !double.IsNaN(chart.Fingering.Intent.PreBendFrom[coming[s]]))
                from = Math.Max(from, Math.Min(chart.Fingering.Intent.PreBendFrom[coming[s]], next.Time - 0.06));
            if (latest[s] >= 0)
            {
                ref readonly var before = ref chart.Notes[latest[s]];
                from = Math.Max(from, before.Time + before.Sustain);
            }
            var lift = (float)(bend * BendLift * Easing.Smooth((time - from) / Math.Max(1e-3, next.Time - from)));
            if (lift > MathF.Abs(pulls[s].Y)) pulls[s] = new Vector2(Mirror * FretX(next.Fret), lift * BendSign(chart, coming[s]));
        }
        // A string bent far enough reaches the next one in its way and takes it along, as the fingertips behind a
        // bend do on a guitar; that one may push the next in turn. [EST: whether strings gather under the fingertips
        // or ahead of them was not found.] Upward first, row by row, then downward.
        for (var row = 0; row + 1 < pulls.Length; row++) PushAlong(pulls, row, 1);
        for (var row = pulls.Length - 1; row > 0; row--) PushAlong(pulls, row, -1);
    }

    private void PushAlong(Span<Vector2> pulls, int row, int way)
    {
        int s = RowString(row, pulls.Length), next = RowString(row + way, pulls.Length);
        var needed = way * pulls[s].Y - _shape.Gap(pulls[s].X) + PushedGap;
        if (needed > 0 && pulls[next].Y == 0) pulls[next] = new Vector2(pulls[s].X, way * needed);
    }

    /// <summary>The string on row <paramref name="row"/> from the bottom (the inverse of <see cref="StringY"/>).</summary>
    private int RowString(int row, int strings) => Options.LowStringOnTop ? strings - 1 - row : row;

    /// <summary>The height halfway between strings <paramref name="gap"/> and <paramref name="gap"/> + 1.</summary>
    private float GapY(int gap, int strings, float x) => (StringY(gap, strings, x) + StringY(gap + 1, strings, x)) / 2;

    /// <summary>A round inlay between the strings: in the board's face where the neck faces the player; seen through
    /// the neck it stands just behind the strings instead (in front of them it would cover the notes).</summary>
    private void Dot(float x, float y, float r, Vector4 color) =>
        _opaque.Add(new Vector3(x, y, _face < 0 ? _shape.BoardZ(y, Mirror * x) : LineZ(x, y) - 0.03f), new Vector3(r, r, 0.004f), color, shape: BoxShape.Disc, surface: Surfaces.Pearl);

    private void DrawHandPositions(GuitarChart chart, double time)
    {
        var hands = chart.HandPositions;
        var start = Math.Max(0, GuitarChart.LowerBound(hands, time, static h => h.Time) - 1);
        for (var i = start; i < hands.Length; i++)
        {
            var h = hands[i];
            if (h.Time > time + Ahead) break;
            var end = i + 1 < hands.Length ? hands[i + 1].Time : time + Ahead;
            var from = Math.Max(h.Time, time);
            var to = Math.Min(end, time + Ahead);
            if (to <= from) continue;
            var z0 = Z(from, time);
            var z1 = Z(to, time);
            var x0 = FretLineX(h.Fret - 1);
            var x1 = FretLineX(h.Fret - 1 + Math.Max(1, h.Width));
            _translucent.Add(new Vector3((x0 + x1) / 2, -0.012f, (z0 + z1) / 2), new Vector3(MathF.Abs(x1 - x0) / 2, 0.004f, (z0 - z1) / 2),
                Colors.HandZone);
            // (Its two sides drawn crisp: where the hand's frets end is read from far up the lane.)
            _translucent.Add(new Vector3(x0, -0.008f, (z0 + z1) / 2), new Vector3(0.014f, 0.002f, (z0 - z1) / 2), Colors.HandZoneEdge);
            _translucent.Add(new Vector3(x1, -0.008f, (z0 + z1) / 2), new Vector3(0.014f, 0.002f, (z0 - z1) / 2), Colors.HandZoneEdge);
        }
    }

    /// <summary>
    /// The scale of the passage being played, on the strings at the now line (<see cref="ScalePhrase.Positions"/>): a
    /// dashed outline of a note on every fret of the scale (gold on its root), so a note of the scale lands inside one.
    /// Fades in a second before the passage. A passage that moves along the neck shows the frets around the hand only
    /// (the hand position a moment ahead, so the outlines are there before the notes).
    /// </summary>
    /// A chord picked string by string (<see cref="ChartTheory.Arpeggios"/>) shows its own notes instead: the shape the
    /// hand holds, its root gold, each note's degree in the chord.
    private void DrawScalePositions(GuitarChart chart, double time)
    {
        const double FadeIn = 1.0, FadeOut = 0.4, ChordFade = 0.25;
        if (!Options.Theory || !Options.ScalePositions) return;
        var theory = chart.Theory;
        ScalePosition[] positions;
        float fade;
        int from = 0, to = int.MaxValue;
        // (The chord fades in a moment before its first note, so that the next chord's shape isn't drawn over this one's.)
        if (theory.ArpeggioAt(time, ahead: ChordFade) is var a and >= 0)
        {
            var held = theory.Arpeggios[a];
            positions = theory.ArpeggioPositions[a];
            fade = (float)Math.Clamp(Math.Min((time - held.Start + ChordFade) / ChordFade, (held.End - time) / ChordFade), 0, 1);
        }
        else
        {
            var p = theory.PhraseAt(time - FadeOut, ahead: FadeIn + FadeOut);
            if (p < 0) return;
            var phrase = theory.Phrases[p];
            var neck = theory.Necks[p];
            positions = neck.Positions;
            fade = (float)Math.Clamp(Math.Min((time - phrase.Start + FadeIn) / 0.5, (phrase.End + FadeOut - time) / FadeOut), 0, 1);
            if (neck.Wanders && chart.HandAt(time + 0.5) is { } hand)
            {
                from = hand.Fret - 1;
                to = hand.Fret + Math.Max(4, hand.Width); // the hand's reach
            }
        }
        if (fade <= 0) return;
        var capo = chart.Part.Capo;
        foreach (var position in positions)
        {
            if (position.String >= chart.Strings) continue;
            if (position.Fret > capo && (position.Fret < from || position.Fret > to)) continue;
            // A note's size, a little bigger so the note fits inside; an open string: a short one just behind the nut.
            const float Margin = 0.02f;
            float x, halfX;
            if (position.Fret > capo)
            {
                x = FretX(position.Fret);
                halfX = _fretScale.Width(position.Fret) * 0.4f + Margin;
            }
            else
            {
                x = FretLineX(capo) - Mirror * 0.14f;
                halfX = 0.1f;
            }
            var color = position.Root ? Colors.Mark with { W = 0.95f * fade } : new Vector4(1, 1, 1, 0.7f * fade);
            var (y, z, slope) = StringAt(position.String, chart.Strings, x);
            DashedOutline(x, y, z, slope, halfX, 0.078f, color); // no taller than a note: a gap stays between strings
            // The degree inside the outline, where the note will land; a finger's number takes its place.
            if (Options.ScaleDegrees && position.Degree.Length > 0 && Project(new Vector3(x, y, z), out var at, out var scale))
            {
                _text.AddCentered(position.Degree, at.X, at.Y, Math.Clamp(17 * scale, 11, 28) * _textScale, (position.Root ? Colors.Mark : new Vector4(1, 1, 1, 1)) with { W = fade * (1 - FingerLabelOn(chart, position.String, position.Fret, time)) },
                    edge: true); // (over its string)
            }
        }
    }

    /// <summary>
    /// Where string <paramref name="s"/> lies at <paramref name="x"/> when nothing pushes it: its height, its depth and
    /// its slope. On the neck it is on the board's curve; behind the nut it runs straight to its tuner post.
    /// </summary>
    private (float Y, float Z, float Slope) StringAt(int s, int strings, float x)
    {
        var along = Mirror * x;
        if (along >= 0)
        {
            var y = StringY(s, strings, x);
            return (y, LineZ(x, y), StringSlope(s, strings, x));
        }
        var row = RowOf(s, strings);
        var post = Post(row, strings);
        var nut = _shape.RowY(row, 0);
        var slope = (nut - post.Y) / -post.X;
        return (nut + slope * along, _shape.ArchZ(nut, 0), Mirror * slope);
    }

    /// <summary>
    /// A dashed rectangle around the string at (x, y, z), in the strings' own surface: every dash lies where the board's
    /// curve puts it (<see cref="LineZ"/>). Nearer the camera, which looks down on the neck, it would be seen below its
    /// string. A note that lands covers it.
    /// </summary>
    private void DashedOutline(float x, float y, float z, float slope, float halfX, float halfY, Vector4 color)
    {
        const float Line = 0.009f, Dash = 0.05f, Glow = 0.6f;
        var off = z - LineZ(x, y); // (behind the nut the strings leave the curve)
        // Across: dashes with gaps as long, starting and ending on a dash so the corners are drawn.
        var across = Math.Max(2, (int)MathF.Round(halfX * 2 / (Dash * 2))) * 2 - 1;
        var piece = halfX * 2 / across;
        // Up the sides: a dash at each corner (the middle left open).
        var side = halfY * 0.6f;
        foreach (var edge in (ReadOnlySpan<float>)[-1, 1])
        {
            for (var i = 0; i < across; i += 2)
            {
                var cx = x - halfX + piece * (i + 0.5f);
                var cy = y + slope * (cx - x) + edge * halfY; // along the string, which tilts as the strings fan out
                _translucent.Add(new Vector3(cx, cy, LineZ(cx, cy) + off), new Vector3(piece / 2, Line, Line), color, glow: Glow, slopeY: slope);
            }
            foreach (var end in (ReadOnlySpan<float>)[-1, 1])
            {
                var sx = x + end * halfX;
                var outer = y + slope * (sx - x) + edge * halfY;
                var inner = outer - edge * side;
                float zOuter = LineZ(sx, outer), zInner = LineZ(sx, inner);
                _translucent.Add(new Vector3(sx, (outer + inner) / 2, (zOuter + zInner) / 2 + off), new Vector3(Line, side / 2, Line), color, glow: Glow,
                    slopeZ: (zOuter - zInner) / (outer - inner));
            }
        }
    }

    private void DrawBeats(GuitarChart chart, double time)
    {
        for (var i = chart.FirstBeat(time); i < chart.Beats.Length; i++)
        {
            var b = chart.Beats[i];
            if (b.Time > time + Ahead) break;
            if (b.Time < time - 0.15) continue;
            var z = Z(b.Time, time);
            var down = b.IsDownbeat;
            LaneScene.Beat(_opaque, Colors, _neckCenter, _neckHalf, -0.018f, z, down);
            if (down && b.Time > time && Project(new Vector3(FretLineX(0) - Mirror * 0.7f, 0, z), out var p, out var scale))
            {
                b.Measure.TryFormat(_buffer, out var n);
                _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, Math.Clamp(16 * scale, 8, 22) * _textScale, Colors.BarNumber, edge: true);
            }
        }
    }

    private void DrawFretNumbers(GuitarChart chart, double time)
    {
        var hand = chart.HandAt(time);
        for (var f = 1; f <= _frets; f++)
        {
            if (!Project(new Vector3(FretX(f), 0.01f, NumberZ * _zoom), out var p, out var scale)) continue;
            var inHand = hand is { } h && f >= h.Fret && f < h.Fret + Math.Max(1, h.Width);
            f.TryFormat(_buffer, out var n);
            _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y, Math.Clamp(13 * scale, 9, 26) * _textScale,
                inHand ? new Vector4(1, 1, 1, 1) : Colors.FretNumber, face: inHand ? 1 : 0, edge: true);
        }
    }
}
