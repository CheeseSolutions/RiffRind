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

/// <summary>The picking hand as it is drawn: with a pick, with its fingers, tapping; the pick; the marks of its strokes.</summary>
public sealed partial class HighwayView
{
    /// <summary>How high over the strings the tapping hand's knuckles are (millimetres of hand): its curled fingers
    /// clear the strings under them.</summary>
    private const float TapKnuckles = 34f;

    /// <summary>
    /// The picking hand tapping, the fingertip of <paramref name="finger"/> (0 index, 1 middle: the plan's, the
    /// middle while the hand holds a pick) at <paramref name="tip"/>: the hand points along the neck toward the nut
    /// with its palm to the strings, the tapping finger reaching out and down to its string, the other fingers curled
    /// into a loose fist over the strings. With the index tapping the thumb rests on the neck's edge by the lowest
    /// string (the side <paramref name="bass"/> points to) as an anchor; with the middle finger tapping, thumb and
    /// index keep hold of the pick (Guitar World; docs/fingering.md, section 4b). The forearm comes from the bridge's side.
    /// </summary>
    private void DrawTappingHand(Vector3 tip, int strings, Vector3 bass, float press, int finger)
    {
        var scale = FrettingScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        var away = -Front;
        var forward = -toBridge;   // from the wrist to the fingers: toward the nut
        var volar = Front;         // the palm: toward the strings
        var across = -bass;        // index to little finger: away from the lowest string, where the thumb is
        ref readonly var index = ref _hand.Bones(finger);
        // The tapping finger's knuckle: behind its tip toward the bridge and over the strings, the finger nearly straight.
        var height = TapKnuckles * scale;
        var reach = index.Length * scale * 0.9f;
        var knuckle = tip + toBridge * MathF.Sqrt(MathF.Max(reach * reach - height * height, 0)) + away * height;
        var frame = new PalmFrame(default, forward, across, volar, scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(finger)) * scale };
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        // The others curl into the palm, each a little more than the one before (an index holding the pick: less, toward the thumb).
        for (var f = 0; f < 4; f++) posture[f] = f < finger ? new() { Knuckle = 0.9f, Middle = 1.3f, End = 0.7f } : new() { Knuckle = 1.3f + 0.08f * f, Middle = 1.7f, End = 1.2f };
        // It comes down on its tip.
        var reached = HandSolver.Touch(_hand, finger, _hand.Axes(frame, finger, posture.Cup), scale, tip, out posture[finger], Vector3.Normalize(volar + forward * 0.5f), press);
        // The thumb, its pad on the neck's edge by the lowest string, a little toward the bridge from the index's knuckle.
        var thumbRadius = _hand[HandAnatomy.Thumb].AtTip * scale;
        var edgeX = knuckle.X + Mirror * (12 * scale);
        var edgeY = StringY(0, strings, edgeX) + bass.Y * (GapAt(edgeX) * 0.6f + thumbRadius);
        var edge = new Vector3(edgeX, edgeY, LineZ(edgeX, edgeY) + _face * thumbRadius);
        // (Holding the pick: the thumb on the index's side, where the pick is.)
        if (finger > 0)
        {
            Span<Vector3> joints = stackalloc Vector3[4];
            HandAnatomy.Bend(_hand.Axes(frame, 0, posture.Cup), _hand.Bones(0), scale, posture.Index, joints);
            edge = Vector3.Lerp(joints[2], joints[3], 0.5f) - across * thumbRadius;
        }
        HandSolver.Oppose(_hand, frame, edge, out posture.Thumb);
        _tapPlace = new(frame, posture, frame.Wrist - forward * (ArmShown * scale) + away * (0.2f * ArmShown * scale), KnuckleOpacity,
            reached ? default : tip, -volar);
    }

    /// <summary>The plucking hand (millimetres of hand unless said): how far over the strings its knuckles are; how
    /// far toward the bass strings from the index's home string the index's knuckle is; how far toward the neck from
    /// the index the thumb plays (Niedt: the thumb ahead of the fingers, never behind the index); how far further into
    /// the picture than a pick the hand is (world units); how far off its string a waiting fingertip hovers (low: it is
    /// about to play) and how
    /// far a finger pulls through a string (strings). [EST: by eye.]</summary>
    private const float PluckKnuckles = 30f, PluckBack = 24f, ThumbAhead = 30f, PluckInside = 0.5f, PluckHover = 0.05f, PluckPull = 0.7f;
    /// <summary>A slap comes from this far off the strings and a pop pulls its string this far from the board
    /// (world units); with its heel on the strings (a palm mute) the hand's knuckles are this share lower. [EST: by eye.]</summary>
    private const float SlapFrom = 0.3f, PopAway = 0.12f, MutedLower = 0.35f;

    /// <summary>
    /// The picking hand playing with its fingers (<paramref name="pose"/>), at <paramref name="x"/> along the strings:
    /// the forearm comes from the bridge's side over the bass strings, the palm faces the strings, the fingers hang
    /// from the knuckles onto their strings (index nearest the neck), the thumb reaches toward the neck onto the bass
    /// strings. A finger waits over its string, is planted on it, and pulls through toward the palm (the thumb away
    /// from it); with rest strokes it comes to rest on the next string. Braced: ring and little finger reach for
    /// the guitar's top. <paramref name="bass"/>: the way to the lowest string.
    /// </summary>
    private void DrawPluckingHand(int strings, Vector3 bass, in PluckPose pose, float x)
    {
        var scale = PickingScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        var away = -Front;
        var treble = -bass;
        var forward = Vector3.Normalize(treble - toBridge * 0.45f);                              // wrist to fingers: across the strings, a little toward the neck
        var across = Vector3.Normalize(toBridge - Vector3.Dot(toBridge, forward) * forward);       // index to little finger: toward the bridge
        var volar = Front;                                                                        // the palm: to the strings
        // The index's knuckle: over the strings, toward the bass side of where its tip plays.
        var row = pose.Home - PluckBack * scale / MathF.Max(1e-3f, GapAt(x));
        var knuckleY = RowHeight(row, strings, x);
        var knuckle = new Vector3(x, knuckleY, LineZ(x, knuckleY)) + away * (PluckKnuckles * (1 - MutedLower * pose.Mute) * scale);
        var frame = new PalmFrame(default, forward, across, volar, scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(0)) * scale };
        // The tremolo arm: held while the others pluck, under the little finger (Jeff Beck's way); reached for, the
        // hand goes to it and all four close on it.
        var barHold = pose.BarHold * (1 - pose.Pick);
        var barGrip = MathF.Max(barHold, _barReach);
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        if (barGrip > 0.001f && pose.Pick < 0.5f) frame = TakeBar(frame, posture.Cup, knuckle, 3, barHold, out _);
        float force = pose.Force, rests = pose.RestStroke;
        Vector3 Tip(in PluckFinger finger, float atX, float radius, float toward) => PluckTip(finger, atX, radius, toward, force, rests, strings);
        Vector3 On(in PluckFinger finger, float atX)
        {
            var y = RowHeight(Math.Clamp(finger.String, 0, strings - 1), strings, atX);
            return new Vector3(atX, y, LineZ(atX, y));
        }
        for (var f = 0; f < 3; f++)
        {
            var at = frame.At(_hand.KnuckleAt(f)).X;
            ref readonly var finger = ref f == 0 ? ref pose.Index : ref f == 1 ? ref pose.Middle : ref pose.Ring;
            _pluckAt[f + 1] = On(finger, at);
            Seen(f + 1, finger, Tip(finger, at, _hand.Bones(f).AtTip * scale, -1), _hand.Bones(f).AtTip * scale);
            // (Its last joints curl toward the palm as it pulls through.)
            HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, Tip(finger, at, _hand.Bones(f).AtTip * scale, -1), out posture[f], Vector3.Normalize(volar - forward * (0.4f + PullCurl * finger.Pull)), finger.Touch);
        }
        // The little finger goes with the ring finger; braced, both lie out toward the top.
        posture.Little = posture.Ring;
        var braced = Braced;
        // (The ring finger only where the passage doesn't have it pluck: the plan's.)
        posture.Ring = FingerAngles.Lerp(posture.Ring, braced, pose.RingBraced);
        posture.Little = FingerAngles.Lerp(posture.Little, braced, pose.Braced);
        if (barGrip > 0.001f && pose.Pick < 0.5f) GripBar(frame, ref posture, new(0, _barReach, _barReach, barGrip));
        // The thumb: ahead of the fingers, on the bass strings.
        var thumbX = frame.At(_hand.KnuckleAt(0)).X - Mirror * (ThumbAhead * scale);
        _pluckAt[0] = On(pose.Thumb, thumbX);
        Seen(0, pose.Thumb, Tip(pose.Thumb, thumbX, _hand[HandAnatomy.Thumb].AtTip * scale, 1), _hand[HandAnatomy.Thumb].AtTip * scale);
        // (For Shots --check: where each tip is, and how far from its string in tip radii while it is on it.)
        void Seen(int k, in PluckFinger finger, Vector3 tip, float radius) =>
            (_pluckTips[k], _pluckOff[k]) = (tip, finger.Touch >= 0.99f && finger.Strike == 0 && finger.Anchor == 0 ? Vector3.Distance(tip, _pluckAt[k]) / radius : 0);
        HandSolver.Oppose(_hand, frame, Tip(pose.Thumb, thumbX, _hand[HandAnatomy.Thumb].AtTip * scale, 1), out posture.Thumb);
        var arm = Vector3.Normalize(-forward + away * 0.3f);
        // (A fingertip on its string is solid: the string it has hooked is hidden behind it, or drawn across it from
        // the other side, and so it is seen to hold it. The braced fingers hold nothing.)
        static float Holds(in PluckFinger finger) => (float)Easing.Smooth(MathF.Max(finger.Touch, finger.Pull)) * (1 - finger.Strike) * (1 - finger.Anchor);
        _pluckPlace = new(frame, posture, frame.Wrist + arm * (ArmShown * 1.3f * scale), HandPlacement.PalmOpacity * 0.8f, default, default)
        {
            Grips = Vector4.Max(new(Holds(pose.Index), Holds(pose.Middle), Holds(pose.Ring) * (1 - pose.RingBraced), 0), pose.Pick < 0.5f ? _barGrips : default),
            ThumbGrips = Holds(pose.Thumb),
        };
    }

    /// <summary>A plucking fingertip on its string hooks it with its end: only a cap of it comes through between the
    /// strings, at most this share of the tip's radius and this share of the gap between two strings wide (half its
    /// width: a fingertip is broader than the gap, and what is past the strings' plane must not reach the next
    /// string). Its string runs across the cap, this share of the cap's half-width from its middle. Pulling
    /// through, the last joints curl this much further toward the palm. The thumb lies along the strings, so less of
    /// its end comes through (<see cref="ThumbCap"/>), or its last bone would be in the strings beside its own.
    /// [EST: by eye.]</summary>
    private const float PluckCap = 1f, ThumbCap = 0.6f, PluckBetween = 0.7f, PluckBeside = 0.25f, PullCurl = 0.5f;

    /// <summary>
    /// Where the middle of a plucking fingertip of <paramref name="radius"/> is, <paramref name="atX"/> along the
    /// strings: beside its string, on the side it plucks from (<paramref name="toward"/>: -1 a finger, which pulls
    /// toward the lower strings and the palm; +1 the thumb), hooked in behind it with its end (<see cref="PluckCap"/>,
    /// <see cref="PluckBeside"/>); it goes with the string while it presses on it (<see cref="StringPlucks"/>: the
    /// string's own push, not a second one), through the string's place still in among the strings and on, as far as
    /// the stroke is hard (<paramref name="force"/>); with a rest stroke (<paramref name="rests"/>) it stops against
    /// the next string, else it comes off the strings as it follows through. A waiting finger hovers low over the
    /// strings. A slap comes onto the string from off it and a pop goes away from the board with it, neither across.
    /// </summary>
    private Vector3 PluckTip(in PluckFinger finger, float atX, float radius, float toward, float force, float rests, int strings)
    {
        var hard = MathF.Max(0.3f, force);
        var across = 1 - finger.Strike;
        // (In strings: beside its string at first; against the next string where it rests.)
        var gap = MathF.Max(1e-3f, GapAt(atX));
        var cap = MathF.Min((toward > 0 ? ThumbCap : PluckCap) * radius, PluckBetween * gap);
        var beside = PluckBeside * cap / gap;
        // (How far the tip's middle stays on the hand's side for that cap to come through: past the string's far
        // side, not its middle. A string is as thick as a fingertip's end is deep.)
        var sunk = MathF.Sqrt(MathF.Max(0, radius * radius - cap * cap)) - NeckGeometry.StringHalf(Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1), strings);
        var travel = float.Lerp(PluckPull * hard + beside, 1, rests);
        var row = finger.String + toward * across * (travel * finger.Pull - beside);
        var touching = Math.Clamp(MathF.Max(finger.Touch, finger.Pull * rests), 0, 1);
        var y = RowHeight(Math.Clamp(row, -0.7f, strings - 0.3f), strings, atX)
            + Plucked(Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1), Mirror * atX) * finger.Touch * across;
        var off = (1 - touching) * PluckHover
            + finger.Strike * (toward > 0 ? (1 - MathF.Max(finger.Touch, finger.Pull)) * SlapFrom + finger.Pull * (1 - finger.Touch) * SlapFrom : finger.Pull * PopAway);
        return new Vector3(atX, y, LineZ(atX, y)) + -Front * (float.Lerp(radius, sunk, touching * across) + off);
    }

    /// <summary>A finger laid out toward the guitar's top to brace the hand. [EST: by eye.]</summary>
    private static readonly FingerAngles Braced = new() { Knuckle = 0.35f, Middle = 0.3f, End = 0.15f };

    private static readonly string[] PluckLetters = ["p", "i", "m", "a"];
    private readonly Vector3[] _pluckAt = new Vector3[4];

    /// <summary>
    /// How the picking hand sounds what it plays, on white discs like the fretting fingers' numbers: a plucking
    /// finger's letter on its string while it is planted and as it plucks, a pick's stroke as an arrow at the pick
    /// while it goes through its strings (down: toward the highest string).
    /// </summary>
    private void DrawPluckMarks(int strings, float pickX, float onNeck)
    {
        var fingers = 1 - (float)Easing.Smooth(_pickPose.Pick);
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _pickPose[f];
            // (Middle and ring pluck in hybrid picking too, beside the pick.)
            var shown = (1 - finger.Anchor) * (float)Easing.Smooth(MathF.Max(finger.Touch, finger.Pull) * 1.5f) * (f >= 2 ? MathF.Max(fingers, _pickPose.Hybrid) : fingers) * _handPresence;
            if (shown <= 0.01f) continue;
            var on = Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1);
            FingerLabel(PluckLetters[f], _pluckAt[f], _pluckAt[f], LabelRadius(on, strings, _pluckAt[f].X), shown);
        }
        var stroke = (float)Easing.Smooth(_pickPose.Through * 1.5f) * (1 - fingers) * (1 - onNeck) * _handPresence;
        if (stroke <= 0.01f || MathF.Abs(_pickPose.Swing) < 0.02f) return;
        var row = Math.Clamp((int)MathF.Round(_pickPose.Row), 0, strings - 1);
        // (Beside the pick, toward the neck: the pick itself stays in view.)
        var x = pickX - Mirror * 0.45f;
        var y = RowHeight(_pickPose.Row, strings, x);
        var at = new Vector3(x, y, LineZ(x, y));
        FingerLabel(_pickPose.Swing > 0 ? "↓" : "↑", at, at, LabelRadius(row, strings, x), stroke);
    }

    /// <summary>
    /// The pick, its point at <see cref="_pick"/> and its body along <paramref name="axis"/> into the grip: a flat
    /// rounded triangle (a standard pick's shape, a little larger than life so that it reads), as wide
    /// along <paramref name="along"/> (the strings: its faces look across them, the way it strikes). A flat shape among the strings: those in front of it hide it,
    /// its point comes through between them.
    /// </summary>
    private void DrawPick(Vector3 axis, Vector3 along, float scale)
    {
        var alpha = _handPresence * (1 - _tapping);
        var wide = along - Vector3.Dot(along, axis) * axis;
        if (alpha <= 0.01f || wide.LengthSquared() < 1e-8f) return;
        wide = Vector3.Normalize(wide);
        float length = 32 * scale, half = 13.5f * scale, edge = 0.7f * scale;
        Vector4 fill = ViewColors.Pick with { W = ViewColors.Pick.W * alpha }, line = ViewColors.PickEdge with { W = ViewColors.PickEdge.W * alpha };
        var before = _pick;
        // Around the outline: up one side, over the far edge, down the other, back to the point.
        var outline = PickOutline;
        for (var k = 0; k < 2 * outline.Length - 1; k++)
        {
            var at = k < outline.Length ? outline[k] : outline[2 * outline.Length - 2 - k] * new Vector2(1, -1);
            var rim = _pick + axis * (length * at.X) + wide * (half * at.Y);
            if (k > 0) _pickShape.Add(_pick, before, rim, fill);
            _handMarks.Add(before, edge, rim, edge, line);
            before = rim;
        }
        _handMarks.Add(before, edge, _pick, edge, line);
    }

    /// <summary>How far the pick's point comes through the strings toward the viewer at a stroke.</summary>
    private const float PickThrough = 0.035f;

    /// <summary>How far the pick leans from pointing straight at the viewer toward lying along the strings' plane.</summary>
    private const float PickLean = 0.55f;

    /// <summary>One side of a standard pick's outline, from beside its (rounded) point to the middle of its far edge:
    /// along the pick in lengths, across it in half widths. Gently bowed sides, round shoulders, a nearly flat far edge.</summary>
    private static readonly Vector2[] PickOutline =
    [
        new(0.03f, 0.09f), new(0.14f, 0.27f), new(0.3f, 0.5f), new(0.48f, 0.74f), new(0.64f, 0.92f), new(0.76f, 1f),
        new(0.87f, 0.97f), new(0.95f, 0.8f), new(0.99f, 0.5f), new(1f, 0f),
    ];

    /// <summary>Where the index's knuckle is from the pick's grip (millimetres: toward the fingers, toward the hand's
    /// back, toward the little finger): the index is curled under the pick, the thumb reaches it nearly straight.</summary>
    private const float GripAhead = -14f, GripUp = 40f, GripAside = 6f;

    /// <summary>The picking hand is drawn smaller than the fretting hand: it is a sign at the picture's edge, not on its frets.</summary>
    private float PickingScale => HandScale * 0.7f;

    /// <summary>How far into the picture the picking hand comes for a palm mute (world units along the neck), and how
    /// far off the strings the pick is while the hand rests between strokes.</summary>
    private const float MuteIn = 1.4f, PickRest = 0.12f;
    /// <summary>How far the hand rolls with a stroke at a full strum's speed (radians), and how far the wrist turns at most.</summary>
    private const float StrokeRoll = 0.35f, WristTurn = 0.6f;
    /// <summary>How far the grip is from the pick's point (hand units), and for a pinch harmonic, where the thumb's
    /// side follows the point onto the string. [EST: by eye; players show 5 to 10 mm, 2 to 5 playing fast.]</summary>
    private const float PickShows = 0.36f, PickPinched = 0.2f;

    /// <summary>
    /// The picking hand holding a pick whose point is at <see cref="_pick"/>, as a player holds one: the forearm comes
    /// from the bridge's side over the bass strings, the hand is on the strings' far side with its palm and the pick's
    /// point toward the viewer (as the fretting fingers press toward the viewer), the index is curled with the
    /// pick lying on the side of its last bone, and the thumb lies flat over the pick, nearly straight, along the
    /// strings: the pick's point sticks out past the thumb's side, toward the strings. <paramref name="bass"/>: the
    /// way to the lowest string.
    /// It moves as a picking hand does (<paramref name="pose"/>): single notes from the wrist, the hand turning about
    /// the pick while the forearm stays behind (<paramref name="wristBehind"/>: how far across the strings the forearm
    /// is from the pick); strums from the arm; the hand rolls with each stroke, and relaxes, its fingers looser,
    /// between strokes with time between them. <paramref name="mute"/>: the hand turns down onto its heel, which lies on
    /// the strings toward the bridge (a palm mute), the fingers curled closer. <paramref name="scrape"/>: the pick is
    /// slanted, its edge on the string (a pick scrape). Returns where the heel is.
    /// </summary>
    private Vector3 DrawPickingHand(Vector3 bass, in PluckPose pose, float wristBehind, float mute, float scrape)
    {
        var scale = PickingScale;
        var unit = scale / HandScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        // The pick stands off the string; slanted along it for a scrape.
        // The hand is beyond the strings, as the fretting fingers are: the pick points at the viewer.
        var away = -Front;
        // (And leans toward the low strings, where the thumb comes from: the pick comes down onto its string, and one
        // sees its face instead of its edge.)
        var off = Vector3.Normalize(away + bass * PickLean + toBridge * (0.9f * scrape));
        var arm = Vector3.Normalize(toBridge * 0.8f + bass * 0.5f + away * 0.3f);
        var forward = -arm;                                                                        // from the wrist to the fingers
        var back = Vector3.Normalize(away - Vector3.Dot(away, forward) * forward);                   // the back of the hand: away, the palm to the viewer
        var treble = -bass - Vector3.Dot(-bass, forward) * forward;
        var across = Vector3.Normalize(treble - Vector3.Dot(treble, back) * back);                  // index to pinky: toward the high strings

        // The hand turns about the pick: the wrist stays behind the strokes it makes (about the picture's depth), and
        // the hand rolls with the stroke about the forearm (the pick trails it).
        // (Turned about the depth, a point a across the neck from the pivot moves up or down by about a times the angle.)
        // (Places in the hand from the grip, millimetres: toward the fingers, toward the hand's back, toward the little finger.)
        var knuckleAt = _hand.KnuckleAt(0);
        var wristAt = new Vector3(GripAhead - knuckleAt.Y, GripUp + knuckleAt.Z, GripAside - knuckleAt.X);
        var heelAt = wristAt + new Vector3(0.42f * _hand.PalmLength, -(_hand.PalmHalf * 1.25f + 4), 20 * _hand.Size);
        var wristX = (wristAt.X * forward.X + wristAt.Y * back.X + wristAt.Z * across.X) * scale; // the wrist from the grip
        var pivot = MathF.Abs(wristX) > 1e-3f ? Math.Clamp(wristBehind / (_face * wristX), -WristTurn, WristTurn) : 0;
        Turn(Quaternion.CreateFromAxisAngle(Front, pivot) * Quaternion.CreateFromAxisAngle(forward, pose.Swing * StrokeRoll * pose.Force), 1);

        // The tremolo arm in the hand: held while it plays, or reached for.
        var barHold = pose.BarHold * (1 - pose.Hybrid) * pose.Pick;
        var barGrip = MathF.Max(barHold, _barReach);

        // A palm mute: the hand turns down about the grip, toward the bridge, until its heel lies on the strings.
        // (For a pinch harmonic the thumb is nearly at the point: little of the pick shows.)
        var shows = float.Lerp(PickShows, PickPinched, pose.Pinch) * unit;
        var grip = _pick + off * shows;
        Vector3 Heel(Vector3 f, Vector3 b, Vector3 a) =>
            grip + (heelAt.X * f + heelAt.Y * b + heelAt.Z * a) * scale;
        if (mute > 0.01f)
        {
            var axis = Vector3.Normalize(Vector3.Cross(away, toBridge));
            float Above(float angle)
            {
                var q = Quaternion.CreateFromAxisAngle(axis, angle);
                var h = Heel(Vector3.Transform(forward, q), Vector3.Transform(back, q), Vector3.Transform(across, q));
                // (Into the strings, as far as it pushes them in.)
                return Vector3.Dot(h - new Vector3(h.X, h.Y, LineZ(h.X, h.Y)), away) + HeelShift * _shape.CrownDepth(_strings / 2, _strings, Mirror * h.X) * mute;
            }
            float lo = 0, hi = 1.3f;
            if (Above(hi) > 0) lo = hi;
            for (var k = 0; k < 18 && Above(lo) > 0; k++)
            {
                var mid = (lo + hi) / 2;
                if (Above(mid) > 0) lo = mid; else hi = mid;
            }
            var down = Quaternion.CreateFromAxisAngle(axis, Above(0) > 0 ? lo * mute : 0);
            Turn(down, 0.3f);
            grip = _pick + off * shows;
        }

        void Turn(Quaternion q, float pick)
        {
            forward = Vector3.Normalize(Vector3.Transform(forward, q));
            back = Vector3.Normalize(Vector3.Transform(back, q));
            across = Vector3.Normalize(Vector3.Transform(across, q));
            off = Vector3.Normalize(Vector3.Transform(off, Quaternion.Slerp(Quaternion.Identity, q, pick)));
        }

        // Thumb and index hold the pick a little off the string. Places in the hand, in millimetres from the grip.
        Vector3 At(float ahead, float up, float aside) => grip + (forward * ahead + back * up + across * aside) * scale;
        var posture = new HandPosture { Cup = float.Lerp(HandAnatomy.RestCup, 0.8f, mute) };
        var frame = new PalmFrame(At(wristAt.X, wristAt.Y, wristAt.Z), forward, across, -back, scale);
        if (barGrip > 0.001f)
        {
            // Held, the arm is swung in under the ring and the little finger; reached for, the hand goes to where it is.
            frame = TakeBar(frame, posture.Cup, grip, 2, barHold, out var carry);
            (_pick, grip) = (_pick + carry, grip + carry);
            (forward, across, back) = (frame.Forward, frame.Across, -frame.Volar);
        }
        // (No pick in a hand that plays with its fingers.)
        if (pose.Pick > 0.5f) DrawPick(off, toBridge, scale);

        // Curled closer for a palm mute, looser while the hand rests.
        var curl = 0.25f * mute - 0.2f * pose.Rest;
        // The index curled, its last bone under the pick on the high strings' side; the other fingers curl loosely
        // into the palm, each a little more than the one before.
        HandSolver.Touch(_hand, 0, _hand.Axes(frame, 0, posture.Cup), scale, At(3, -4, 6), out posture.Index);
        for (var f = 1; f < 4; f++) posture[f] = new() { Knuckle = 1.0f + 0.08f * f + curl, Middle = 1.6f + curl, End = 1.1f + curl };
        // Hybrid picking: the middle and ring finger hover over their strings beside the pick ("like spider legs")
        // and pluck toward the palm.
        if (pose.Hybrid > 0.01f)
        {
            for (var f = 1; f < 3; f++)
            {
                ref readonly var finger = ref f == 1 ? ref pose.Middle : ref pose.Ring;
                var atX = frame.At(_hand.KnuckleAt(f)).X;
                _pluckAt[f + 1] = new Vector3(atX, RowHeight(Math.Clamp(finger.String, 0, _strings - 1), _strings, atX), 0);
                _pluckAt[f + 1].Z = LineZ(atX, _pluckAt[f + 1].Y);
                var tip = PluckTip(finger, atX, _hand.Bones(f).AtTip * scale, -1, pose.Force, 0, _strings);
                HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, tip, out var plucking, default, finger.Touch);
                posture[f] = FingerAngles.Lerp(posture[f], plucking, pose.Hybrid);
            }
        }
        // The tremolo arm: held while the pick plays, in the crook of the ring and the little finger (Van Halen's
        // way); reached for, the middle finger closes on it too (thumb and index keep the pick).
        if (barGrip > 0.001f) GripBar(frame, ref posture, new(0, _barReach, barGrip, barGrip));
        // The thumb, nearly straight, flat over the pick from the low strings' side.
        HandSolver.Oppose(_hand, frame, At(4, 1, -6), out posture.Thumb);
        // The forearm comes from the elbow, which the strokes don't move: it keeps its line while the hand turns about
        // the pick and rolls, so the wrist is seen to bend (quick strokes are the wrist's).
        _pickPlace = new(frame, posture, frame.Wrist + arm * (ArmShown * 1.3f * scale), HandPlacement.PalmOpacity * 0.8f, default, default) { Grips = _barGrips };
        var heel = Heel(forward, back, across);
        return heel;
    }
}
