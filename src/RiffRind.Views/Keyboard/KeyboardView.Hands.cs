using System.Numerics;
using RiffRind.Body;
using RiffRind.Charts;
using RiffRind.Charts.Keyboard;
using RiffRind.Charts.Keyboard.Hands;
using RiffRind.Music.Keyboard;
using RiffRind.Render;
using RiffRind.Songs.Keyboard;
using RiffRind.Views.Body;

namespace RiffRind.Views.Keyboard;

/// <summary>
/// The ghost hands on the keys (docs/keyboard-hands.md, section 5): translucent hands that play the chart with the
/// fingering planned for it (<see cref="KeyHands"/>). The plan says where every fingertip is, in millimetres on a
/// real keyboard (<see cref="KeyHandMotion"/>); here the palm is placed for them (<see cref="KeyFit"/>, along a path
/// planned through its places: <see cref="PalmPath"/>), the fingers are bent onto their keys by the hand the guitar's
/// hands use (<see cref="HandSolver"/>), and the skin is drawn over the picture (<see cref="HandBody"/>). A key under
/// a pressing ghost finger goes down with it. Everything is a function of the song's time; nothing allocates per frame.
/// </summary>
public sealed partial class KeyboardView : IHandProbe
{
    /// <summary>What the view keeps of one hand.</summary>
    private sealed class HandState(KeyHand hand)
    {
        public readonly KeyHand Hand = hand;
        /// <summary>1 for the right hand, -1 for the left: which way its little finger is along the keys.</summary>
        public readonly float Side = hand == KeyHand.Right ? 1 : -1;
        public KeyHandPose Pose, Sample;
        public float Presence;
        // The palm's places of the moments around (PalmPath.Step apart), each solved once.
        public readonly long[] Index = new long[Ring];
        public readonly Vector4[] Place = new Vector4[Ring];
        public readonly float[] Press = new float[Ring];
        public readonly bool[] There = new bool[Ring];
        // As drawn last (the probe's).
        public readonly Vector3[] Tips = new Vector3[KeyFinger.Count];
        public readonly float[] Presses = new float[KeyFinger.Count], Bends = new float[4 * KeyFinger.Count + 4];
        public Vector3 Knuckles, Across, Solved;
        public float Strain, OffPlace, Unreached, SolvedCost, CaughtUp;
        /// <summary>How much of itself the hand is back in the picture after its places were worked out (0 to 1).</summary>
        public float Back = 1;

        public void Forget() => Array.Fill(Index, long.MinValue);
    }

    private const int Ring = 128;
    /// <summary>World units per millimetre of a real keyboard, per white key's width in the picture.</summary>
    private const float PerMm = 1f / (float)KeyLayout.WhiteMm;
    /// <summary>The hands' bodies melt together like the guitar's (<see cref="BodyBatch.Draw"/>).</summary>
    private const float HandBlend = 0.11f, HandWithin = 0.45f, HandTrunk = 1.3f, KnuckleOpacity = 1.6f;
    /// <summary>How much of the forearm is drawn before it has faded out (millimetres).</summary>
    private const float ArmShown = 150f;
    /// <summary>A pressing fingertip further than this from its place (millimetres) is put there whatever its
    /// knuckle would have to do (<see cref="HandSolver.Reach"/>; counted as strain).</summary>
    private const float MustBeOn = 2f;
    /// <summary>How far above a pressing fingertip its number is written (millimetres).</summary>
    private const float NumberOver = 16f;
    private static readonly string[] FingerDigits = ["", "1", "2", "3", "4", "5"];

    private readonly BodyBatch[] _bodies;
    /// <summary>How much of its notes' colour a ghost hand takes.</summary>
    private const float HandTint = 0.32f;
    private readonly HandState[] _hand2 = [new(KeyHand.Left), new(KeyHand.Right)];
    private KeyHands? _hands;
    /// <summary>
    /// The hands' places around a new time in the song are worked out over a few frames, the hands out of the picture
    /// until then (<see cref="PalmPath.Allowance"/>): for a song being played. Off: all in the frame that asks, for a
    /// still.
    /// </summary>
    public bool HandsOverFrames { get; set; }
    /// <summary>How many of the palms' places a frame works out beside those the song playing on asks for, both
    /// hands' together (one costs about a third of a millisecond here). [EST]</summary>
    private const int PalmCatchUp = 12;
    private double _handsTime = double.NaN;
    private HandAnatomy _anatomy = HandAnatomy.Medium;
    private readonly float[] _ghostDown = new float[Play.Keyboard.KeyState.Keys];
    private readonly Vector3[] _joints = new Vector3[HandAnatomy.Joints];
    /// <summary>Where millimetre 0 along the keys is from the picture's left key edge, in white keys.</summary>
    private float _alongZero;

