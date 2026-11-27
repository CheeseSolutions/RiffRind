using System.Numerics;

namespace Fretbuzz.Views;

/// <summary>A finger's bones in millimetres, from the knuckle to the tip, and its thickness at the knuckle.</summary>
internal readonly record struct FingerBones(float Proximal, float Middle, float Distal, float Radius)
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
    /// <summary>The space between two knuckles (mm).</summary>
    public const float KnuckleGap = 20f;
    /// <summary>From the wrist to the middle finger's knuckle (mm), and how thick the hand is there (a radius).</summary>
    public const float PalmLength = 92f, PalmRadius = 10.5f;

    /// <summary>Index to pinky: how far behind the middle finger's knuckle each knuckle lies (mm): they form an arc.</summary>
    public static ReadOnlySpan<float> KnuckleBack => [3, 0, 5, 15];

    /// <summary>
    /// The knuckle of finger <paramref name="finger"/> (0 = index … 3 = pinky) of a hand whose knuckle row has its
    /// middle at <paramref name="middle"/>: <paramref name="across"/> points from the index to the pinky,
    /// <paramref name="forward"/> from the wrist to the fingers.
    /// </summary>
    public static Vector3 Knuckle(Vector3 middle, Vector3 across, Vector3 forward, int finger, float scale) =>
        middle + across * ((finger - 1.5f) * KnuckleGap * scale) - forward * (KnuckleBack[finger] * scale);

    /// <summary>The wrist of that hand.</summary>
    public static Vector3 Wrist(Vector3 middle, Vector3 forward, float scale) => middle - forward * (PalmLength * scale);

    /// <summary>Thumb, index, middle, ring, pinky.</summary>
    public static readonly FingerBones[] Fingers =
    [
        new(38, 30, 24, 10f),
        new(40, 23, 18, 8.5f),
        new(44, 27, 19, 8.5f),
        new(41, 25, 18, 8f),
        new(32, 18, 16, 7f),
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

    /// <summary>How far a finger spreads sideways at its knuckle at most, and how far the knuckle bends back and forward (radians).</summary>
    public const float MaxSpread = 0.42f, KnuckleExtend = 0.3f, KnuckleFlex = 1.6f;

    /// <summary>
    /// Bends a finger of a hand toward <paramref name="tip"/> as a real finger can: it leaves the
    /// <paramref name="knuckle"/> along <paramref name="forward"/> (from the wrist to the fingers), spreads sideways along
    /// <paramref name="across"/> by at most <see cref="MaxSpread"/>, and bends only toward <paramref name="volar"/> (the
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
        var spread = Math.Clamp(wanted, -MaxSpread, MaxSpread);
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
