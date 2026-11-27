using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played. The fretting hand reaches
/// over the strings from above, its fingertips toward the player, or from the player's side
/// (<see cref="ViewOptions.HandsFromBelow"/>); the picking hand hovers over the strings at the picture's bridge-side
/// edge (the real bridge is rarely in the picture). Each hand is one smooth body (<see cref="Fretbuzz.Render.BodyBatch"/>):
/// palm, thumb and fingers melt into each other.
/// Stage G1 (the look): the fretting hand takes the pose of the notes being played from the chart's own fingers and
/// hand positions and eases between poses; the picking hand only follows the string. Fingering, timing and the
/// picking hand's strokes come with the plan built in Game (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>Fingers are drawn thinner than real ones, so the strings under them stay readable.</summary>
    private const float HandSlim = 1f;
    /// <summary>The fretting hand is drawn smaller than a real one: a real hand's fingers are as long as four frets are wide
    /// and would fill the picture; smaller, the whole hand is in it and reads as a hand.</summary>
    private const float FrettingScale = HandScale * 0.6f;
    /// <summary>The hand takes a pose this long before its notes, and eases into it over about this long (seconds).</summary>
    private const float HandLead = 0.12f, HandEase = 0.05f;
    /// <summary>How far a free finger's tip stays off the strings, and how far apart the hand's surfaces melt together.</summary>
    private const float HoverFront = 0.3f, HandBlend = 0.035f;

    private readonly Vector3[] _fingerTips = new Vector3[4];
    private readonly float[] _fingerPress = new float[4];
    private Vector3 _pick;
    private ChartData? _handsChart;
    private double _handsTime;

    private void DrawHands(ChartData chart, double time)
    {
        _frettingHand.Clear();
        _pickingHand.Clear();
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

        float tipRadius = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 0.7f;
        for (var f = 0; f < 4; f++)
        {
            var press = strings[f] >= 0;
            var fret = press ? frets[f] : position + f;
            // A finger presses just behind its fret wire.
            var x = Mirror * (FretScale.Middle(fret) + 0.22f * FretScale.Width(fret));
            var y = press ? StringY(strings[f], n, x) : RowHeight(restString, n, x);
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
    /// The fretting hand over its fingertips. From above: the hand hangs over the strings, its back toward the camera,
    /// the fingers curling down onto the strings with their tips toward the player; the palm lies up and away behind
    /// the strings and fades out. From below: the hand lies low over the board in front of the strings and reaches
    /// away from the player; little of it is in the picture, and nothing of it over the highway.
    /// </summary>
    private void DrawFrettingHand(int strings)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        const float scale = FrettingScale;
        var below = Options.HandsFromBelow;
        // From the fingertips to the knuckles, from the wrist to the fingers, and where the back of the hand faces.
        var toKnuckles = Vector3.Normalize(below ? new Vector3(0, 0.12f, 1) : new Vector3(0, 0.95f, 0.3f));
        var forward = Vector3.Normalize(below ? new Vector3(0, 0.1f, -1) : new Vector3(0, -0.95f, 0.3f));
        var back = Vector3.Normalize(below ? new Vector3(0, 1, 0.1f) : new Vector3(0, 0.3f, 0.95f));
        var across = new Vector3(Mirror, 0, 0); // index to pinky: toward the higher frets
        var bend = below ? 0.84f : 0.72f; // the fingers' reach as a share of their length: straighter where a bent finger would hide its tip

        var middle = Vector3.Zero;
        for (var f = 0; f < 4; f++) middle += _fingerTips[f] / 4;
        var knuckles = middle + toKnuckles * (HandRig.Fingers[HandRig.Index + 1].Length * scale * bend);
        if (below) knuckles.Y = MathF.Max(knuckles.Y, 0.3f);
        // No finger out of reach: the hand comes closer for the furthest fingertip (the others curl more).
        var excess = 0f;
        for (var f = 0; f < 4; f++)
        {
            var d = Vector3.Distance(HandRig.Knuckle(knuckles, across, forward, f, scale), _fingerTips[f]);
            excess = MathF.Max(excess, d - HandRig.Fingers[HandRig.Index + f].Length * scale * 0.94f);
        }
        knuckles -= toKnuckles * (excess * 1.15f);
        var wrist = HandRig.Wrist(knuckles, forward, scale) - back * (6 * scale);
        var pole = below ? Vector3.Normalize(back + forward * 0.35f) : back;
        var palm = HandRig.PalmRadius * scale * HandSlim;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = HandRig.Knuckle(knuckles, across, forward, f, scale);
            // The hand spreads a little toward frets far apart.
            knuckle.X = float.Lerp(knuckle.X, _fingerTips[f].X, 0.12f);
            HandRig.Reach(knuckle, _fingerTips[f], pole, bones, scale, joints);
            AddFinger(_frettingHand, joints, radius, 1, KnuckleOpacity);
            // The hand's body behind this knuckle: only its beginning, fading out (on a guitar the palm is under the
            // neck; here it would lie over the notes coming down the highway).
            var root = wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.6f);
            _frettingHand.Add(root, palm, knuckle - back * (radius * 0.3f), palm * 0.9f, WristOpacity, KnuckleOpacity);

            // A bright pad in the string's colour marks where a finger presses (seen through the hand).
            var press = _fingerPress[f];
            if (press > 0.01f)
            {
                var c = StringColor(NearestString(_fingerTips[f], strings), strings);
                var pad = _fingerTips[f] - Vector3.UnitZ * (radius * 0.5f);
                _handMarks.Add(pad, radius * 0.5f, pad, radius * 0.5f, new Vector4(Vector3.Lerp(new Vector3(c.X, c.Y, c.Z), Vector3.One, 0.45f), 0.95f * press));
            }
        }
        // The thumb lies along the index's side of the palm.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbBase = wrist - across * (26 * scale) + forward * (22 * scale) - back * (10 * scale);
        HandRig.Curl(thumbBase, Vector3.Normalize(forward * 0.85f - across * 0.5f), -back, thumb, scale, 0.15f, 0.3f, 0.25f, joints);
        _frettingHand.Add(wrist - across * (10 * scale), palm, joints[0], thumb.Radius * scale * HandSlim * 1.2f, WristOpacity, KnuckleOpacity);
        AddFinger(_frettingHand, joints, thumb.Radius * scale * HandSlim, KnuckleOpacity, KnuckleOpacity);
        // The arm, fading out.
        _frettingHand.Add(wrist, palm * 1.9f, wrist - forward * (45 * scale), palm * 2f, WristOpacity, 0);
    }

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully; behind the knuckles it fades out).</summary>
    private const float KnuckleOpacity = 0.8f, WristOpacity = 0.35f;

    /// <summary>A finger's three bones, thinner toward the tip.</summary>
    private static void AddFinger(Fretbuzz.Render.BodyBatch hand, ReadOnlySpan<Vector3> joints, float radius, float tip = 1, float knuckle = 1)
    {
        float middle = float.Lerp(knuckle, tip, 0.5f), end = float.Lerp(knuckle, tip, 0.8f);
        hand.Add(joints[0], radius, joints[1], radius * 0.9f, knuckle, middle);
        hand.Add(joints[1], radius * 0.9f, joints[2], radius * 0.8f, middle, end);
        hand.Add(joints[2], radius * 0.8f, joints[3], radius * 0.7f, end, tip);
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
    private const float PickingScale = FrettingScale;

    /// <summary>
    /// The picking hand holding a pick whose point is at <see cref="_pick"/>. The pick stands <paramref name="off"/>
    /// the string, the wrist lies toward <paramref name="arm"/>, and the back of the hand faces <paramref name="back"/>.
    /// </summary>
    private void DrawPickingHand(Vector3 off, Vector3 arm, Vector3 back)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        var along = new Vector3(Mirror, 0, 0); // toward the bridge: index to pinky
        const float scale = PickingScale;
        var unit = scale / HandScale;
        var forward = -arm;

        // Thumb and index hold the pick a little off the string.
        var grip = _pick + off * (0.36f * unit);
        _handMarks.Add(_pick, 0.012f, grip, 0.11f * unit, ViewColors.Pick);

        var knuckles = grip + (arm * 1.15f + back * 0.75f + along * 0.35f) * unit;
        var wrist = HandRig.Wrist(knuckles, forward, scale);
        var palm = HandRig.PalmRadius * scale * HandSlim;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = HandRig.Knuckle(knuckles, along, forward, f, scale);
            if (f == 0)
                HandRig.Reach(knuckle, grip + forward * (0.08f * unit) + along * (0.05f * unit), Vector3.Normalize(back * 0.5f + forward), bones, scale, joints);
            else
                // The other fingers curl loosely into the palm, each a little more than the one before.
                HandRig.Curl(knuckle, forward, -back, bones, scale, 0.75f + 0.1f * f, 1.2f, 0.8f, joints);
            AddFinger(_pickingHand, joints, radius);
            var root = wrist + along * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.6f);
            _pickingHand.Add(root, palm * 1.05f, knuckle - back * (radius * 0.3f), palm * 0.9f, 0.35f, 1);
        }
        // The thumb comes from the wrist's side of the hand and meets the pick from the other side.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale * HandSlim;
        var thumbBase = wrist - along * (26 * scale) + forward * (24 * scale) - back * (8 * scale);
        HandRig.Reach(thumbBase, grip - forward * (0.08f * unit) - along * (0.05f * unit), Vector3.Normalize(back * 0.2f - along), thumb, scale, joints);
        _pickingHand.Add(wrist - along * (10 * scale), palm, joints[0], thumbRadius * 1.2f, 0.35f, 1);
        AddFinger(_pickingHand, joints, thumbRadius);
        // The arm, fading out.
        _pickingHand.Add(wrist, palm * 1.9f, wrist + Vector3.Normalize(arm + along * 0.35f) * (70 * scale), palm * 2.1f, 0.35f, 0);
    }
}