    /// <summary>The hand the probe answers for (tools/RiffRind.Shots).</summary>
    public KeyHand ProbeHand { get; set; } = KeyHand.Right;
    private HandState Probed => _hand2[ProbeHand == KeyHand.Left ? 0 : 1];

    /// <summary>A point of a real keyboard (millimetres: along the keys, up from the white keys' tops, toward the
    /// player from the white keys' front edge) in the picture.</summary>
    private Vector3 ToWorld(Vector3 mm) =>
        new(_left + (mm.X * PerMm - _alongZero) * _unit, mm.Y * PerMm * _unit, WhiteLength * _unit + 0.01f + mm.Z * PerMm * _unit);

    /// <summary>Where a digit's last joint is for its pose: the fingertip's pad on the key (or over it), a tip's
    /// thickness above.</summary>
    private Vector3 TipOf(in KeyFingerPose pose, int digit) =>
        new(pose.Along, pose.Rise + pose.Lift - pose.Press * (float)KeyLayout.TravelMm + _anatomy[digit].AtTip, -pose.Depth);

    /// <summary>Works out both hands at <paramref name="time"/>: before the keys are drawn (they go down under the
    /// fingers), the bodies afterwards (<see cref="DrawHandBodies"/>).</summary>
    private void LayoutHands(Chart chart, double time)
    {
        Array.Clear(_ghostDown);
        foreach (var body in _bodies) body.Clear();
        foreach (var state in _hand2) (state.Presence, state.Strain, state.OffPlace, state.Unreached) = (0, 0, -1, 0);
        if (!Options.Hands || _hands is not { } hands) return;
        if (_anatomy.Size != Options.HandSize)
        {
            _anatomy = new HandAnatomy(Options.HandSize);
            foreach (var state in _hand2) state.Forget();
        }
        var passed = PalmPath.Since(_handsTime, time).Passed;
        _handsTime = time;
        // (A step's worth for each hand that plays, and the catching up shared between them.)
        var allowed = PalmPath.Allowance(2 * passed, PalmCatchUp, HandsOverFrames);
        for (var h = 0; h < _hand2.Length; h++)
        {
            var state = _hand2[h];
            if (!hands.Motion.Plays(state.Hand)) continue;
            // (No more this frame: the hand stays out of the picture until its window is whole.)
            if (!KnowPalms(state, hands.Motion, time, ref allowed)) { state.Back = 0; continue; }
            hands.Motion.At(time, state.Hand, ref state.Pose);
            state.Back = MathF.Min(1, state.Back + PalmPath.BackAFrame);
            state.Presence = state.Pose.Presence * state.Back;
            if (state.Presence <= 0.004f) continue;
            Lay(state, _bodies[h], hands.Motion, time);
        }
    }

    /// <summary>Works out a hand's palm places of the moments around <paramref name="time"/> that are not known yet,
    /// <paramref name="allowed"/> of them at most. False: some are still to do.</summary>
    private bool KnowPalms(HandState state, KeyHandMotion motion, double time, ref int allowed)
    {
        var (from, to) = PalmPath.Around(time);
        Span<Vector3> tips = stackalloc Vector3[KeyFinger.Count];
        Span<float> claims = stackalloc float[KeyFinger.Count];
        for (var k = from; k <= to; k++)
        {
            var slot = (int)((k % Ring + Ring) % Ring);
            if (state.Index[slot] == k) continue;
            if (allowed-- <= 0) return false;
            state.Index[slot] = k;
            motion.At(k * PalmPath.Step, state.Hand, ref state.Sample);
            ref var pose = ref state.Sample;
            state.There[slot] = pose.Presence > 0;
            if (!state.There[slot]) continue;
            Tips(pose, tips, claims);
            state.Place[slot] = Solve(state, pose, tips, claims, out _);
            var firmest = 0f;
            for (var d = 0; d < KeyFinger.Count; d++) firmest = MathF.Max(firmest, pose[d].Press);
            state.Press[slot] = firmest;
        }
        return true;
    }

