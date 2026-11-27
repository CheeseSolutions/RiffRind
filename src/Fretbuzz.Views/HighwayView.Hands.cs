using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played, seen as the player sees
/// their own: the picture looks at the neck from the player's side, through it. The fretting hand's wrist is under
/// the neck and toward the player, its palm faces the player, the thumb lies on the neck's back (nearest), and the
/// fingers go around the highest string's edge to the strings' far side and press them toward the player: one sees
/// their pads. It is drawn over the picture (a ghost seen through the neck). The picking hand hovers over the
/// strings at the picture's bridge-side edge (the real bridge is rarely in the picture). Each hand is one smooth body
/// (<see cref="Fretbuzz.Render.BodyBatch"/>) with creases at the joints and nails; fingers bend only as a real hand's
/// can (<see cref="HandRig.Flex"/>).
/// The fretting hand is where the chart's motion plan has it (<see cref="Fretbuzz.Game.Hands.HandMotion"/>: fingers
/// prepare, stay planted, slide, relax; the hand fades out in rests), and a pressing finger goes with its string's bend or
/// vibrato; the picking hand's pick goes through the strings as the chart's picking plan has it
/// (<see cref="Fretbuzz.Game.Hands.Picking"/>: strokes down and up, strums, tremolo, palm mutes) (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>Fingers are drawn thinner than real ones, so the strings under them stay readable.</summary>
    private const float HandSlim = 1f;
    private const float FrettingScale = HandScale * 0.8f;


    /// <summary>How far a free finger's tip stays off the strings, and how far apart the hand's surfaces melt together.</summary>
    private const float HoverFront = 0.3f, HandBlend = 0.05f;

    private readonly Vector3[] _fingerTips = new Vector3[4];
    private readonly float[] _fingerPress = new float[4];
    private readonly Vector3[] _fingerNear = new Vector3[4];
    private Vector3 _pick;
    private Fretbuzz.Game.Hands.HandPose _handPose;
    private Fretbuzz.Game.Hands.PickPose _pickPose;
    private float _handPresence, _tapping, _restString = 2.5f;

    private void DrawHands(ChartData chart, double time)
    {
        _frettingHand.Clear();
        _pickingHand.Clear();
        _handMarks.Clear();
        _tappingHand.Clear();
        _tapping = 0;
        if (!Options.Hands || chart.Notes.Length == 0) return;
        var n = chart.Strings;

        // Where the plan has the hand now (Game: HandMotion), and where bends and vibrato push the strings.
        chart.Hands.At(time, ref _handPose);
        _handPresence = _handPose.Presence;
        if (_handPresence <= 0.01f) return;
        Span<Vector2> pulls = stackalloc Vector2[n];
        StringPulls(chart, time, pulls);

        // Where each fingertip is along the neck (from the nut). A finger at a fret: just behind its wire; fingers
        // sharing a fret lie side by side in it, the lower finger nearer the nut.
        Span<float> placed = stackalloc float[4], along = stackalloc float[4];
        float tipGap = HandRig.KnuckleGap * FrettingScale * HandWiden * 1.2f; // between a relaxed hand's fingertips
        float thick = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 1.7f; // fingertips never closer
        float fit = 0, weight = 0, rest = 0;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _handPose[f];
            if (finger.Placed <= 0) continue;
            int same = 0, before = 0;
            for (var g = 0; g < 4; g++)
            {
                ref readonly var other = ref _handPose[g];
                if (other.Placed < 0.5f || MathF.Abs(other.Fret - finger.Fret) > 0.5f) continue;
                same++;
                if (g < f) before++;
            }
            var share = same <= 1 ? 0.72f : float.Lerp(0.3f, 0.88f, Math.Min(before, same - 1) / (float)(same - 1));
            placed[f] = FretScale.Wire(finger.Fret - 1) + share * FretScale.Width(finger.Fret);
            // The pressing fingers say where the hand is; one on its way has little say.
            var say = finger.Placed * (0.15f + 0.85f * finger.Press);
            fit += say * (placed[f] - (f - 1.5f) * tipGap);
            rest += say * finger.String;
            weight += say;
        }
        // The hand lies where its placed fingers put it (else at its position); a free finger stays where a relaxed
        // hand has it, between its neighbours (never crossing them).
        var hand = FretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
        if (weight > 0.01f)
        {
            hand = float.Lerp(hand, fit / weight, MathF.Min(1, weight));
            _restString = float.Lerp(_restString, rest / weight, MathF.Min(1, weight));
        }
        for (var f = 0; f < 4; f++)
        {
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            for (var g = 0; g < 4; g++)
            {
                if (g == f || _handPose[g].Placed < 0.5f) continue;
                if (g < f) lo = MathF.Max(lo, placed[g] + thick * (f - g));
                else hi = MathF.Min(hi, placed[g] - thick * (g - f));
            }
            var free = hand + (f - 1.5f) * tipGap;
            free = lo > hi ? (lo + hi) / 2 : Math.Clamp(free, lo, hi);
            // No finger further from its place in the hand than fingers spread (a pressing one decides where the hand is).
            var home = hand + (f - 1.5f) * tipGap;
            var reach = tipGap * float.Lerp(0.9f, 3f, _handPose[f].Press);
            along[f] = Math.Clamp(float.Lerp(free, placed[f], _handPose[f].Placed), home - reach, home + reach);
        }

        float tipRadius = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * HandSlim * 0.7f * 0.6f;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _handPose[f];
            var press = finger.Press * finger.Placed;
            var x = Mirror * along[f];
            var y = RowHeight(float.Lerp(_restString, finger.String, finger.Placed), n, x);
            // A pressing finger goes with its string where a bend or a vibrato pushes it.
            var on = (int)MathF.Round(finger.String);
            if ((uint)on < (uint)n) y += pulls[on].Y * press;
            // The fingertips are on the strings' far side.
            _fingerTips[f] = new Vector3(x, y, LineZ(x, y) - tipRadius - float.Lerp(HoverFront, 0.01f, press));
            _fingerPress[f] = press;
            // A barre: the finger lies flat from its tip to the last string it covers.
            var last = RowHeight(finger.String + finger.Barre, n, x);
            _fingerNear[f] = finger.Barre > 0.5f && press > 0.5f ? new Vector3(x, last, LineZ(x, last) - tipRadius - 0.01f) : _fingerTips[f];
        }
        DrawNeckHand(_frettingHand, n, highEdge: true, _fingerTips, _fingerNear, _fingerPress);

        // The picking hand: over the string being played, at the very edge of the picture on the bridge's side (the
        // pick just inside it, the hand itself mostly past it).
        chart.Picking.At(time, ref _pickPose);
        var pickX = _camX + Mirror * (_halfView - 0.3f);
        var pickY = RowHeight(_pickPose.Row, n, pickX);
        // Through the strings at a stroke, lifted off them in between.
        _pick = new Vector3(pickX, pickY, LineZ(pickX, pickY) + 0.02f + (1 - _pickPose.Through) * 0.1f);
        _tapping = _handPose.Tap.Placed;
        // A palm mute: the hand comes down, its heel on the strings toward the bridge (a pale bar across them).
        var mute = _pickPose.Mute;
        DrawPickingHand(Vector3.UnitZ, Vector3.Normalize(new Vector3(Mirror * 0.7f * mute, 0.2f, 1 - 0.6f * mute)), Vector3.UnitY);
        if (mute > 0.01f)
        {
            var heelX = pickX + Mirror * 0.22f;
            float top = RowHeight(-0.3f, n, heelX), bottom = RowHeight(n - 0.7f, n, heelX);
            var color = new Vector4(1, 1, 1, 0.3f * mute * _handPresence * (1 - _handPose.Tap.Placed));
            _handMarks.Add(new Vector3(heelX, top, LineZ(heelX, top) + 0.03f), 0.035f, new Vector3(heelX, bottom, LineZ(heelX, bottom) + 0.03f), 0.035f, color);
        }

        // Tapping: the picking hand comes onto the neck over the lowest string's edge, one finger on the tapped note
        // (the others hang beside it), and goes back to the strings afterwards.
        ref readonly var tap = ref _handPose.Tap;
        _tapping = tap.Placed;
        if (_tapping <= 0.01f) return;
        Span<Vector3> tips = stackalloc Vector3[4];
        Span<float> presses = stackalloc float[4];
        var tapAlong = FretScale.Wire(tap.Fret - 1) + 0.72f * FretScale.Width(tap.Fret);
        var arriving = (1 - _tapping) * (pickX - Mirror * tapAlong); // it comes in from the bridge's side
        for (var k = 0; k < 4; k++)
        {
            var press = k == 0 ? tap.Press * _tapping : 0;
            var x = Mirror * (tapAlong + k * tipGap) + arriving;
            var y = RowHeight(Math.Clamp(tap.String - (k == 0 ? 0 : 0.6f), 0, n - 1), n, x);
            var on = (int)MathF.Round(tap.String);
            if ((uint)on < (uint)n) y += pulls[on].Y * press;
            tips[k] = new Vector3(x, y, LineZ(x, y) - tipRadius - float.Lerp(HoverFront, 0.01f, press));
            presses[k] = press;
        }
        DrawNeckHand(_tappingHand, n, highEdge: false, tips, tips, presses);
    }

    /// <summary>The height of a (fractional) string index at <paramref name="x"/>.</summary>
    private float RowHeight(float s, int strings, float x) =>
        _shape.RowY(Options.LowStringOnTop ? strings - 1 - s : s, Mirror * x);

    /// <summary>How far the fingers lean away from the player as they leave the knuckles (radians), where the knuckles
    /// are from the highest string: past its edge and toward the player (millimetres of hand), and how far toward the
    /// player the neck's back is, where the thumb lies.</summary>
    private const float PalmTilt = 1.0f, KnucklesPast = 10f, KnucklesNear = -2f, NeckBack = 19f;
    /// <summary>How much further down the camera looks with the hands (the look-at point drops by this, times the zoom), and
    /// how much further toward the player the board in front of the strings then reaches.</summary>
    private const float HandRoom = 1.9f, HandBoard = 1.1f;
    /// <summary>The highway's frets are wider than a real neck's for its string gap: the hand is as much wider.</summary>
    private const float HandWiden = 1.25f;

    /// <summary>
    /// A hand on the neck, seen from the player's side: its fingertips at <paramref name="tips"/> (index to pinky).
    /// <paramref name="highEdge"/>: the fretting hand, which comes around the highest string's edge (the bottom of the
    /// strings with the low string on top, else the top), its thumb on the neck's back; else the picking hand tapping,
    /// which comes over the lowest string's edge, its thumb at that edge. One is the other's mirror image across the neck.
    /// </summary>
    private void DrawNeckHand(Fretbuzz.Render.BodyBatch hand, int strings, bool highEdge, ReadOnlySpan<Vector3> tips, ReadOnlySpan<Vector3> nears, ReadOnlySpan<float> presses)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        const float scale = FrettingScale;
        var edge = new Vector3(0, Options.LowStringOnTop == highEdge ? -1 : 1, 0); // from the strings past the hand's edge
        float cos = MathF.Cos(PalmTilt), sin = MathF.Sin(PalmTilt);
        var forward = -edge * cos - Vector3.UnitZ * sin; // from the wrist to the fingers: along the strings' plane and away
        var volar = -edge * sin + Vector3.UnitZ * cos;   // where the palm faces: the player (and the neck beside it)
        var across = new Vector3(Mirror, 0, 0);          // index to pinky: toward the higher frets

        var middleX = 0f;
        for (var f = 0; f < 4; f++) middleX += tips[f].X / 4;
        var edgeY = StringY(highEdge ? strings - 1 : 0, strings, middleX);
        var knuckles = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)) + edge * (KnucklesPast * scale) + Vector3.UnitZ * (KnucklesNear * scale);
        Vector3 Knuckle(int f, Vector3 middle) =>
            middle + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * HandWiden) - forward * (HandRig.KnuckleBack[f] * scale);
        // No finger out of reach: the hand comes further around the neck for the furthest fingertip (the others curl more).
        var excess = 0f;
        for (var f = 0; f < 4; f++)
            excess = MathF.Max(excess, Vector3.Distance(Knuckle(f, knuckles), tips[f]) - HandRig.Fingers[HandRig.Index + f].Length * scale * 0.9f);
        // Nor closer than a curled finger gets: then the hand drops away from the edge.
        var cramped = 0f;
        for (var f = 0; f < 4; f++)
            if (presses[f] > 0.5f)
                cramped = MathF.Max(cramped, HandRig.Fingers[HandRig.Index + f].Length * scale * 0.38f - Vector3.Distance(Knuckle(f, knuckles), tips[f]));
        knuckles += edge * (excess > 0 ? -excess * 1.2f : MathF.Max(cramped, 0));
        var wrist = knuckles - forward * (HandRig.PalmLength * scale) + volar * (4 * scale);
        var palm = HandRig.PalmRadius * scale * HandSlim;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale * HandSlim;
            var knuckle = Knuckle(f, knuckles);
            // As a real finger bends where that gets it to its string; else the tip is on its string first (a pressing
            // finger that ends beside its string teaches the wrong thing) and the knuckle gives.
            var flat = nears[f] - tips[f];
            if (flat.LengthSquared() > 1e-6f)
            {
                // A barre: the last bone flat on the strings from the tip toward the last string covered; the two
                // bones before it reach its joint from the knuckle, bulging away from the palm.
                var end = tips[f] + Vector3.Normalize(flat) * MathF.Max(bones.Distal * scale, flat.Length());
                float a = bones.Proximal * scale, b = bones.Middle * scale;
                var to = end - knuckle;
                var d = Math.Clamp(to.Length(), MathF.Abs(a - b) + 1e-4f, a + b - 1e-4f);
                var e = Vector3.Normalize(to);
                var side = -volar - Vector3.Dot(-volar, e) * e;
                side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : across;
                var cosA = (a * a + d * d - b * b) / (2 * a * d);
                joints[0] = knuckle;
                joints[1] = knuckle + e * (a * cosA) + side * (a * MathF.Sqrt(MathF.Max(0, 1 - cosA * cosA)));
                joints[2] = end;
                joints[3] = tips[f];
            }
            else if (!HandRig.Flex(knuckle, forward, volar, across, tips[f], bones, scale, joints) && presses[f] > 0.5f)
                HandRig.Reach(knuckle, tips[f], -volar, bones, scale, joints);
            AddFinger(hand, joints, radius, 1, KnuckleOpacity, -volar);

            // A bright pad in the string's colour marks where a finger presses (seen through the hand).
            var press = presses[f];
            if (press > 0.01f)
            {
                // (A barre: one on every string it covers.)
                int from = NearestString(tips[f], strings), until = NearestString(nears[f], strings);
                for (var on = Math.Min(from, until); on <= Math.Max(from, until); on++)
                {
                    var c = StringColor(on, strings);
                    var pad = new Vector3(tips[f].X, StringY(on, strings, tips[f].X), tips[f].Z + radius * 0.5f);
                    if (on == from) pad.Y = tips[f].Y; // with its string where a bend pushes it
                    _handMarks.Add(pad, radius * 0.3f, pad, radius * 0.3f, new Vector4(c.X, c.Y, c.Z, 0.95f * press * _handPresence));
                }
            }
        }
        // The palm, one piece: thick bars across the hand from the knuckles' row down to the wrist, melting together.
        var behind = volar * (HandRig.Fingers[HandRig.Index].Radius * scale * HandSlim * 0.3f);
        for (var row = 0; row < 5; row++)
        {
            var u = row / 4f;
            var wide = float.Lerp(HandWiden, 0.8f, u);
            Vector3 At(int f) => Vector3.Lerp(Knuckle(f, knuckles), wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.75f) + forward * (HandRig.KnuckleBack[f] * scale * (1 - u)), u) - behind;
            hand.Add(At(0), palm * float.Lerp(1.15f, 1.4f, u), At(3), palm * float.Lerp(1.05f, 1.35f, u), PalmOpacity, PalmOpacity);
        }
        hand.Add(Knuckle(0, knuckles) - behind, palm, wrist - across * (1.5f * HandRig.KnuckleGap * scale * 0.75f), palm * 1.2f, PalmOpacity, PalmOpacity);
        hand.Add(Knuckle(3, knuckles) - behind, palm * 0.9f, wrist + across * (1.5f * HandRig.KnuckleGap * scale * 0.75f), palm * 1.2f, PalmOpacity, PalmOpacity);

        // The thumb, from the index's side of the wrist, its nail toward the player. The fretting hand's lies on the
        // neck's back, well to the nut's side of the index (so the two don't lie over each other in the picture); the
        // tapping hand's rests at the neck's edge.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale * HandSlim;
        var thumbBase = wrist - across * (38 * scale * HandWiden) + forward * (24 * scale) + volar * (6 * scale);
        var restY = edgeY - edge.Y * (highEdge ? (strings - 1) * GapAt(middleX) * 0.5f : -6 * scale);
        var rest = new Vector3(tips[0].X - Mirror * (34 * scale * HandWiden), restY, LineZ(middleX, restY) + (highEdge ? NeckBack : NeckBack * 0.5f) * scale + thumbRadius);
        HandRig.Reach(thumbBase, rest, Vector3.UnitZ - across * 0.6f, thumb, scale, joints);
        hand.Add(wrist - across * (12 * scale), palm * 1.1f, joints[0], thumbRadius * 1.25f, PalmOpacity, PalmOpacity);
        AddFinger(hand, joints, thumbRadius, 1, KnuckleOpacity, Vector3.UnitZ);
        // The arm, fading out.
        hand.Add(wrist, palm * 2f, wrist - forward * (50 * scale) + volar * (10 * scale), palm * 2.1f, PalmOpacity, 0);
    }

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully; behind the knuckles it fades out).</summary>
    private const float KnuckleOpacity = 0.85f;
    /// <summary>The palm is nearly solid (times the hand's own faintness), so that one sees where the hand is under the neck.</summary>
    private const float PalmOpacity = 2.5f;

    /// <summary>A finger's three bones, thinner toward the tip, with creases at its joints and a nail facing <paramref name="nail"/>.</summary>
    private static void AddFinger(Fretbuzz.Render.BodyBatch hand, ReadOnlySpan<Vector3> joints, float radius, float tip = 1, float knuckle = 1, Vector3 nail = default)
    {
        if (nail != default)
        {
            // The nail lies on the last bone's back: the given side, squared to the bone.
            var bone = Vector3.Normalize(joints[3] - joints[2]);
            var side = nail - Vector3.Dot(nail, bone) * bone;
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
        _handMarks.Add(_pick, 0.012f, grip, 0.11f * unit, ViewColors.Pick with { W = ViewColors.Pick.W * _handPresence * (1 - _tapping) });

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
