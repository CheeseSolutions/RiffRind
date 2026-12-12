using System.Numerics;
using RiffRind.Body;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Songs;
using RiffRind.Views.Body;

namespace RiffRind.Views.Guitar;

/// <summary>What <c>Shots --check</c> reads of the picking hand on the tremolo arm, in millimetres of hand, while it
/// has it fully: how far the worst holding finger's surface is from the arm's (<see cref="Off"/>), how deep the worst
/// bone of the hand is in the arm (<see cref="Through"/>), and how deep a holding finger is in the strings or the
/// body's top (<see cref="InStrings"/>).</summary>
public readonly record struct BarGripCheck(float Off, float Through, float InStrings);

/// <summary>
/// The tremolo arm and the picking hand on it (docs/whammy.md, "The hand on the bar"). The arm is a real one
/// (<see cref="TremoloArm"/>, <see cref="ViewOptions.TremoloArm"/>) screwed into a bridge past the highest string; it
/// turns freely and pitches with the bridge as the song's bar goes (<see cref="PluckPose.BarPush"/>): one rule,
/// whoever holds it. The hand holds it as a hand holds a rod, in the crook of curled fingers
/// (<see cref="HandSolver.Wrap"/>): while it plays, the arm is swung in under the ring and the little finger
/// (<see cref="PluckPose.BarHold"/>); with nothing to play, the same hand is carried onto the arm where it rests and
/// closes on it (<see cref="PluckPose.Bar"/>). In the picture only around the stretches the hand works it
/// (<see cref="PluckPose.BarShown"/>), with a hint of its bridge.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The socket from the pick (millimetres of hand): toward the bridge (a hand that holds the arm's end
    /// picks over the neck pickup, as far from the socket as the arm reaches), past the highest string, and how deep
    /// under the strings the bridge's plate lies. [EST: a Strat's hole is about 11 mm outside the high E's saddle.]</summary>
    private const float BarSocketAlong = 170f, BarSocketPast = 11f, BarPlateDepth = 9f;
    /// <summary>Nothing of the bar goes below the floor the strings stand on (world units).</summary>
    private const float BarAboveFloor = 0.12f;
    /// <summary>Where the arm rests when no hand has it: turned this far from the neck's way toward the low strings
    /// (radians). [EST: swung in beside the high strings, where players leave it.]</summary>
    private const float BarRestTurn = 0.08f;
    /// <summary>While the bar is in the picture the picking hand comes this far into it (world units along the neck),
    /// so that the bridge the arm is screwed into shows at the edge.</summary>
    private const float BarIn = 2.9f;
    /// <summary>A hand that has the arm turns this far over the strings about what it plays with (radians), its
    /// fingers from along the strings toward across them (a finger closes round a rod it crosses, not one it lies
    /// along), and rolls about it until the arm is in its fingers' crook, at most this far. [EST: by the grip's measures.]</summary>
    private const float BarYaw = 0.3f, BarRollMost = 0.45f;
    /// <summary>A hand has the arm by its end: the holding finger nearest the neck this far before it (millimetres), so
    /// that the fingers that don't hold it are past it.</summary>
    private const float BarEndClear = 5f;
    /// <summary>A finger's crook, where a rod lies in a curled finger: against the pad of its first bone, this far
    /// before the middle joint (millimetres); and how a finger is curled to have it there.</summary>
    private const float CrookBefore = 6f;
    private static readonly FingerAngles CrookCurl = new() { Knuckle = 0.7f, Middle = 1.3f, End = 0.9f };
    /// <summary>The bridge's hint (millimetres of hand): how far the plate reaches from the socket toward the neck and
    /// away from it, past the outer strings, and the saddles' length and radius.</summary>
    private const float PlateAhead = 18f, PlateBehind = 14f, PlateBeside = 6f, SaddleLength = 12f, SaddleRadius = 2.6f;

    private readonly Vector3[] _arm = new Vector3[TremoloArm.Points];
    private Vector3 _barSocket, _barBass;
    private float _barTurn, _barReach;
    private int _barStrings;
    /// <summary>How firmly each finger (index to little) has the arm this frame.</summary>
    private Vector4 _barGrips;
    private float _barOff;

    /// <summary>For Shots --check: the hand on the arm this frame (null: no hand has it fully).</summary>
    public BarGripCheck? BarGrip { get; private set; }

    private Vector3 ToNeck => new(-Mirror, 0, 0);

    /// <summary>How far of its whole travel the bar is at <paramref name="semitones"/> (-1 a whole dive to 1), half of
    /// it at <see cref="BarHalf"/> semitones: the one curve for the tails and the arm.</summary>
    private static float BarTravel(float semitones) => MathF.Tanh(semitones / BarHalf * 0.5493f);

    /// <summary>The bar's place this frame, at rest: its socket past the highest string toward the bridge from the
    /// picking hand's <paramref name="pickX"/>.</summary>
    private void PlaceBar(int strings, float pickX, Vector3 bass)
    {
        var scale = PickingScale;
        var x = pickX + Mirror * (BarSocketAlong * scale);
        var edge = RowHeight(strings - 1, strings, x);
        var y = MathF.Max(BarAboveFloor, edge - bass.Y * (BarSocketPast * scale));
        (_barSocket, _barBass, _barStrings) = (new Vector3(x, y, LineZ(x, edge)) + Front * (BarPlateDepth * scale), bass, strings);
        (_barTurn, _barGrips, _barOff, BarGrip) = (BarRestTurn, default, float.NaN, null);
        BuildArm(_barTurn, _arm);
    }

    private void BuildArm(float turn, Span<Vector3> points) =>
        TremoloArm.Build(Options.TremoloArm, _barSocket, ToNeck, _barBass, -Front, turn, -TremoloArm.FullPitch * BarTravel(_pickPose.BarPush), PickingScale, points);

    /// <summary>Where a rod lies in the crooks of fingers <paramref name="from"/> to <paramref name="to"/> of a hand at
    /// <paramref name="frame"/>, curled to hold it (<see cref="CrookCurl"/>, <see cref="CrookBefore"/>): their middle.</summary>
    private Vector3 Crook(in PalmFrame frame, float cup, int from, int to)
    {
        Span<Vector3> joints = stackalloc Vector3[4];
        var sum = Vector3.Zero;
        for (var f = from; f <= to; f++)
        {
            var axes = _hand.Axes(frame, f, cup);
            HandAnatomy.Bend(axes, _hand.Bones(f), frame.Scale, CrookCurl, joints);
            var bone = Vector3.Normalize(joints[1] - joints[0]);
            var toward = HandAnatomy.Plane(axes, 0).Toward;
            var pad = Vector3.Normalize(toward - Vector3.Dot(toward, bone) * bone);
            sum += joints[1] - bone * (CrookBefore * frame.Scale) + pad * ((_hand.Bones(f).AtMiddle + Options.TremoloArm.Radius) * frame.Scale);
        }
        return sum / (to - from + 1);
    }

    private static PalmFrame Turned(in PalmFrame frame, Vector3 about, Quaternion q) =>
        new(about + Vector3.Transform(frame.Wrist - about, q), Vector3.Transform(frame.Forward, q), Vector3.Transform(frame.Across, q),
            Vector3.Transform(frame.Volar, q), frame.Scale);

    /// <summary>
    /// A hand takes the arm (docs/whammy.md): <paramref name="hold"/> while it plays, with fingers
    /// <paramref name="first"/> to the little one; reaching for it (<see cref="_barReach"/>), with the middle, the ring
    /// and the little finger. It turns across the arm (<see cref="BarYaw"/>) about what it plays with
    /// (<paramref name="pivot"/>, which stays on its string), and while it plays it rolls about it until its fingers'
    /// crook is as far off the strings as the arm is; the arm is swung in to it (<see cref="AimBar"/>) and the hand
    /// goes along it to have it by its end; reaching, the hand goes to where the arm rests
    /// (<paramref name="carry"/>: how far it went, the pivot with it).
    /// </summary>
    private PalmFrame TakeBar(PalmFrame frame, float cup, Vector3 pivot, int first, float hold, out Vector3 carry)
    {
        var grip = MathF.Max(hold, _barReach);
        frame = Turned(frame, pivot, Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(ToNeck, -_barBass)), BarYaw * grip));
        float Off(Vector3 p) => (LineZ(p.X, p.Y) - p.Z) * _face;
        var level = Off(Vector3.Lerp(_arm[TremoloArm.Hold], _arm[TremoloArm.Hold + 1], 0.7f));
        var rolled = 0f;
        for (var pass = 0; pass < 2 && hold > 0.001f; pass++)
        {
            var crook = Crook(frame, cup, first, 3);
            var lever = crook - pivot;
            var flat = lever - Front * Vector3.Dot(lever, Front);
            if (flat.LengthSquared() < 1e-9f) break;
            var axis = Vector3.Normalize(Vector3.Cross(Front, flat));
            var rate = Vector3.Dot(Vector3.Cross(axis, lever), -Front);
            var roll = Math.Clamp(rolled + (level - Off(crook)) / rate * hold, -BarRollMost, BarRollMost) - rolled;
            (frame, rolled) = (Turned(frame, pivot, Quaternion.CreateFromAxisAngle(axis, roll)), rolled + roll);
        }
        var held = Crook(frame, cup, first, 3);
        AimBar(held, hold);
        carry = BarCarry(held, Crook(frame, cup, first, first), along: true) * (hold * (1 - _barReach))
            + BarCarry(Crook(frame, cup, 1, 3), Crook(frame, cup, 1, 1), along: false) * _barReach;
        return frame with { Wrist = frame.Wrist + carry };
    }

    /// <summary>
    /// The arm swung to a hand that holds it while it plays (<paramref name="hold"/> 0 to 1): turned in its socket so
    /// that its held stretch passes <paramref name="crook"/>, as seen along the riser (the turn is free; how far off
    /// the body the stretch is there is the arm's own). Not held, it rests (<see cref="BarRestTurn"/>).
    /// </summary>
    private void AimBar(Vector3 crook, float hold)
    {
        Span<Vector3> rest = stackalloc Vector3[TremoloArm.Points];
        TremoloArm.Build(Options.TremoloArm, _barSocket, ToNeck, _barBass, -Front, 0, 0, PickingScale, rest);
        // (Where the stretch is as far from the riser as the crook: turning doesn't change that.)
        Vector2 Flat(Vector3 p) => new(Vector3.Dot(p - _barSocket, ToNeck), Vector3.Dot(p - _barSocket, _barBass));
        Vector2 from = Flat(rest[TremoloArm.Hold]), to = Flat(rest[TremoloArm.Hold + 1]), at = Flat(crook);
        float lo = 0, hi = 1;
        for (var i = 0; i < 12; i++)
        {
            var mid = (lo + hi) / 2;
            if (Vector2.Lerp(from, to, mid).Length() < at.Length()) lo = mid; else hi = mid;
        }
        var on = Vector2.Lerp(from, to, lo);
        var turn = MathF.Atan2(at.Y, at.X) - MathF.Atan2(on.Y, on.X);
        _barTurn = float.Lerp(BarRestTurn, turn, (float)Easing.Smooth(hold));
        BuildArm(_barTurn, _arm);
    }

    /// <summary>
    /// How far a hand has to go to have the arm by its end (<see cref="BarEndClear"/>): its holding fingers' crook
    /// (<paramref name="crook"/>, their middle) on the held stretch, the one nearest the neck
    /// (<paramref name="first"/>: its crook) just before the end. A hand that plays goes only along the arm, which was
    /// swung to it (<paramref name="along"/>); one that reaches for it goes to where it is.
    /// </summary>
    private Vector3 BarCarry(Vector3 crook, Vector3 first, bool along)
    {
        Vector3 from = _arm[TremoloArm.Hold], to = _arm[TremoloArm.Hold + 1], way = Vector3.Normalize(to - from);
        var carry = from + way * (Vector3.Distance(from, to) - BarEndClear * PickingScale - Vector3.Dot(first - crook, way)) - crook;
        if (!along) return carry;
        var flat = way - Front * Vector3.Dot(way, Front);
        return flat * (Vector3.Dot(carry, way) / flat.LengthSquared());
    }

    /// <summary>
    /// The fingers of a hand at <paramref name="frame"/> close round the arm's held stretch, each as far as
    /// <paramref name="grips"/> says (index to little finger, 0 to 1): <see cref="HandSolver.Wrap"/>, on the rod or,
    /// where the finger is over it, on its tip.
    /// </summary>
    private void GripBar(in PalmFrame frame, ref HandPosture posture, Vector4 grips)
    {
        var shape = Options.TremoloArm;
        var scale = frame.Scale;
        Vector3 from = _arm[TremoloArm.Hold], to = _arm[TremoloArm.Hold + 1], along = Vector3.Normalize(to - from);
        var length = Vector3.Distance(from, to);
        _barGrips = grips;
        for (var f = 0; f < 4; f++)
        {
            var grip = f switch { 0 => grips.X, 1 => grips.Y, 2 => grips.Z, _ => grips.W };
            if (grip <= 0.01f) continue;
            var axes = _hand.Axes(frame, f, posture.Cup);
            // (Where along the stretch the finger is: by its crook.)
            var over = Vector3.Dot(Crook(frame, posture.Cup, f, f) - from, along);
            var radius = (length - over < shape.TipLength * scale ? shape.TipRadius : shape.Radius) * scale;
            // (A finger before the held stretch has the leg that leads to it.)
            var (on, way) = over < 0 ? (_arm[TremoloArm.Hold - 1], Vector3.Normalize(from - _arm[TremoloArm.Hold - 1])) : (from, along);
            var wrapped = HandSolver.Wrap(_hand, f, axes, scale, on, way, radius, 0, out var gap);
            posture[f] = FingerAngles.Lerp(posture[f], wrapped, grip);
            if (grip < 0.99f) continue;
            // (A finger past the arm's end holds nothing, however near the line through the arm it is.)
            var off = MathF.Max(gap, MathF.Max(-over - Vector3.Distance(_arm[TremoloArm.Hold - 1], from), over - length)) / scale;
            _barOff = float.IsNaN(_barOff) ? off : MathF.Max(_barOff, off);
        }
    }

    /// <summary>For Shots --check, from the picking hand's joints as drawn (<see cref="_joints"/>): see <see cref="BarGripCheck"/>.</summary>
    private void CheckBar()
    {
        if (float.IsNaN(_barOff)) return;
        var scale = PickingScale;
        var shape = Options.TremoloArm;
        float through = float.NegativeInfinity, inStrings = float.NegativeInfinity;
        void Bone(Vector3 a, Vector3 b, float radius)
        {
            for (var k = 1; k + 1 < TremoloArm.Points; k++)
            {
                var rod = (k + 1 == TremoloArm.Points - 1 && shape.TipLength > 0 ? MathF.Max(shape.Radius, shape.TipRadius * 0.5f) : shape.Radius) * scale;
                through = MathF.Max(through, (radius * scale + rod - TremoloArm.Apart(a, b, _arm[k], _arm[k + 1])) / scale);
            }
        }
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref _hand.Bones(f);
            var at = HandAnatomy.Knuckle(f);
            Bone(_joints[at], _joints[at + 1], (bones.AtKnuckle + bones.AtMiddle) / 2);
            Bone(_joints[at + 1], _joints[at + 2], (bones.AtMiddle + bones.AtEnd) / 2);
            Bone(_joints[at + 2], _joints[at + 3], (bones.AtEnd + bones.AtTip) / 2);
            Bone(_joints[HandAnatomy.Finger(f)], _joints[at], _hand.PalmHalf);
            var grip = f switch { 0 => _barGrips.X, 1 => _barGrips.Y, 2 => _barGrips.Z, _ => _barGrips.W };
            if (grip < 0.99f) continue;
            // (The strings, where the finger is over them; beside them the body's top, as deep as the bridge's plate.)
            for (var k = 1; k < 4; k++)
            {
                var p = _joints[at + k];
                var radius = k == 1 ? bones.AtMiddle : k == 2 ? bones.AtEnd : bones.AtTip;
                var beside = (RowHeight(_barStrings - 1, _barStrings, p.X) - p.Y) * _barBass.Y / scale;
                var floor = beside > PlateBeside ? BarPlateDepth : 0;
                inStrings = MathF.Max(inStrings, (p.Z - LineZ(p.X, p.Y)) * _face / scale + radius - floor);
            }
        }
        ref readonly var thumb = ref _hand[HandAnatomy.Thumb];
        Bone(_joints[HandAnatomy.ThumbKnuckle], _joints[HandAnatomy.ThumbEnd], (thumb.AtMiddle + thumb.AtEnd) / 2);
        Bone(_joints[HandAnatomy.ThumbEnd], _joints[HandAnatomy.ThumbTip], (thumb.AtEnd + thumb.AtTip) / 2);
        BarGrip = new(_barOff, through, inStrings);
    }

    /// <summary>The arm, and a hint of the bridge it is screwed into (a plain plate with a saddle per string), in the
    /// picture as far as <paramref name="shown"/>.</summary>
    private void DrawBar(float shown)
    {
        var alpha = shown * _handPresence;
        if (alpha <= 0.01f) return;
        var shape = Options.TremoloArm;
        var scale = PickingScale;
        Vector4 metal = ViewColors.BarArm with { W = ViewColors.BarArm.W * alpha }, tip = ViewColors.BarTip with { W = ViewColors.BarTip.W * alpha },
            plate = ViewColors.BarPlate with { W = ViewColors.BarPlate.W * alpha };
        // The plate: from past the highest string, where the socket is, to past the lowest; a saddle under each string.
        float ahead = _barSocket.X - Mirror * (PlateAhead * scale), behind = _barSocket.X + Mirror * (PlateBehind * scale);
        var deep = Front * (BarPlateDepth * scale);
        Vector3 Corner(float x, float row, float past)
        {
            var y = RowHeight(row, _barStrings, x) + _barBass.Y * (past * scale);
            return new Vector3(x, y, LineZ(x, RowHeight(row, _barStrings, x))) + deep;
        }
        float low = -PlateBeside, high = -(BarSocketPast + PlateBeside);
        Vector3 a = Corner(ahead, 0, -low), b = Corner(behind, 0, -low), c = Corner(behind, _barStrings - 1, high), d = Corner(ahead, _barStrings - 1, high);
        _barPlate.Add(a, b, c, plate);
        _barPlate.Add(a, c, d, plate);
        for (var s = 0; s < _barStrings; s++)
        {
            Vector3 front = Corner(ahead + Mirror * (3 * scale), s, 0), back = Corner(ahead + Mirror * ((3 + SaddleLength) * scale), s, 0);
            var lift = -Front * ((BarPlateDepth - SaddleRadius) * 0.6f * scale);
            _barBatch.Add(front + lift, SaddleRadius * scale, back + lift * 0.5f, SaddleRadius * scale, metal);
        }
        // The arm: a collar where it is screwed in, the rod along its line, its tip.
        _barBatch.Add(_arm[0], shape.Radius * 1.9f * scale, _arm[0] - Front * (3f * scale), shape.Radius * 1.9f * scale, metal);
        for (var k = 0; k + 1 < TremoloArm.Points; k++) _barBatch.Add(_arm[k], shape.Radius * scale, _arm[k + 1], shape.Radius * scale, metal);
        if (shape.TipLength <= 0) return;
        var end = _arm[TremoloArm.Points - 1];
        var back2 = end - Vector3.Normalize(end - _arm[TremoloArm.Hold]) * (shape.TipLength * scale);
        _barBatch.Add(back2, shape.TipRadius * scale, end, shape.TipRadius * scale, tip);
    }
}
