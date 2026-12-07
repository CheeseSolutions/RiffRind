using System.Numerics;
using Fretbuzz.Body;
using Fretbuzz.Charts.Guitar.Hands;
using Fretbuzz.Views.Body;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// The tremolo bar and the picking hand on it (docs/ghost-hands.md, "The bar"). The bar is the guitar's: it sits in its
/// socket at the bridge, past the highest string, and is in the picture only around the stretches the hand works it
/// (<see cref="PluckPose.BarShown"/>), as the hands are. Pushed down it swings toward the guitar's body, pulled up
/// away from it. The hand reaches for it, its fist round the bar's end (a pick stays between thumb and index), or
/// holds it with some fingers while it plays on, the bar swung round to them.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The bar (millimetres of hand at the picking hand's size): its length, the arm's radius, its tip's
    /// radius and length. [EST: a Strat's arm is about 150 mm, 5 mm thick, with a plastic tip; drawn shorter, as the
    /// picking hand is drawn smaller: a sign at the picture's edge.]</summary>
    private const float BarLength = 95f, BarRadius = 2.6f, BarTipRadius = 5.5f, BarTipLength = 22f;
    /// <summary>How far a whole dive (or pull) swings the bar's end toward the body (away from it), at most, as a share
    /// of its length; half of that at <see cref="BarSwingHalf"/> semitones. Held while the hand plays, the fingers
    /// push it less far (<see cref="BarHeldSwing"/>). [EST: by eye.]</summary>
    private const float BarSwing = 0.35f, BarSwingHalf = 4f, BarHeldSwing = 0.08f;
    /// <summary>The socket: this far along the strings past the pick toward the bridge, this far past the highest
    /// string (strings; never below the floor) and behind the strings' plane (world units).</summary>
    private const float BarSocketAlong = 0.7f, BarSocketPast = 0.6f, BarSocketBehind = 0.08f, BarAboveFloor = 0.12f;
    /// <summary>The fist round the bar's end: how far apart the fingers are along it and how far behind its middle the
    /// fingertips wrap (millimetres of hand); how tightly fingers holding it while the hand plays curl round it.</summary>
    private const float FistSpread = 17f, FistWrap = 9f;
    private static readonly FingerAngles BarCurl = new() { Knuckle = 1.35f, Middle = 1.85f, End = 1.25f };

    private HandPlacement _barPlace;
    /// <summary>Where the fingers that hold the bar while the hand plays have it (set while drawing the hand), and how much they do.</summary>
    private Vector3 _barHeldAt;
    private float _barHeld;

    /// <summary>The bar's socket and the way its arm points at rest: out of the body toward the player and toward the
    /// neck, past the highest string (as a real bar sticks out from the body by the treble strings), at the picking
    /// hand's <paramref name="pickX"/>. The strings stand on the floor: nothing goes below it.</summary>
    private (Vector3 Socket, Vector3 Arm) BarPlace(int strings, float pickX)
    {
        var x = pickX + Mirror * BarSocketAlong;
        var y = MathF.Max(BarAboveFloor, RowHeight(strings - 1 + BarSocketPast, strings, x));
        var socket = new Vector3(x, y, LineZ(x, y)) - Front * BarSocketBehind;
        return (socket, Vector3.Normalize(Front * 0.4f + new Vector3(-Mirror * 0.75f, 0.3f, 0)));
    }

    /// <summary>How far the bar's end is swung when the hand has it at <paramref name="push"/> semitones, its swing at
    /// most <paramref name="most"/> (world units): pushed down toward the body and down the picture (as the tails go
    /// for a dive), pulled up the other way.</summary>
    private Vector3 BarSwung(float most, float push) =>
        Vector3.Normalize(Front * 0.6f + new Vector3(0, 0.8f, 0)) * (most * MathF.Tanh(push / BarSwingHalf));

    /// <summary>Where the bar's end is: at rest, swung by how far the hand has it (<paramref name="push"/>,
    /// semitones); never below the floor.</summary>
    private Vector3 BarEnd(Vector3 socket, Vector3 arm, float length, float push, float swing)
    {
        var end = socket + arm * length + BarSwung(length * swing, push);
        return end with { Y = MathF.Max(BarAboveFloor, end.Y) };
    }

    /// <summary>
    /// The hand's fist round the bar's end (<paramref name="end"/>, the arm along <paramref name="arm"/>): the palm on
    /// the bar from the viewer's side, the four fingers wrapped round behind it, the thumb over them (with a pick:
    /// between thumb and index, returned).
    /// </summary>
    private Vector3 BarFist(Vector3 end, Vector3 arm, Vector3 bass, float scale)
    {
        var volar = -Front;                                                               // the palm: onto the bar
        var forward = Vector3.Normalize(Vector3.Cross(arm, Front));                       // the fingers: across the bar
        if (Vector3.Dot(forward, bass) < 0) forward = -forward;                           // (round it toward the low strings)
        // Index to little finger: along the bar, the hand the right way round (a right hand for a right-handed
        // player, mirrored for a left-handed one: as the other hands' frames are).
        var across = Vector3.Normalize(Vector3.Cross(volar, forward));
        var handed = Vector3.Dot(Vector3.Cross(forward, across), volar) * HandSide(bass);
        if (handed < 0) across = -across;
        var frame = new PalmFrame(default, forward, across, volar, scale);
        // The middle finger's knuckle over the bar's tip, a fingertip's depth before it.
        var knuckle = end - volar * ((BarTipRadius + 12f) * scale) - forward * (8f * scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(1)) * scale };
        var posture = new HandPosture { Cup = 0.6f };
        for (var f = 0; f < 4; f++)
        {
            var along = (f - 1.5f) * FistSpread * scale;
            var tip = end + across * along + volar * (FistWrap * scale) + forward * (4f * scale);
            HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, tip, out var angles, Vector3.Normalize(volar - forward));
            posture[f] = angles;
        }
        var pickAt = end - volar * ((BarTipRadius + 6f) * scale) - across * (FistSpread * 1.6f * scale);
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
    /// Fingers <paramref name="from"/> to 3 (0 index … 3 little) of a hand at <paramref name="frame"/> curl round the
    /// bar as far as <paramref name="held"/>; where their tips meet is where the bar's end is swung to
    /// (<see cref="_barHeldAt"/>).
    /// </summary>
    private void HoldBar(in PalmFrame frame, ref HandPosture posture, int from, float held, float scale)
    {
        _barHeld = held;
        if (held <= 0.01f) return;
        Span<Vector3> joints = stackalloc Vector3[4];
        var at = Vector3.Zero;
        for (var f = from; f < 4; f++)
        {
            posture[f] = FingerAngles.Lerp(posture[f], BarCurl, held);
            HandAnatomy.Bend(_hand.Axes(frame, f, posture.Cup), _hand.Bones(f), scale, posture[f], joints);
            at += Vector3.Lerp(joints[2], joints[3], 0.6f);
        }
        _barHeldAt = at / (4 - from);
    }

    /// <summary>The bar, from its socket to its end: a thin metal arm and its tip, in the picture as far as
    /// <paramref name="shown"/>.</summary>
    private void DrawBar(Vector3 socket, Vector3 end, float scale, float shown)
    {
        var alpha = shown * _handPresence;
        if (alpha <= 0.01f) return;
        var color = ViewColors.BarArm with { W = ViewColors.BarArm.W * alpha };
        var along = Vector3.Normalize(end - socket);
        var tipFrom = end - along * (BarTipLength * scale);
        _handMarks.Add(socket, BarRadius * 1.6f * scale, socket + along * (6f * scale), BarRadius * 1.6f * scale, color);
        _handMarks.Add(socket, BarRadius * scale, tipFrom, BarRadius * scale, color);
        _handMarks.Add(tipFrom, BarTipRadius * scale, end, BarTipRadius * scale, ViewColors.BarTip with { W = ViewColors.BarTip.W * alpha });
    }
}
