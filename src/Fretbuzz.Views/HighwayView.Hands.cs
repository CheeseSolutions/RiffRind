using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played. The fretting hand holds the
/// neck as on a guitar: its wrist under and behind the neck, past the highest string's edge, its palm toward the
/// neck's back, its fingers coming around that edge and curling onto the strings; the picking hand hovers over the
/// strings at the picture's bridge-side edge (the real bridge is rarely in the picture). Each hand is one smooth body
/// (<see cref="Fretbuzz.Render.BodyBatch"/>); fingers bend only as a real hand's can (<see cref="HandRig.Flex"/>).
/// Stage G1 (the look): the fretting hand takes the pose of the notes being played from the chart's own fingers and
/// hand positions and eases between poses; the picking hand only follows the string. Fingering, timing and the
/// picking hand's strokes come with the plan built in Game (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>Fingers are drawn thinner than real ones, so the strings under them stay readable.</summary>
    private const float HandSlim = 0.85f;
    private const float FrettingScale = HandScale;
    /// <summary>The hand takes a pose this long before its notes, and eases into it over about this long (seconds).</summary>
    private const float HandLead = 0.12f, HandEase = 0.05f;
    /// <summary>How far a free finger's tip stays off the strings, and how far apart the hand's surfaces melt together.</summary>
    private const float HoverFront = 0.3f, HandBlend = 0.05f;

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

        float tipRadius = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 0.7f * 0.6f;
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

    /// <summary>How far the palm is tilted from standing under the strings toward the player (radians), and where the
    /// knuckles are from the highest string: past its edge and in front of the strings (millimetres of hand).</summary>
    private const float PalmTilt = 0.6f, KnucklesPast = 28f, KnucklesFront = 17f;
    /// <summary>The highway's frets are wider than a real neck's for its string gap: the hand is as much wider.</summary>
    private const float HandWiden = 1.25f;

    /// <summary>
    /// The fretting hand around the neck. The highest string's edge is the neck's far side from the player's thumb: the
    /// bottom of the strings with the low string on top, else the top. The wrist lies past that edge and behind the
    /// strings; the fingers leave the knuckles toward the player and curl back onto the strings.
    /// </summary>
    private void DrawFrettingHand(int strings)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        const float scale = FrettingScale;
        var edge = new Vector3(0, Options.LowStringOnTop ? -1 : 1, 0); // from the strings past the highest one
        float cos = MathF.Cos(PalmTilt), sin = MathF.Sin(PalmTilt);
        var forward = -edge * cos + Vector3.UnitZ * sin; // from the wrist to the fingers
        var volar = -edge * sin - Vector3.UnitZ * cos;   // where the palm faces: the neck
        var across = new Vector3(Mirror, 0, 0);          // index to pinky: toward the higher frets

        var middleX = 0f;
        for (var f = 0; f < 4; f++) middleX += _fingerTips[f].X / 4;
        var edgeY = StringY(strings - 1, strings, middleX);
        var knuckles = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)) + edge * (KnucklesPast * scale) + Vector3.UnitZ * (KnucklesFront * scale);
        Vector3 Knuckle(int f, Vector3 middle)
        {
            var k = middle + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * HandWiden) - forward * (HandRig.KnuckleBack[f] * scale);
            k.X = float.Lerp(k.X, _fingerTips[f].X, 0.15f); // the hand spreads a little toward frets far apart
            return k;
        }
        // No finger out of reach: the hand comes further around the neck for the furthest fingertip (the others curl more).
        var excess = 0f;
        for (var f = 0; f < 4; f++)
            excess = MathF.Max(excess, Vector3.Distance(Knuckle(f, knuckles), _fingerTips[f]) - HandRig.Fingers[HandRig.Index + f].Length * scale * 0.9f);
        knuckles -= edge * (excess * 1.2f);
        var wrist = knuckles - forward * (HandRig.PalmLength * scale);
        var palm = HandRig.PalmRadius * scale * HandSlim;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = Knuckle(f, knuckles);
            HandRig.Flex(knuckle, forward, volar, across, _fingerTips[f], bones, scale, joints);
            AddFinger(_frettingHand, joints, radius, 1, KnuckleOpacity);
            // The hand's body from the wrist to this knuckle, fading out (it is behind the neck).
            var root = wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.7f);
            _frettingHand.Add(root, palm, knuckle + volar * (radius * 0.3f), palm * 0.9f, WristOpacity, KnuckleOpacity);

            // A bright pad in the string's colour marks where a finger presses (seen through the hand).
            var press = _fingerPress[f];
            if (press > 0.01f)
            {
                var c = StringColor(NearestString(_fingerTips[f], strings), strings);
                var pad = _fingerTips[f] - Vector3.UnitZ * (radius * 0.5f);
                _handMarks.Add(pad, radius * 0.45f, pad, radius * 0.45f, new Vector4(Vector3.Lerp(new Vector3(c.X, c.Y, c.Z), Vector3.One, 0.45f), 0.95f * press));
            }
        }
    }

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully; behind the knuckles it fades out).</summary>
    private const float KnuckleOpacity = 0.85f, WristOpacity = 0.2f;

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
    private const float PickingScale = HandScale * 0.7f;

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
                HandRig.Flex(knuckle, forward, -back, along, grip + forward * (0.08f * unit) + along * (0.05f * unit), bones, scale, joints);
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
