using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played. The fretting hand reaches
/// over the neck from the highest string's edge, as a player sees their own; the picking hand hovers over the strings
/// at the picture's bridge-side edge (the real bridge is rarely in the picture).
/// Stage G1 (the look): the fretting hand takes the pose of the notes being played from the chart's own fingers and
/// hand positions and eases between poses; the picking hand only follows the string. Fingering, timing and the
/// picking hand's strokes come with the plan built in Game (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>Fingers are drawn thinner than real ones, so the strings under them stay readable.</summary>
    private const float HandSlim = 0.6f;
    /// <summary>The hand takes a pose this long before its notes, and eases into it over about this long (seconds).</summary>
    private const float HandLead = 0.12f, HandEase = 0.05f;
    /// <summary>How far in front of the strings the knuckles are (a share of the finger's length), and a free finger's tip.</summary>
    private const float KnuckleReach = 0.85f, HoverFront = 0.34f;

    private readonly Vector3[] _fingerTips = new Vector3[4];
    private readonly float[] _fingerPress = new float[4];
    private Vector3 _pick;
    private ChartData? _handsChart;
    private double _handsTime;

    private void DrawHands(ChartData chart, double time)
    {
        _hands.Clear();
        _handMarks.Clear();
        if (!Options.Hands || chart.Notes.Length == 0) return;
        var n = chart.Strings;

        // The notes the hand is on: the last ones struck together, a moment ahead.
        var last = Math.Max(0, ChartData.LowerBound(chart.Notes, time + HandLead, static note => note.Time) - 1);
        var struck = chart.Notes[last].Time;
        var first = last;
        while (first > 0 && chart.Notes[first - 1].Time > struck - 0.002) first--;
        var anchor = chart.HandAt(struck)?.Fret ?? 0;
        if (anchor <= 0)
        {
            anchor = int.MaxValue;
            for (var i = first; i <= last; i++) if (chart.Notes[i].Fret > 0) anchor = Math.Min(anchor, chart.Notes[i].Fret);
            if (anchor == int.MaxValue) anchor = 1;
        }

        // Per finger (index to pinky): the string and fret it presses, the string furthest from the hand's edge for a barre.
        Span<int> strings = stackalloc int[4], frets = stackalloc int[4];
        strings.Fill(-1);
        int position = int.MaxValue, lowString = n, highString = -1;
        for (var i = first; i <= last; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            lowString = Math.Min(lowString, note.String);
            highString = Math.Max(highString, note.String);
            if (note.Fret <= 0 || note.Has(Technique.Tap) || (uint)note.String >= (uint)n) continue;
            var finger = note.Finger is >= 1 and <= 4 ? note.Finger : Math.Clamp(note.Fret - anchor + 1, 1, 4);
            var slot = finger - 1;
            if (strings[slot] >= 0 && strings[slot] <= note.String) continue;
            strings[slot] = note.String;
            frets[slot] = note.Fret;
            position = Math.Min(position, note.Fret - slot);
        }
        if (position == int.MaxValue) position = anchor;
        position = Math.Max(1, position);
        float restString = 0, pressed = 0;
        for (var f = 0; f < 4; f++) if (strings[f] >= 0) { restString += strings[f]; pressed++; }
        restString = pressed > 0 ? restString / pressed : (n - 1) / 2f;

        var snap = !ReferenceEquals(chart, _handsChart) || time < _handsTime || time - _handsTime > 0.5;
        var ease = snap ? 1f : 1 - MathF.Exp(-(float)(time - _handsTime) / HandEase);
        _handsChart = chart;
        _handsTime = time;

        float tipRadius = HandRig.Fingers[HandRig.Index].Radius * HandScale * HandSlim * 0.8f;
        for (var f = 0; f < 4; f++)
        {
            var press = strings[f] >= 0;
            var fret = press ? frets[f] : position + f;
            // A finger presses just behind its fret wire.
            var x = Mirror * (FretScale.Middle(fret) + 0.22f * FretScale.Width(fret));
            var y = press ? StringY(strings[f], n, x) : float.Lerp(RowHeight(restString, n, x), StringY(n - 1, n, x), 0.3f);
            var target = new Vector3(x, y, LineZ(x, y) + tipRadius + (press ? 0.01f : HoverFront));
            _fingerTips[f] = Vector3.Lerp(_fingerTips[f], target, ease);
            _fingerPress[f] = float.Lerp(_fingerPress[f], press ? 1 : 0, ease);
        }
        DrawFrettingHand(n);

        // The picking hand: over the string being played, at the bridge-side edge of the picture.
        var pickString = Math.Clamp(lowString <= highString ? lowString : n / 2, 0, n - 1);
        var pickX = _camX + Mirror * (_halfView - 1.1f);
        var pickY = StringY(pickString, n, pickX);
        var pick = new Vector3(pickX, pickY, LineZ(pickX, pickY) + 0.03f);
        _pick = Vector3.Lerp(_pick, pick, ease);
        DrawPickingHand(Vector3.UnitZ, Vector3.Normalize(new Vector3(0, 0.2f, 1)), Vector3.UnitY);
    }

    /// <summary>The height of a (fractional) string index at <paramref name="x"/>.</summary>
    private float RowHeight(float s, int strings, float x) =>
        _shape.RowY(Options.LowStringOnTop ? strings - 1 - s : s, Mirror * x);

    /// <summary>
    /// The fretting hand reaches for the strings from the player's side, low over the board in front of them, whichever
    /// string is on top: its fingers come into the picture from below and end on their strings, and nothing of it lies
    /// over the notes coming down the highway. (On a guitar the fingers come over the highest string's edge; without a
    /// thumb in the picture the two look the same.)
    /// </summary>
    private void DrawFrettingHand(int strings)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        var body = ViewColors.Hand;
        var faded = body with { W = 0 };

        // The knuckles: a row along the neck, at the height of the fingertips' middle, as far in front of the strings
        // as leaves the fingers a little bent (a strongly bent finger would hide its own tip from the camera).
        float middleX = 0, middleY = 0;
        for (var f = 0; f < 4; f++)
        {
            middleX += _fingerTips[f].X / 4;
            middleY += _fingerTips[f].Y / 4;
        }
        var knuckleY = MathF.Max(0.22f, middleY - 0.12f);
        var reach = HandRig.Fingers[HandRig.Index].Length * HandScale * KnuckleReach;
        var pole = Vector3.Normalize(new Vector3(0, 1, 0.3f));
        var palm = Vector3.Normalize(new Vector3(0, -0.05f, 1));
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * HandScale * HandSlim;
            var x = float.Lerp(middleX + Mirror * (f - 1.5f) * HandRig.KnuckleGap * HandScale, _fingerTips[f].X, 0.25f);
            // The knuckles lie on an arc: the middle finger's furthest out, the pinky's well behind.
            var front = reach + (bones.Length - HandRig.Fingers[HandRig.Index].Length) * HandScale * KnuckleReach;
            var knuckle = new Vector3(x, knuckleY, LineZ(x, knuckleY) + front);
            HandRig.Reach(knuckle, _fingerTips[f], pole, bones, HandScale, joints);

            // A pressing fingertip takes its string's colour, and a bright pad marks where it presses (seen through
            // the hand, whatever lies in front of it): the finger and the note it plays belong together.
            var press = _fingerPress[f];
            var tip = body;
            if (press > 0.01f)
            {
                var c = StringColor(NearestString(_fingerTips[f], strings), strings);
                tip = Vector4.Lerp(body, new Vector4(c.X, c.Y, c.Z, 0.7f), press);
                var pad = _fingerTips[f] - Vector3.UnitZ * (radius * 0.5f);
                _handMarks.Add(pad, radius * 0.55f, pad, radius * 0.55f, new Vector4(Vector3.Lerp(new Vector3(c.X, c.Y, c.Z), Vector3.One, 0.45f), 0.95f * press));
            }
            _hands.Add(joints[0], radius, joints[1], radius * 0.92f, body);
            _hands.Add(joints[1], radius * 0.92f, joints[2], radius * 0.85f, body);
            _hands.Add(joints[2], radius * 0.85f, joints[3], radius * 0.8f, body, tip);
            // The palm is under the neck on a guitar: only its beginning shows, fading out.
            var wrist = knuckle + palm * (30 * HandScale) + new Vector3((middleX - x) * 0.2f, 0, 0);
            _hands.Add(knuckle, radius, wrist, radius * 1.15f, body, faded);
        }
    }

    private int NearestString(Vector3 at, int strings)
    {
        var best = 0;
        var distance = float.MaxValue;
        for (var s = 0; s < strings; s++)
        {
            var d = MathF.Abs(StringY(s, strings, at.X) - at.Y);
            if (d < distance) (best, distance) = (s, d);
        }
        return best;
    }

    /// <summary>The picking hand is drawn smaller than the fretting hand: it is a sign at the picture's edge, not on its frets.</summary>
    private const float PickingScale = HandScale * 0.75f;

    /// <summary>
    /// The picking hand holding a pick whose point is at <see cref="_pick"/>. The pick stands <paramref name="off"/>
    /// the string, the wrist lies toward <paramref name="arm"/>, and the back of the hand faces <paramref name="back"/>.
    /// </summary>
    private void DrawPickingHand(Vector3 off, Vector3 arm, Vector3 back)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        var body = ViewColors.Hand;
        var faded = body with { W = 0 };
        var along = new Vector3(Mirror, 0, 0); // toward the bridge
        const float scale = PickingScale;
        var unit = scale / HandScale;

        // Thumb and index hold the pick a little off the string.
        var grip = _pick + off * (0.36f * unit);
        _handMarks.Add(_pick, 0.012f, grip, 0.11f * unit, ViewColors.Pick);

        var knuckles = grip + (arm * 0.9f + back * 0.5f + along * 0.5f) * unit;
        var wrist = grip + (arm * 3.2f + back * 0.55f + along * 1.0f) * unit;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = knuckles + along * ((f - 0.5f) * HandRig.KnuckleGap * scale) - back * (0.06f * f * unit);
            if (f == 0)
                HandRig.Reach(knuckle, grip - arm * (0.1f * unit), Vector3.Normalize(back * 0.6f - arm), bones, scale, joints);
            else
                // The other fingers curl loosely into the palm.
                HandRig.Curl(knuckle, -arm, -back, bones, scale, 0.55f, 1.25f, 0.9f, joints);
            _hands.Add(joints[0], radius, joints[1], radius * 0.92f, body);
            _hands.Add(joints[1], radius * 0.92f, joints[2], radius * 0.85f, body);
            _hands.Add(joints[2], radius * 0.85f, joints[3], radius * 0.8f, body);
            // The back of the hand, fading out toward the wrist.
            _hands.Add(knuckle, radius * 1.05f, Vector3.Lerp(knuckle, wrist, 0.8f), radius * 1.25f, body, faded);
        }
        // The thumb comes from the wrist's side of the hand and meets the pick from the other side.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale * HandSlim;
        var thumbBase = Vector3.Lerp(knuckles, wrist, 0.55f) - along * (0.75f * unit) - back * (0.1f * unit);
        HandRig.Reach(thumbBase, grip + arm * (0.1f * unit), Vector3.Normalize(back * 0.3f - along), thumb, scale, joints);
        _hands.Add(joints[0], thumbRadius * 1.1f, joints[1], thumbRadius, body);
        _hands.Add(joints[1], thumbRadius, joints[2], thumbRadius * 0.92f, body);
        _hands.Add(joints[2], thumbRadius * 0.92f, joints[3], thumbRadius * 0.85f, body);
    }
}
