using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>A finger's bones in millimetres, from the knuckle to the tip, its thickness at the knuckle, and how far it
/// spreads sideways at the knuckle (radians, either way).</summary>
internal readonly record struct FingerBones(float Proximal, float Middle, float Distal, float Radius, float Spread)
{
    public float Length => Proximal + Middle + Distal;
}

/// <summary>
/// The ghost hands' skeleton: the bones of an average adult hand and how a finger bends. A finger is three bones in
/// one plane; its two outer joints bend together (the end joint two thirds of the middle one, as a real finger's do),
/// so where the knuckle and the tip are decides the whole finger. Pure geometry, in whatever units the caller scales
/// the bones to; a finger's joints are four points: knuckle, middle joint, end joint, tip.
/// </summary>
internal static class HandRig
{
    /// <summary>Points per finger: knuckle, middle joint, end joint, tip.</summary>
    public const int Joints = 4;
    public const int Thumb = 0, Index = 1, Pinky = 4;
    /// <summary>How far the middle joint bends at most (radians), and the end joint's share of it.</summary>
    public const float MaxBend = 1.92f, EndShare = 0.67f;
    /// <summary>The thumb's first bone is the one inside the palm (the ball of the thumb): how much of the way toward
    /// its target it swings from where it rests, and how far the joint between its two free bones bends (radians).</summary>
    public const float ThumbSwing = 0.3f, ThumbBend = 1.3f;
    /// <summary>The space between two knuckles (mm).</summary>
    public const float KnuckleGap = 20f;
    /// <summary>From the wrist to the middle finger's knuckle (mm), and how thick the hand is there (a radius).</summary>
    public const float PalmLength = 92f, PalmRadius = 10.5f;

    /// <summary>Index to pinky: how far behind the middle finger's knuckle each knuckle lies (mm): they form an arc.</summary>
    public static ReadOnlySpan<float> KnuckleBack => [3, 0, 5, 15];

    /// <summary>Thumb, index, middle, ring, pinky.</summary>
    public static readonly FingerBones[] Fingers =
    [
        new(46, 32, 26, 10f, 0.6f),
        new(40, 23, 18, 8.5f, 0.38f),
        new(44, 27, 19, 8.5f, 0.24f),
        new(41, 25, 18, 8f, 0.24f),
        new(32, 18, 16, 7f, MaxSpread),
    ];