    private void Lay(HandState state, BodyBatch body, KeyHandMotion motion, double time)
    {
        ref var pose = ref state.Pose;
        Span<Vector3> tips = stackalloc Vector3[KeyFinger.Count];
        Span<float> claims = stackalloc float[KeyFinger.Count];
        Tips(pose, tips, claims);

        // The palm: on the path planned through its places of the moments around; this moment's own for the probe.
        var own = Solve(state, pose, tips, claims, out state.SolvedCost);
        var moments = new PalmMoments(state);
        var place = PalmPath.Planned(ref moments, time, PalmPath.Near) ?? own;
        var fit = Fit(state, pose, tips, claims);
        // A path that smooth is behind where the hand leaps: as far toward this moment's own place as the pressing
        // fingers need to be no further off their keys than they are there (every hand's rule: HandFit.PalmShort).
        state.CaughtUp = 0;
        var allowed = Short(fit, own, pose, tips) + HandFit.PalmShort;
        if (Short(fit, place, pose, tips) > allowed)
        {
            float can = 1, cannot = 0;
            for (var i = 0; i < HandFit.CatchUpSteps; i++)
            {
                var mid = (can + cannot) / 2;
                if (Short(fit, Vector4.Lerp(place, own, mid), pose, tips) > allowed) cannot = mid; else can = mid;
            }
            (place, state.CaughtUp) = (Vector4.Lerp(place, own, can), can);
        }
        fit.Frame(place, out var frame);
        fit.Frame(own, out var ownFrame);
        state.Solved = ToWorld(ownFrame.At(_anatomy.Row));

        // The fingers onto their keys, as far as fingers go; those with nothing to play go along with the others.
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        Span<float> busy = stackalloc float[4];
        var approach = Vector3.Normalize(frame.Volar + frame.Forward * FingerSlant);
        for (var f = 0; f < 4; f++)
        {
            ref var finger = ref pose[f + 1];
            HandSolver.Touch(_anatomy, f, _anatomy.Axes(frame, f, posture.Cup), 1, tips[f + 1], out posture[f], approach, finger.Placed);
            busy[f] = finger.Placed;
        }
        var asked = posture;
        for (var f = 0; f < 4; f++)
            if (busy[f] < 1) posture[f] = FingerAngles.Lerp(HandSolver.Follow(asked, f, busy), asked[f], busy[f]);
        HandSolver.Oppose(_anatomy, frame, tips[0], out posture.Thumb);

        // Into the picture: the same hand, a white key's width to 23.5 mm.
        var scale = PerMm * _unit;
        var drawn = new PalmFrame(ToWorld(frame.Wrist), frame.Forward, frame.Across, frame.Volar, scale);
        Span<Vector3> joints = _joints;
        _anatomy.Place(drawn, posture, joints);
        state.OffPlace = -1;
        for (var d = 0; d < KeyFinger.Count; d++)
        {
            ref var digit = ref pose[d];
            var tipJoint = d == 0 ? HandAnatomy.ThumbTip : HandAnatomy.Tip(d - 1);
            var wanted = ToWorld(tips[d]);
            var miss = Vector3.Distance(joints[tipJoint], wanted) / scale;
            if (digit.Press > 0.3f)
            {
                state.Unreached = MathF.Max(state.Unreached, miss);
                // A pressing fingertip is on its key whatever the hand had to do for it.
                if (miss > MustBeOn)
                {
                    if (d > 0)
                    {
                        HandSolver.Reach(joints[HandAnatomy.Knuckle(d - 1)], wanted, -frame.Volar, _anatomy.Bones(d - 1), scale, joints.Slice(HandAnatomy.Knuckle(d - 1), 4));
                    }
                    else
                    {
                        // (The thumb's three bones from its base, as a finger's from its knuckle.)
                        ref readonly var thumb = ref _anatomy[HandAnatomy.Thumb];
                        HandSolver.Reach(joints[HandAnatomy.ThumbBase], wanted, -frame.Volar, thumb with { Proximal = thumb.Metacarpal, Middle = thumb.Proximal }, scale, joints.Slice(HandAnatomy.ThumbBase, 4));
                    }
                    state.Strain = MathF.Max(state.Strain, miss / _anatomy[d].Length);
                }
                if (digit.Key >= 0 && _keys.Has(digit.Key))
                    state.OffPlace = MathF.Max(state.OffPlace, (MathF.Abs(joints[tipJoint].X - X(digit.Key)) - HalfWidth(digit.Key)) / _unit);
            }
            (state.Tips[d], state.Presses[d]) = (joints[tipJoint], digit.Press);
            // The key goes down with the finger.
            if (digit.Key is >= 0 and < Play.Keyboard.KeyState.Keys) _ghostDown[digit.Key] = MathF.Max(_ghostDown[digit.Key], digit.Press * Math.Min(1, state.Presence * 2));
        }
        var arm = Vector3.Normalize(fit.Elbow - frame.Wrist);
        HandBody.Emit(body, _anatomy, drawn, joints, HandAnatomy.ThumbToward(drawn, posture.Thumb),
            new HandLook(HandPlacement.PalmOpacity, KnuckleOpacity, 1, true, ToWorld(frame.Wrist + arm * ArmShown))
            {
                Grips = new Vector4(pose.Index.Press, pose.Middle.Press, pose.Ring.Press, pose.Little.Press) * HandPlacement.GripOpacity,
                ThumbGrips = pose.Thumb.Press * HandPlacement.GripOpacity,
            });

        // What the tools ask.
        (state.Knuckles, state.Across) = (ToWorld(frame.At(_anatomy.Row)), frame.Across);
        var bends = state.Bends;
        (bends[0], bends[1], bends[2], bends[3]) = (posture.Thumb.Radial, posture.Thumb.Palmar, posture.Thumb.Knuckle, posture.Thumb.End);
        for (var f = 0; f < 4; f++) (bends[4 + 4 * f], bends[5 + 4 * f], bends[6 + 4 * f], bends[7 + 4 * f]) = (posture[f].Spread, posture[f].Knuckle, posture[f].Middle, posture[f].End);
        (bends[20], bends[21], bends[22], bends[23]) = (place.W / HandFit.TurnArm, place.X / HandFit.TurnArm, place.Z / HandFit.TurnArm, place.Y / HandFit.TurnArm);
    }

