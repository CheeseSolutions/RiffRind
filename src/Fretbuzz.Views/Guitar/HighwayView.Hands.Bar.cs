using System.Numerics;
using Fretbuzz.Body;
using Fretbuzz.Charts.Guitar.Hands;
using Fretbuzz.Views.Body;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// The tremolo bar and the picking hand on it (docs/whammy.md, "The hand on the bar"). The bar is the guitar's, built
/// as a real arm is: screwed into the bridge behind the saddles past the highest string, a short riser out of the body,
/// then a long arm lying over the body, a little away from it, across the strings toward the neck. It turns in its
/// socket (the hand swings it round to where it wants it) and is pushed in toward the body for a dive, pulled out for
/// a rise. It is in the picture only around the stretches the hand works it (<see cref="PluckPose.BarShown"/>), as
/// the hands are. The hand reaches for it, its fist round the tip (a pick stays between thumb and index), or holds it
/// with some fingers while it plays on, the arm swung round under them.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The bar (millimetres at the picking hand's size): the riser out of the body, the arm over it, the arm's
    /// radius, its tip's radius and length. [EST: a Strat's arm rises about 25 mm and reaches 110-130 mm, 5 mm thick,
    /// with a 30 mm plastic tip; held while the hand picks, the tip ends under the little finger.]</summary>
    private const float BarRiser = 24f, BarArm = 115f, BarRadius = 2.6f, BarTipRadius = 4.5f, BarTipLength = 30f;
    /// <summary>The socket: this far along the strings toward the bridge from the pick (behind the saddles and the
    /// bridge plate, about 110 mm at the hand's size: the arm held under the ring and little finger ends under them) and past the highest string (world units, strings; never below the floor), and how deep
    /// the body's top lies below the strings (mm).</summary>
    private const float BarSocketAlong = 2.2f, BarSocketPast = 1f, BarAboveFloor = 0.12f, BarBodyDepth = 10f;
    /// <summary>At rest the arm points toward the neck, turned this far toward the low strings, and lifted this far off
    /// the body (radians); held while the hand plays it is turned toward the fingers that hold it, at most
    /// <see cref="BarHeldTurn"/> (it lies along the strings, tucked under the ring and little finger; the user's
    /// photograph of a player). [EST: by eye.]</summary>
    private const float BarRestTurn = 0.2f, BarLift = 0.1f, BarHeldTurn = 0.4f;
    /// <summary>How far a whole dive tilts the arm in toward the body (radians; out for a rise), half of it at
    /// <see cref="BarTiltHalf"/> semitones; held while the hand plays, the fingers push it this share of that.
    /// [EST: a full dive moves a Strat arm's tip about 25 mm.]</summary>
    private const float BarTilt = 0.22f, BarTiltHalf = 4f, BarHeldTilt = 0.35f;
    /// <summary>The fist round the arm's tip (its little finger at the end, so it closes on the tip): how far apart the fingers are along it and how far past its middle the
    /// fingertips wrap (millimetres of hand); how tightly fingers holding it while the hand plays curl round it.</summary>
    private const float FistSpread = 17f, FistWrap = 9f;
    private static readonly FingerAngles BarCurl = new() { Knuckle = 1.35f, Middle = 1.85f, End = 1.25f };

    private HandPlacement _barPlace;
    /// <summary>The riser's top and which way the low strings are, this frame (set before the hands are drawn).</summary>
    private Vector3 _barTop, _barBass;
    /// <summary>Which way the arm points as the fingers that hold it while the hand plays have it (set while drawing the
    /// hand), and how much they do.</summary>
    private Vector3 _barHeldArm;
    private float _barHeld;

    /// <summary>For Shots --check: how far the farthest fingertip that holds the bar while the hand plays is from the
    /// arm's surface (millimetres of hand, negative: pressed into it; NaN when no finger holds it).</summary>
    public float BarOff { get; private set; } = float.NaN;

    /// <summary>The bar's socket (in the body), the top of its riser (out of it, on the hands' side of the strings) and
    /// the way its arm points at rest, at the picking hand's <paramref name="pickX"/>. The strings stand on the floor:
    /// nothing goes below it.</summary>
    private (Vector3 Socket, Vector3 Top, Vector3 AtRest) BarPlace(int strings, float pickX, Vector3 bass, float scale)
    {
        var x = pickX + Mirror * BarSocketAlong;
        var y = MathF.Max(BarAboveFloor, RowHeight(strings - 1 + BarSocketPast, strings, x));
        var socket = new Vector3(x, y, LineZ(x, y)) + Front * (BarBodyDepth * scale);
        return (socket, socket - Front * (BarRiser * scale), BarAim(BarRestTurn, bass));
    }

    /// <summary>The arm's way when turned <paramref name="turn"/> (radians) from the neck toward the low strings, lifted
    /// off the body.</summary>
    private Vector3 BarAim(float turn, Vector3 bass)
    {
        var flat = new Vector3(-Mirror * MathF.Cos(turn), 0, 0) + bass * MathF.Sin(turn);
        return Vector3.Normalize(flat * MathF.Cos(BarLift) - Front * MathF.Sin(BarLift));
    }

    /// <summary>The arm turned toward <paramref name="at"/> from the riser's <paramref name="top"/>, as far as a
    /// hand holding it turns it (<see cref="BarHeldTurn"/>).</summary>
    private Vector3 BarToward(Vector3 top, Vector3 at, Vector3 bass)
    {
        var to = at - top;
        var turn = MathF.Atan2(Vector3.Dot(to, bass), -Mirror * to.X);
        return BarAim(Math.Clamp(turn, -BarHeldTurn, BarHeldTurn), bass);
    }

    /// <summary>The arm's way <paramref name="arm"/> tilted in toward the body by the hand's push
    /// (<paramref name="push"/> semitones, negative down), <paramref name="share"/> of a whole tilt.</summary>
    private Vector3 BarTilted(Vector3 arm, float push, float share)
    {
        var tilt = -BarTilt * share * MathF.Tanh(push / BarTiltHalf);
        return Vector3.Normalize(arm * MathF.Cos(tilt) + Front * MathF.Sin(tilt));
    }

    /// <summary>
    /// The hand's fist round the arm at <paramref name="grip"/> (the arm along <paramref name="arm"/>): the palm on
    /// it from the hands' side, pressing toward the body, the four fingers wrapped round it toward the low strings, the
    /// thumb over them (with a pick: between thumb and index, returned).
    /// </summary>
    private Vector3 BarFist(Vector3 grip, Vector3 arm, Vector3 bass, float scale)
    {
        var volar = Front;                                                                // the palm: onto the arm, toward the body
        var forward = Vector3.Normalize(Vector3.Cross(arm, Front));                       // the fingers: across the arm
        if (Vector3.Dot(forward, bass) < 0) forward = -forward;                           // (away from the forearm, which comes from below)
        // Index to little finger: along the arm, the hand the right way round (a right hand for a right-handed
        // player, mirrored for a left-handed one: as the other hands' frames are).
        var across = Vector3.Normalize(Vector3.Cross(volar, forward));
        var handed = Vector3.Dot(Vector3.Cross(forward, across), volar) * HandSide(bass);
        if (handed < 0) across = -across;
        var frame = new PalmFrame(default, forward, across, volar, scale);
        // The middle finger's knuckle over the arm, a fingertip's depth off it.
        var knuckle = grip - volar * ((BarTipRadius + 12f) * scale) - forward * (8f * scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(1)) * scale };
        var posture = new HandPosture { Cup = 0.6f };
        for (var f = 0; f < 4; f++)
        {
            var along = (f - 1.5f) * FistSpread * scale;
            var tip = grip + across * along + volar * (FistWrap * scale) - forward * (2f * scale);
            HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, tip, out var angles, Vector3.Normalize(volar - forward));
            posture[f] = angles;
        }
        var pickAt = grip - volar * ((BarTipRadius + 6f) * scale) - across * (FistSpread * 1.6f * scale);
        HandSolver.Oppose(_hand, frame, pickAt, out posture.Thumb);
        _barPlace = new(frame, posture, frame.Wrist - forward * (ArmShown * 1.3f * scale) - Front * (0.3f * ArmShown * scale), HandPlacement.PalmOpacity * 0.8f, default, default)
        {
            Grips = new(1, 1, 1, 1), ThumbGrips = 1,
        };
        return pickAt;
    }

    /// <summary>Which way round a picking hand's frame is (its fingers × index-to-little against its palm), as the
    /// tapping hand has it: forward toward the nut, index to little away from the low strings, the palm onto the strings.</summary>
    private float HandSide(Vector3 bass)
    {
        Vector3 forward = new(-Mirror, 0, 0), across = -bass, volar = Front;
        return MathF.Sign(Vector3.Dot(Vector3.Cross(forward, across), volar));
    }

    /// <summary>
    /// Fingers <paramref name="from"/> to 3 (0 index … 3 little) of a hand at <paramref name="frame"/> hold the arm as
    /// far as <paramref name="held"/>: the arm is turned in its socket toward where they curl into the palm (as far as
    /// a hand turns it, <see cref="BarToward"/>), pushed as the hand has it, and each finger reaches for it there and
    /// hooks round it (<see cref="HandSolver.Touch"/>, as a fretting finger reaches its string). Sets
    /// <see cref="_barHeldArm"/>.
    /// </summary>
    private void HoldBar(in PalmFrame frame, ref HandPosture posture, int from, float held, float scale)
    {
        _barHeld = held;
        Span<Vector3> joints = stackalloc Vector3[4];
        Span<Vector3> tucked = stackalloc Vector3[4];
        var tuck = Vector3.Zero;
        for (var f = from; f < 4; f++)
        {
            HandAnatomy.Bend(_hand.Axes(frame, f, posture.Cup), _hand.Bones(f), scale, BarCurl, joints);
            tucked[f] = Vector3.Lerp(joints[1], joints[2], 0.5f);
            tuck += tucked[f];
        }
        var arm = BarTilted(BarToward(_barTop, tuck / (4 - from), _barBass), _pickPose.BarPush, BarHeldTilt);
        _barHeldArm = arm;
        if (held <= 0.01f) return;
        var length = (BarArm - BarTipRadius) * scale;
        for (var f = from; f < 4; f++)
        {
            var axes = _hand.Axes(frame, f, posture.Cup);
            // Where the arm passes the tucked finger, and the finger's tip hooked just past it, coming at it from the
            // knuckle's side.
            var on = _barTop + arm * Math.Clamp(Vector3.Dot(tucked[f] - _barTop, arm), 0, length);
            var side = on - axes.Knuckle;
            side = Vector3.Normalize(side - arm * Vector3.Dot(side, arm));
            HandSolver.Touch(_hand, f, axes, scale, on + side * ((BarRadius + 3f) * scale), out var hooked, side);
            posture[f] = FingerAngles.Lerp(posture[f], hooked, held);
            if (held < 0.99f) continue;
            HandAnatomy.Bend(axes, _hand.Bones(f), scale, hooked, joints);
            var rel = joints[3] - _barTop;
            var off = (rel - arm * Vector3.Dot(rel, arm)).Length() / scale - BarRadius - _hand.Bones(f).AtTip;
            BarOff = float.IsNaN(BarOff) ? off : MathF.Max(BarOff, off);
        }
    }

    /// <summary>The bar: its riser from the socket out of the body, the arm from the riser's top along
    /// <paramref name="arm"/> and its tip, in the picture as far as <paramref name="shown"/>.</summary>
    private void DrawBar(Vector3 socket, Vector3 top, Vector3 arm, float scale, float shown)
    {
        var alpha = shown * _handPresence;
        if (alpha <= 0.01f) return;
        var color = ViewColors.BarArm with { W = ViewColors.BarArm.W * alpha };
        var end = top + arm * (BarArm * scale);
        var tipFrom = end - arm * (BarTipLength * scale);
        // (The nut it is screwed in with, the riser, its bend into the arm, the arm, the tip.)
        _handMarks.Add(socket, BarRadius * 2f * scale, socket - Front * (4f * scale), BarRadius * 2f * scale, color);
        _handMarks.Add(socket, BarRadius * scale, top, BarRadius * scale, color);
        _handMarks.Add(top, BarRadius * scale, tipFrom, BarRadius * scale, color);
        _handMarks.Add(tipFrom, BarTipRadius * scale, end, BarTipRadius * scale, ViewColors.BarTip with { W = ViewColors.BarTip.W * alpha });
    }
}
