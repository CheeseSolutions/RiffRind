using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played, as the player sees their own
/// when looking at the fretboard. The fretting hand's palm is behind the neck (into the picture) and faces it, the
/// neck's highest-string edge rests where the fingers begin, the thumb lies on the neck's back, and the fingers come
/// around that edge to the front and press the strings into the picture: one sees their backs and nails. It is drawn
/// over the picture (the palm and thumb are seen through the neck). The picking hand hovers over the
/// strings at the picture's bridge-side edge (the real bridge is rarely in the picture). Each hand is one smooth body
/// (<see cref="Fretbuzz.Render.BodyBatch"/>) with creases at the joints and nails; fingers bend only as a real hand's
/// can (<see cref="HandRig.Flex"/>).
/// The fretting hand takes the pose of the notes being played from the chart's fingering (<see cref="Fretbuzz.Game.Hands.Fingering"/>)
/// and eases between poses; the picking hand only follows the string. Timing, preparations and the picking hand's
/// strokes come next (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>Fingers are drawn thinner than real ones, so the strings under them stay readable.</summary>
    private const float HandSlim = 0.85f;
    private const float FrettingScale = HandScale * 0.8f;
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
        var fingering = chart.Fingering;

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
            // The finger the chart's fingering gives the note (none: an open string, the picking hand's tap, the thumb).
            var finger = fingering.Fingers[i];
            if (finger < 1) continue;
            var slot = finger - 1;
            if (strings[slot] >= 0 && strings[slot] <= note.String) continue;
            strings[slot] = note.String;
            frets[slot] = note.Fret;
            position = Math.Min(position, note.Fret - slot);
        }
        if (position == int.MaxValue) position = fingering.PositionAt(struck);
        position = Math.Max(1, position);
        float restString = 0, pressed = 0;
        for (var f = 0; f < 4; f++) if (strings[f] >= 0) { restString += strings[f]; pressed++; }
        restString = pressed > 0 ? restString / pressed : (n - 1) / 2f;

        var snap = !ReferenceEquals(chart, _handsChart) || time < _handsTime || time - _handsTime > 0.5;
        var ease = snap ? 1f : 1 - MathF.Exp(-(float)(time - _handsTime) / HandEase);
        _handsChart = chart;
        _handsTime = time;

        // Where each fingertip is along the neck (from the nut). A pressing finger: just behind its fret wire; fingers
        // sharing a fret lie side by side in it, the lower finger nearer the nut.
        Span<float> along = stackalloc float[4];
        float tipGap = HandRig.KnuckleGap * FrettingScale * HandWiden * 1.2f; // between a relaxed hand's fingertips
        float thick = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 1.7f; // fingertips never closer
        float fit = 0;
        for (var f = 0; f < 4; f++)
        {
            if (strings[f] < 0) continue;
            int same = 0, before = 0;
            for (var g = 0; g < 4; g++)
            {
                if (strings[g] < 0 || frets[g] != frets[f]) continue;
                same++;
                if (g < f) before++;
            }
            var share = same == 1 ? 0.72f : float.Lerp(0.3f, 0.88f, before / (float)(same - 1));
            along[f] = FretScale.Wire(frets[f] - 1) + share * FretScale.Width(frets[f]);
            fit += along[f] - (f - 1.5f) * tipGap;
        }
        // The hand lies where its pressing fingers put it; a free finger stays where a relaxed hand has it, between
        // its neighbours (never crossing them).
        var hand = pressed > 0 ? fit / pressed : FretScale.Middle(position + 1.5f);
        for (var f = 0; f < 4; f++)
        {
            if (strings[f] >= 0) continue;
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            for (var g = 0; g < 4; g++)
            {
                if (strings[g] < 0) continue;
                if (g < f) lo = MathF.Max(lo, along[g] + thick * (f - g));
                else hi = MathF.Min(hi, along[g] - thick * (g - f));
            }
            var free = hand + (f - 1.5f) * tipGap;
            along[f] = lo > hi ? (lo + hi) / 2 : Math.Clamp(free, lo, hi);
        }

        float tipRadius = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 0.7f * 0.6f;
        for (var f = 0; f < 4; f++)
        {
            var press = strings[f] >= 0;
            var x = Mirror * along[f];
            var y = press ? StringY(strings[f], n, x) : RowHeight(restString, n, x);
            // The fingertips are on the strings, on the player's side.
            var target = new Vector3(x, y, LineZ(x, y) + tipRadius + (press ? 0.01f : HoverFront));
            _fingerTips[f] = Vector3.Lerp(_fingerTips[f], target, ease);
            _fingerPress[f] = float.Lerp(_fingerPress[f], press ? 1 : 0, ease);
        }
        DrawFrettingHand(n);

        // The picking hand: over the string being played, at the very edge of the picture on the bridge's side (the
        // pick just inside it, the hand itself mostly past it).
        var pickString = Math.Clamp(lowString <= highString ? lowString : n / 2, 0, n - 1);
        var pickX = _camX + Mirror * (_halfView - 0.3f);
        var pickY = StringY(pickString, n, pickX);
        var pick = new Vector3(pickX, pickY, LineZ(pickX, pickY) + 0.03f);
        _pick = Vector3.Lerp(_pick, pick, ease);
        DrawPickingHand(Vector3.UnitZ, Vector3.Normalize(new Vector3(0, 0.2f, 1)), Vector3.UnitY);
    }

    /// <summary>The height of a (fractional) string index at <paramref name="x"/>.</summary>
    private float RowHeight(float s, int strings, float x) =>
        _shape.RowY(Options.LowStringOnTop ? strings - 1 - s : s, Mirror * x);

    /// <summary>How far the fingers lean away from the player as they leave the knuckles (radians), where the knuckles
    /// are from the highest string: past its edge and toward the player (millimetres of hand), and how far toward the
    /// player the neck's back is, where the thumb lies.</summary>
    private const float PalmTilt = 1.15f, KnucklesPast = 20f, KnucklesBehind = 10f, NeckBack = 19f;
    /// <summary>How much further down the camera looks with the hands (the look-at point drops by this, times the zoom), and
    /// how much further toward the player the board in front of the strings then reaches.</summary>
    private const float HandRoom = 0.8f, HandBoard = 0.4f;
    /// <summary>The highway's frets are wider than a real neck's for its string gap: the hand is as much wider.</summary>
    private const float HandWiden = 1.25f;

    /// <summary>
    /// The fretting hand around the neck, seen from the player's side. The highest string's edge is the neck's far
    /// side from the thumb: the bottom of the strings with the low string on top, else the top.
    /// </summary>
    private void DrawFrettingHand(int strings)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        const float scale = FrettingScale;
        var edge = new Vector3(0, Options.LowStringOnTop ? -1 : 1, 0); // from the strings past the highest one
        float cos = MathF.Cos(PalmTilt), sin = MathF.Sin(PalmTilt);
        // From the wrist to the fingers: out from behind the neck toward the player, past the edge. The palm faces
        // the neck above it; the fingers curl that way, up over the strings and into the picture.
        var forward = edge * cos + Vector3.UnitZ * sin;
        var volar = -edge * sin + Vector3.UnitZ * cos;
        var across = new Vector3(Mirror, 0, 0);          // index to pinky: toward the higher frets

        var middleX = 0f;
        for (var f = 0; f < 4; f++) middleX += _fingerTips[f].X / 4;
        var edgeY = StringY(strings - 1, strings, middleX);
        var knuckles = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)) + edge * (KnucklesPast * scale) - Vector3.UnitZ * (KnucklesBehind * scale);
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
        // Nor closer than a curled finger gets: then the hand drops away from the edge.
        var cramped = 0f;
        for (var f = 0; f < 4; f++)
            if (_fingerPress[f] > 0.5f)
                cramped = MathF.Max(cramped, HandRig.Fingers[HandRig.Index + f].Length * scale * 0.5f - Vector3.Distance(Knuckle(f, knuckles), _fingerTips[f]));
        knuckles += edge * (excess > 0 ? -excess * 1.2f : MathF.Max(cramped, 0));
        var wrist = knuckles - forward * (HandRig.PalmLength * scale);
        var palm = HandRig.PalmRadius * scale * HandSlim;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = Knuckle(f, knuckles);
            HandRig.Flex(knuckle, forward, volar, across, _fingerTips[f], bones, scale, joints);
            AddFinger(_frettingHand, joints, radius, 1, KnuckleOpacity, -volar);

            // The palm from the wrist to this knuckle.
            var root = wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.75f);
            _frettingHand.Add(root, palm * 1.1f, knuckle - volar * (radius * 0.3f), palm * 0.95f, WristOpacity, KnuckleOpacity);

            // A bright pad in the string's colour marks where a finger presses (seen through the hand).
            var press = _fingerPress[f];
            if (press > 0.01f)
            {
                var c = StringColor(NearestString(_fingerTips[f], strings), strings);
                var pad = _fingerTips[f] - Vector3.UnitZ * (radius * 0.5f);
                _handMarks.Add(pad, radius * 0.45f, pad, radius * 0.45f, new Vector4(Vector3.Lerp(new Vector3(c.X, c.Y, c.Z), Vector3.One, 0.45f), 0.95f * press));
            }
        }
        // The thumb: from the index's side of the hand up the neck's back, its pad on the neck, its tip toward the lowest string's edge.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale * HandSlim;
        var thumbBase = wrist - across * (34 * scale * HandWiden) + forward * (30 * scale) + volar * (4 * scale);
        var restY = edgeY - edge.Y * (strings - 1) * GapAt(middleX) * 0.8f;
        var rest = new Vector3(_fingerTips[0].X - Mirror * (22 * scale * HandWiden), restY, LineZ(middleX, restY) - NeckBack * scale - thumbRadius);
        HandRig.Reach(thumbBase, rest, -Vector3.UnitZ - across * 0.6f, thumb, scale, joints);
        _frettingHand.Add(wrist - across * (12 * scale), palm * 1.1f, joints[0], thumbRadius * 1.25f, WristOpacity, KnuckleOpacity);
        AddFinger(_frettingHand, joints, thumbRadius, 1, KnuckleOpacity, -Vector3.UnitZ);
        // The arm, fading out: down from under the neck.
        _frettingHand.Add(wrist, palm * 2f, wrist + Vector3.Normalize(edge - Vector3.UnitZ * 0.5f) * (60 * scale), palm * 2.1f, WristOpacity, 0);
    }

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully; behind the knuckles it fades out).</summary>
    private const float KnuckleOpacity = 0.85f, WristOpacity = 0.2f;

    /// <summary>A finger's three bones, thinner toward the tip, with creases at its joints and a nail facing <paramref name="nail"/>.</summary>
    private static void AddFinger(Fretbuzz.Render.BodyBatch hand, ReadOnlySpan<Vector3> joints, float radius, float tip = 1, float knuckle = 1, Vector3 nail = default)
    {
        if (nail != default)
        {
            // The nail lies on the last bone's back: the given side, squared to the bone.
            // (A bent finger's back is where its middle bone came from; a straight one's is the side given.)
            var bone = Vector3.Normalize(joints[3] - joints[2]);
            var before = Vector3.Normalize(joints[2] - joints[1]);
            var side = before - Vector3.Dot(before, bone) * bone + (nail - Vector3.Dot(nail, bone) * bone) * 0.15f;
            nail = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : default;
        }
        float middle = float.Lerp(knuckle, tip, 0.5f), end = float.Lerp(knuckle, tip, 0.8f);
        hand.Add(joints[0], radius, joints[1], radius * 0.92f, knuckle, middle, creaseA: true, creaseB: true);
        hand.Add(joints[1], radius * 0.92f, joints[2], radius * 0.84f, middle, end, creaseA: true, creaseB: true);
        hand.Add(joints[2], radius * 0.84f, joints[3], radius * 0.74f, end, tip, creaseA: true, nail: nail);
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
            AddFinger(_pickingHand, joints, radius, nail: back);
            var root = wrist + along * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.6f);
            _pickingHand.Add(root, palm * 1.05f, knuckle - back * (radius * 0.3f), palm * 0.9f, 0.35f, 1);
        }
        // The thumb comes from the wrist's side of the hand and meets the pick from the other side.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale * HandSlim;
        var thumbBase = wrist - along * (26 * scale) + forward * (24 * scale) - back * (8 * scale);
        HandRig.Reach(thumbBase, grip - forward * (0.08f * unit) - along * (0.05f * unit), Vector3.Normalize(back * 0.2f - along), thumb, scale, joints);
        _pickingHand.Add(wrist - along * (10 * scale), palm, joints[0], thumbRadius * 1.2f, 0.35f, 1);
        AddFinger(_pickingHand, joints, thumbRadius, nail: back);
        // The arm, fading out.
        _pickingHand.Add(wrist, palm * 1.9f, wrist + Vector3.Normalize(arm + along * 0.35f) * (70 * scale), palm * 2.1f, 0.35f, 0);
    }
}