    /// <summary>How far the worst pressing digit is from its key with the palm at <paramref name="place"/> (millimetres).</summary>
    private float Short(scoped in KeyFit fit, Vector4 place, in KeyHandPose pose, ReadOnlySpan<Vector3> tips)
    {
        fit.Frame(place, out var frame);
        var at = pose;
        var worst = 0f;
        Span<Vector3> thumb = stackalloc Vector3[4];
        for (var d = 0; d < KeyFinger.Count; d++)
        {
            if (at[d].Press <= 0.3f) continue;
            if (d > 0)
            {
                worst = MathF.Max(worst, HandSolver.Miss(_anatomy, d - 1, _anatomy.Axes(frame, d - 1, HandAnatomy.RestCup), 1, tips[d]));
            }
            else
            {
                HandSolver.Oppose(_anatomy, frame, tips[0], out var angles);
                _anatomy.PlaceThumb(frame, angles, thumb);
                worst = MathF.Max(worst, Vector3.Distance(thumb[3], tips[0]));
            }
        }
        return worst;
    }

    /// <summary>Where the digits' tips are for a pose, and how much each has to be there.</summary>
    private void Tips(in KeyHandPose pose, Span<Vector3> tips, Span<float> claims)
    {
        var at = pose;
        // (A finger that presses or is coming down has to be at its key; one only on its way goes where the hand lets it.)
        for (var d = 0; d < KeyFinger.Count; d++)
            (tips[d], claims[d]) = (TipOf(at[d], d), float.Lerp(FreeClaim, 1, at[d].Placed * Math.Clamp(MathF.Max(at[d].Press, 1 - at[d].Lift / KeyHandMotion.Waits), 0, 1)));
    }

    private KeyFit Fit(HandState state, in KeyHandPose pose, ReadOnlySpan<Vector3> tips, ReadOnlySpan<float> claims) => new()
    {
        Hand = _anatomy,
        Side = state.Side,
        Tips = tips,
        Claims = claims,
        // (One hand over the other: the upper one's palm is higher and further in, over the lower one's fingers.)
        // (And a hand that plays further in on its keys is at home further in.)
        Base = new Vector3(pose.Home + state.Side * MiddleFromRow * _anatomy.Size, KnucklesHigh * _anatomy.Size + MathF.Max(0, pose.Over) * OverHigh,
            -KnucklesIn - (pose.Over > 0 ? OverIn : UnderOut) * pose.Over - (pose.Line - (float)KeyTouch.Front)),
        Elbow = new Vector3(pose.Home + state.Side * ElbowOut, ElbowHigh + MathF.Max(0, pose.Over) * OverHigh, -KnucklesIn - (pose.Line - (float)KeyTouch.Front) + (_anatomy.PalmLength + Arm.ForearmLength) * ElbowBack),
    };