    /// <summary>
    /// Bends a finger so that it runs from <paramref name="knuckle"/> to <paramref name="tip"/>, its joints bulging
    /// toward <paramref name="pole"/> (a direction). A tip out of reach, or closer than a curled finger gets, is met as
    /// nearly as the finger can: false. <paramref name="scale"/>: units per millimetre.
    /// </summary>
    public static bool Reach(Vector3 knuckle, Vector3 tip, Vector3 pole, in FingerBones bones, float scale, Span<Vector3> joints)
    {
        float l1 = bones.Proximal * scale, l2 = bones.Middle * scale, l3 = bones.Distal * scale;
        var to = tip - knuckle;
        var d = to.Length();
        var e1 = d > 1e-6f ? to / d : Vector3.UnitY;
        var side = pole - Vector3.Dot(pole, e1) * e1;
        if (side.LengthSquared() < 1e-8f)
        {
            // The pole points along the finger: any side will do.
            var other = MathF.Abs(e1.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            side = other - Vector3.Dot(other, e1) * e1;
        }
        var e2 = Vector3.Normalize(side);

        // The distance from knuckle to tip shrinks as the finger bends: find the bend for this distance.
        float lo = 0, hi = MaxBend;
        var reached = d <= Span(l1, l2, l3, 0) && d >= Span(l1, l2, l3, MaxBend);
        for (var i = 0; i < 18; i++)
        {
            var mid = (lo + hi) / 2;
            if (Span(l1, l2, l3, mid) > d) lo = mid; else hi = mid;
        }
        var bend = (lo + hi) / 2;
        // In the finger's plane, the first bone along x: bending turns the next bones toward −y; then the whole finger
        // is turned so that its tip lies on the line to the target, which lifts the joints toward the pole.
        var p1 = new Vector2(l1, 0);
        var p2 = p1 + l2 * new Vector2(MathF.Cos(bend), -MathF.Sin(bend));
        var p3 = p2 + l3 * new Vector2(MathF.Cos(bend * (1 + EndShare)), -MathF.Sin(bend * (1 + EndShare)));
        var turn = -MathF.Atan2(p3.Y, p3.X);
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        Vector3 Place(Vector2 p) => knuckle + e1 * (p.X * cos - p.Y * sin) + e2 * (p.X * sin + p.Y * cos);
        joints[0] = knuckle;
        joints[1] = Place(p1);
        joints[2] = Place(p2);
        joints[3] = Place(p3);
        return reached;
    }

    /// <summary>
    /// Poses a thumb. Its first bone lies in the hand, from <paramref name="root"/> (at the wrist) toward
    /// <paramref name="home"/> (where the thumb's knuckle rests beside the palm), and only swings a little toward the
    /// <paramref name="tip"/> wanted (<see cref="ThumbSwing"/>): it opposes, it doesn't reach. The two free bones go
    /// on from there to the tip, their one joint bulging toward <paramref name="pole"/> and bending
    /// <see cref="ThumbBend"/> at most. A tip they don't get to is pointed at: false.
    /// </summary>
    public static bool Oppose(Vector3 root, Vector3 home, Vector3 tip, Vector3 pole, in FingerBones bones, float scale, Span<Vector3> joints)
    {
        float l1 = bones.Proximal * scale, l2 = bones.Middle * scale, l3 = bones.Distal * scale;
        var rest = Vector3.Normalize(home - root);
        var wanted = tip - root;
        var first = wanted.LengthSquared() > 1e-10f ? Vector3.Normalize(Vector3.Lerp(rest, Vector3.Normalize(wanted), ThumbSwing)) : rest;
        joints[0] = root;
        joints[1] = root + first * l1;
        var to = tip - joints[1];
        var d = to.Length();
        var e1 = d > 1e-6f ? to / d : first;
        var side = pole - Vector3.Dot(pole, e1) * e1;
        if (side.LengthSquared() < 1e-8f) side = first - Vector3.Dot(first, e1) * e1;
        var e2 = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.Zero;
        // Two bones: the joint's place from the distance, which the joint's bend limits from below.
        var shortest = MathF.Sqrt(l2 * l2 + l3 * l3 + 2 * l2 * l3 * MathF.Cos(ThumbBend));
        var reached = d <= l2 + l3 && d >= shortest;
        var span = Math.Clamp(d, shortest, l2 + l3 - 1e-5f);
        var along = (l2 * l2 + span * span - l3 * l3) / (2 * span);
        var up = MathF.Sqrt(MathF.Max(0, l2 * l2 - along * along));
        joints[2] = joints[1] + e1 * along + e2 * up;
        joints[3] = joints[1] + e1 * span;
        return reached;
    }

    /// <summary>How far the freest finger (the little one) spreads sideways at its knuckle; the index nearly as far, the
    /// middle and ring fingers about half (<see cref="FingerBones.Spread"/>). And how far a knuckle bends back and forward (radians).</summary>
    public const float MaxSpread = 0.42f, KnuckleExtend = 0.3f, KnuckleFlex = 1.6f;

    /// <summary>
    /// Bends a finger of a hand toward <paramref name="tip"/> as a real finger can: it leaves the
    /// <paramref name="knuckle"/> along <paramref name="forward"/> (from the wrist to the fingers), spreads sideways along
    /// <paramref name="across"/> by at most its <see cref="FingerBones.Spread"/>, and bends only toward <paramref name="volar"/> (the
    /// palm's side): at the knuckle between a little backward and a right angle, at the outer joints together. The three
    /// directions are unit vectors at right angles. A tip no such finger gets to is met as nearly as it can: false.
    /// </summary>
    public static bool Flex(Vector3 knuckle, Vector3 forward, Vector3 volar, Vector3 across, Vector3 tip,
        in FingerBones bones, float scale, Span<Vector3> joints)
    {
        float l1 = bones.Proximal * scale, l2 = bones.Middle * scale, l3 = bones.Distal * scale;
        var to = tip - knuckle;
        // Sideways first: the plane the finger bends in.
        // (A tip beside or behind the knuckle asks for no more spread than one a quarter finger ahead.)
        var wanted = MathF.Atan2(Vector3.Dot(to, across), MathF.Max(Vector3.Dot(to, forward), 0.25f * (l1 + l2 + l3)));
        var spread = Math.Clamp(wanted, -bones.Spread, bones.Spread);
        var along = forward * MathF.Cos(spread) + across * MathF.Sin(spread);
        float u = Vector3.Dot(to, along), v = Vector3.Dot(to, volar);
        var d = MathF.Sqrt(u * u + v * v);
        float lo = 0, hi = MaxBend;
        for (var i = 0; i < 18; i++)
        {
            var mid = (lo + hi) / 2;
            if (Span(l1, l2, l3, mid) > d) lo = mid; else hi = mid;
        }
        var bend = (lo + hi) / 2;
        // The bent finger's own turn from its first bone to its tip, and the knuckle's bend that points the tip at the target.
        var own = MathF.Atan2(l2 * MathF.Sin(bend) + l3 * MathF.Sin(bend * (1 + EndShare)),
            l1 + l2 * MathF.Cos(bend) + l3 * MathF.Cos(bend * (1 + EndShare)));
        var aim = MathF.Atan2(v, u) - own;
        var flex = Math.Clamp(aim, -KnuckleExtend, KnuckleFlex);
        Vector3 Direction(float angle) => along * MathF.Cos(angle) + volar * MathF.Sin(angle);
        joints[0] = knuckle;
        joints[1] = joints[0] + Direction(flex) * l1;
        joints[2] = joints[1] + Direction(flex + bend) * l2;
        joints[3] = joints[2] + Direction(flex + bend * (1 + EndShare)) * l3;
        return Vector3.Distance(joints[3], tip) < 0.02f * (l1 + l2 + l3);
    }

    /// <summary>
    /// A finger curled by given angles (radians, at the knuckle, the middle and the end joint): it leaves the
    /// <paramref name="knuckle"/> along <paramref name="forward"/> and curls toward <paramref name="toward"/>
    /// (both unit vectors, at right angles).
    /// </summary>
    public static void Curl(Vector3 knuckle, Vector3 forward, Vector3 toward, in FingerBones bones, float scale,
        float atKnuckle, float atMiddle, float atEnd, Span<Vector3> joints)
    {
        Vector3 Direction(float angle) => forward * MathF.Cos(angle) + toward * MathF.Sin(angle);
        joints[0] = knuckle;
        joints[1] = joints[0] + Direction(atKnuckle) * (bones.Proximal * scale);
        joints[2] = joints[1] + Direction(atKnuckle + atMiddle) * (bones.Middle * scale);
        joints[3] = joints[2] + Direction(atKnuckle + atMiddle + atEnd) * (bones.Distal * scale);
    }

    /// <summary>How far the tip is from the knuckle when the middle joint is bent by <paramref name="bend"/>.</summary>
    private static float Span(float l1, float l2, float l3, float bend)
    {
        var x = l1 + l2 * MathF.Cos(bend) + l3 * MathF.Cos(bend * (1 + EndShare));
        var y = l2 * MathF.Sin(bend) + l3 * MathF.Sin(bend * (1 + EndShare));
        return MathF.Sqrt(x * x + y * y);
    }
}