    /// <summary>The palm's place for a pose by itself: along the keys, in from their front edge, up from them
    /// (millimetres), and its turn (as <see cref="TurnArm"/> moves).</summary>
    private Vector4 Solve(HandState state, in KeyHandPose pose, ReadOnlySpan<Vector3> tips, ReadOnlySpan<float> claims, out float cost)
    {
        scoped var fit = Fit(state, pose, tips, claims);
        Span<float> x = stackalloc float[KeyFit.Unknowns];
        x.Clear();
        cost = LeastSquares.Minimize(ref fit, x, KeyFit.Residuals, PlacementSteps);
        return fit.Place(x);
    }

    /// <summary>The palm's places of the song's moments around now, as <see cref="KnowPalms"/> worked them out.</summary>
    private readonly struct PalmMoments(HandState state) : IPalmMoments
    {
        public bool At(long index, out Vector4 place, out float press)
        {
            var slot = (int)((index % Ring + Ring) % Ring);
            (place, press) = (state.Place[slot], state.Press[slot]);
            return state.Index[slot] == index && state.There[slot];
        }
    }

    private void DrawHandBodies(int height)
    {
        // (The hand under the other first.)
        var first = _hand2[0].Pose.Over > _hand2[1].Pose.Over ? 1 : 0;
        for (var i = 0; i < _hand2.Length; i++)
        {
            var h = i == 0 ? first : 1 - first;
            var presence = _hand2[h].Presence;
            if (presence <= 0.004f) continue;
            // (Each hand a little of its notes' colour: which is which shows where they cross.)
            var skin = Vector4.Lerp(ViewColors.Hand, Options.NoteColor(h == 0 ? 1 : 2), HandTint) with { W = ViewColors.Hand.W * presence };
            _bodies[h].Draw(_scene, skin, HandBlend, height, LaneCamera.Fov, within: HandWithin, trunk: HandTrunk);
        }
    }

    /// <summary>The finger's number over every fingertip that plays.</summary>
    private void DrawFingertipNumbers()
    {
        if (!Options.Hands || !Options.FingerNumbers) return;
        foreach (var state in _hand2)
        {
            if (state.Presence <= 0.004f) continue;
            for (var d = 0; d < KeyFinger.Count; d++)
            {
                var alpha = state.Presses[d] * state.Presence;
                if (alpha <= 0.05f || !_lane.Project(state.Tips[d] + new Vector3(0, NumberOver * PerMm * _unit, 0), _width, _height, out var p, out var scale)) continue;
                _text.AddCentered(FingerDigits[d + 1], p.X, p.Y, Math.Clamp(_unit * 44 * scale, 9, 26) * _textScale, ViewColors.FingerLabel with { W = alpha }, face: 1);
            }
        }
    }

    // ---------------- the probe ----------------

    int IHandProbe.HandDigits => KeyFinger.Count;
    float IHandProbe.HandPresence => Probed.Presence;
    Vector3 IHandProbe.HandKnuckles => Probed.Knuckles;
    Vector3 IHandProbe.HandAcross => Probed.Across;
    ReadOnlySpan<Vector3> IHandProbe.HandTips => Probed.Tips;
    ReadOnlySpan<float> IHandProbe.HandPresses => Probed.Presses;
    ReadOnlySpan<float> IHandProbe.HandBends => Probed.Bends;
    float IHandProbe.HandStrain => Probed.Strain;
    float IHandProbe.HandOffPlace => Probed.OffPlace;
    float IHandProbe.HandUnreached => MathF.Max(0, Probed.Unreached - MustBeOn);
    float IHandProbe.HandCaughtUp => Probed.CaughtUp;
    Vector3 IHandProbe.HandSolved => Probed.Solved;
    float IHandProbe.HandSolvedCost => Probed.SolvedCost;
    float IHandProbe.HandPosition => Probed.Pose.Home * PerMm;
}
