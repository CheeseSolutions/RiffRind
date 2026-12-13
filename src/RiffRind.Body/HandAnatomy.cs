using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace RiffRind.Body;

/// <summary>
/// A digit's bones in millimetres, joint to joint: the metacarpal inside the palm, then the three free bones (a
/// thumb has two: its <see cref="Middle"/> is 0). The last bone ends in the middle of the fingertip's round end (its
/// "tip" joint; the flesh goes on by <see cref="AtTip"/>).
/// Half its depth (palm side to back) at the knuckle, the middle joint, the end joint and the tip; it is
/// <see cref="HandAnatomy.Broader"/> times as wide. <see cref="Spread"/>: how far it goes sideways at the knuckle with
/// the knuckle straight (radians, either way).
/// </summary>
public readonly record struct DigitBones(float Metacarpal, float Proximal, float Middle, float Distal,
    float AtKnuckle, float AtMiddle, float AtEnd, float AtTip, float Spread)
{
    /// <summary>From the knuckle to the tip, straight.</summary>
    public float Length => Proximal + Middle + Distal;
}

/// <summary>A finger's joint angles (radians): sideways at the knuckle (toward the little finger's side: positive),
/// then bending toward the palm at the knuckle, the middle joint and the end joint.</summary>
[SuppressMessage("Design", "CA1051", Justification = "A posture is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct FingerAngles
{
    public float Spread, Knuckle, Middle, End;

    public static FingerAngles Lerp(in FingerAngles a, in FingerAngles b, float t) => new()
    {
        Spread = float.Lerp(a.Spread, b.Spread, t),
        Knuckle = float.Lerp(a.Knuckle, b.Knuckle, t),
        Middle = float.Lerp(a.Middle, b.Middle, t),
        End = float.Lerp(a.End, b.End, t),
    };
}

/// <summary>A thumb's joint angles (radians). Its metacarpal turns at the wrist two ways: <see cref="Radial"/>, away
/// from the index in the palm's plane (0: alongside it), and <see cref="Palmar"/>, out of that plane toward the palm's
/// side. Its two free bones bend at the <see cref="Knuckle"/> and the <see cref="End"/> joint, toward the fingers.</summary>
[SuppressMessage("Design", "CA1051", Justification = "A posture is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct ThumbAngles
{
    public float Radial, Palmar, Knuckle, End;

    public static ThumbAngles Lerp(in ThumbAngles a, in ThumbAngles b, float t) => new()
    {
        Radial = float.Lerp(a.Radial, b.Radial, t),
        Palmar = float.Lerp(a.Palmar, b.Palmar, t),
        Knuckle = float.Lerp(a.Knuckle, b.Knuckle, t),
        End = float.Lerp(a.End, b.End, t),
    };
}

/// <summary>A whole hand's joint angles: what a hand is doing, whatever it is doing it on. <see cref="Cup"/>: how far
/// the palm is cupped (0 flat, 1 as far as the ring and little fingers' metacarpals fold toward the palm).</summary>
[SuppressMessage("Design", "CA1051", Justification = "A posture is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct HandPosture
{
    public FingerAngles Index, Middle, Ring, Little;
    public ThumbAngles Thumb;
    public float Cup;

    /// <summary>Finger <paramref name="f"/> (0 the index to 3 the little finger).</summary>
    [System.Diagnostics.CodeAnalysis.UnscopedRef]
    public ref FingerAngles this[int f] => ref System.Runtime.CompilerServices.Unsafe.Add(ref Index, f);

    public static HandPosture Lerp(in HandPosture a, in HandPosture b, float t) => new()
    {
        Index = FingerAngles.Lerp(a.Index, b.Index, t),
        Middle = FingerAngles.Lerp(a.Middle, b.Middle, t),
        Ring = FingerAngles.Lerp(a.Ring, b.Ring, t),
        Little = FingerAngles.Lerp(a.Little, b.Little, t),
        Thumb = ThumbAngles.Lerp(a.Thumb, b.Thumb, t),
        Cup = float.Lerp(a.Cup, b.Cup, t),
    };
}

/// <summary>
/// Where a hand is: its wrist, the direction from the wrist to the fingers, from the index to the little finger
/// (which makes it a left or a right hand) and where the palm faces (unit vectors at right angles), and how large it
/// is drawn (units per millimetre).
/// </summary>
public readonly record struct PalmFrame(Vector3 Wrist, Vector3 Forward, Vector3 Across, Vector3 Volar, float Scale)
{
    /// <summary>A place in the hand (millimetres: across, forward, toward the palm's side) in the picture.</summary>
    public Vector3 At(Vector3 local) => Wrist + Direction(local) * Scale;
    public Vector3 Direction(Vector3 local) => Across * local.X + Forward * local.Y + Volar * local.Z;

    /// <summary>Halfway between two hands' places, for a hand changing what it does (directions are squared up again).</summary>
    public static PalmFrame Lerp(in PalmFrame a, in PalmFrame b, float t)
    {
        var forward = Vector3.Normalize(Vector3.Lerp(a.Forward, b.Forward, t));
        var across = Vector3.Lerp(a.Across, b.Across, t);
        across = Vector3.Normalize(across - Vector3.Dot(across, forward) * forward);
        var volar = Vector3.Cross(forward, across);
        if (Vector3.Dot(volar, Vector3.Lerp(a.Volar, b.Volar, t)) < 0) volar = -volar;
        return new(Vector3.Lerp(a.Wrist, b.Wrist, t), forward, across, volar, float.Lerp(a.Scale, b.Scale, t));
    }
}

/// <summary>The directions a finger moves in at its knuckle: it leaves the <see cref="Knuckle"/> along
/// <see cref="Forward"/>, spreads toward <see cref="Across"/> and bends toward <see cref="Toward"/> (not quite the
/// palm's side: bent fingers point at the base of the thumb).</summary>
public readonly record struct FingerAxes(Vector3 Knuckle, Vector3 Forward, Vector3 Across, Vector3 Toward);

/// <summary>
/// The skeleton of a hand, for whatever a hand does on whatever instrument: bone lengths, where the joints are in
/// the palm, how thick the digits are, how far each joint turns, how a relaxed hand holds itself and how much the
/// fingers move with each other. An average adult's (bones: Buryanov and Kotiuk 2010; ranges: Lin, Wu and Huang 2000;
/// see docs/hand-anatomy.md for every number's source and which are estimates), scaled as a whole for a smaller or a
/// larger hand. Lengths in millimetres, angles in radians. One table serves both hands: a <see cref="PalmFrame"/>'s
/// directions say which.
/// </summary>
public sealed class HandAnatomy
{
    public const int Thumb = 0, Index = 1, Little = 4;
    /// <summary>The joints of <see cref="Place"/>, in OpenXR's order (XR_EXT_hand_tracking): the palm, the wrist, the
    /// thumb's four (metacarpal's base, knuckle, end joint, tip), then each finger's five (metacarpal's base,
    /// knuckle, middle joint, end joint, tip).</summary>
    public const int Joints = 26, Palm = 0, Wrist = 1, ThumbBase = 2, ThumbKnuckle = 3, ThumbEnd = 4, ThumbTip = 5;
    /// <summary>The first joint of finger <paramref name="f"/> (0 the index): its metacarpal's base; the knuckle,
    /// middle joint, end joint and tip follow.</summary>
    public static int Finger(int f) => 6 + 5 * f;
    public static int Knuckle(int f) => Finger(f) + 1;
    public static int Tip(int f) => Finger(f) + 4;

    /// <summary>How far a finger's middle joint bends, and its end joint with it when nothing loads the fingertip: two
    /// thirds as far (the tendons couple them).</summary>
    public const float MiddleBend = 1.92f, EndShare = 0.67f;
    /// <summary>How far the end joint bends by itself, and back (a fingertip pressing down: a little; a finger lying
    /// flat across strings or keys: further).</summary>
    public const float EndBend = 1.57f, EndBack = 0.17f, EndFlat = 0.52f;
    /// <summary>How far a knuckle bends back and toward the palm.</summary>
    public const float KnuckleBack = 0.3f, KnuckleBend = 1.6f;
    /// <summary>A digit is this much wider than deep.</summary>
    public const float Broader = 1.12f;
    /// <summary>The thumb's ranges: away from the index in the palm's plane, out of that plane, and its two joints.</summary>
    public const float ThumbRadialMin = -0.35f, ThumbRadialMax = 1.05f, ThumbPalmarMax = 0.87f,
        ThumbKnuckleMin = -0.1f, ThumbKnuckleMax = 1.05f, ThumbEndMin = -0.26f, ThumbEndMax = 1.4f;
    /// <summary>How far the ring and the little finger's metacarpals fold toward the palm when it cups.</summary>
    public const float RingFold = 0.21f, LittleFold = 0.44f;
    /// <summary>How cupped a relaxed palm is.</summary>
    public const float RestCup = 0.35f;

    /// <summary>Thumb, index, middle, ring, little finger (an average hand, about 187 mm long).</summary>
    private static readonly DigitBones[] Average =
    [
        new(46.2f, 31.6f, 0, 21.7f, 9.6f, 8.8f, 8.8f, 7.4f, 0.6f),
        new(68.1f, 39.8f, 22.4f, 15.8f, 8.7f, 7.8f, 6.7f, 5.7f, 0.38f),
        new(64.6f, 44.6f, 26.3f, 17.4f, 9.0f, 8.1f, 6.9f, 5.9f, 0.24f),
        new(58.0f, 41.4f, 25.7f, 17.3f, 8.5f, 7.7f, 6.6f, 5.6f, 0.24f),
        new(53.7f, 32.7f, 18.1f, 16.0f, 7.6f, 6.7f, 5.8f, 5.0f, 0.42f),
    ];

    /// <summary>The knuckles in the palm (index to little finger), from the wrist: across (toward the little finger),
    /// forward, toward the palm's side. They lie on an arc, the little finger's well behind, and the outer two a little
    /// toward the palm (a relaxed hand's cup, <see cref="RestCup"/>).</summary>
    private static readonly Vector3[] KnucklesAt = [new(-30, 92, -4), new(-9, 95, -4), new(10.5f, 90, -2), new(28.5f, 80, 2.5f)];
    /// <summary>The metacarpals' bases at the wrist (thumb, then index to little finger).</summary>
    private static readonly Vector3[] BasesAt = [new(-22, 20, 8), new(-17, 27, -3), new(-6, 31, -4), new(5, 30, -3), new(15, 27, -1)];
    /// <summary>How each finger leaves its knuckle when straight: fanned out a little (radians toward the little
    /// finger's side), and how far from the palm's side toward the thumb's it bends (bent fingers converge on the
    /// thumb's base).</summary>
    private static readonly float[] Fan = [-0.07f, 0, 0.06f, 0.14f], Converge = [0, 0.05f, 0.14f, 0.26f];

    /// <summary>A relaxed hand: the fingers a little bent, each more than the one before; the thumb beside the index.</summary>
    public static HandPosture Rest { get; } = new()
    {
        Index = new() { Knuckle = 0.44f, Middle = 0.61f, End = 0.41f },
        Middle = new() { Knuckle = 0.52f, Middle = 0.7f, End = 0.47f },
        Ring = new() { Knuckle = 0.61f, Middle = 0.79f, End = 0.53f },
        Little = new() { Knuckle = 0.7f, Middle = 0.87f, End = 0.58f },
        Thumb = RestThumb,
        Cup = RestCup,
    };

    public static ThumbAngles RestThumb => new() { Radial = 0.6f, Palmar = 0.35f, Knuckle = 0.25f, End = 0.2f };

    /// <summary>How much of a neighbour's bending a free finger goes along with (index to little finger): the ring
    /// finger, which shares most of its tendons, the most; the index the least.</summary>
    public static ReadOnlySpan<float> Dependence => [0.25f, 0.45f, 0.6f, 0.5f];
    /// <summary>How much further than its neighbour a knuckle bends at most (index/middle, middle/ring, ring/little).</summary>
    public static ReadOnlySpan<float> KnuckleApart => [0.52f, 0.44f, 0.52f];

    private readonly DigitBones[] _digits = new DigitBones[5];
    private readonly Vector3[] _knuckles = new Vector3[4], _bases = new Vector3[5];

    /// <summary>The average hand.</summary>
    public static HandAnatomy Medium { get; } = new(1);
    /// <summary>A hand <paramref name="size"/> times the average one's in every measure.</summary>
    public HandAnatomy(float size)
    {
        Size = size;
        for (var d = 0; d < 5; d++)
        {
            var a = Average[d];
            _digits[d] = a with
            {
                Metacarpal = a.Metacarpal * size,
                Proximal = a.Proximal * size,
                Middle = a.Middle * size,
                Distal = a.Distal * size,
                AtKnuckle = a.AtKnuckle * size,
                AtMiddle = a.AtMiddle * size,
                AtEnd = a.AtEnd * size,
                AtTip = a.AtTip * size,
            };
            _bases[d] = BasesAt[d] * size;
        }
        for (var f = 0; f < 4; f++) _knuckles[f] = KnucklesAt[f] * size;
    }

    public float Size { get; }
    /// <summary>A digit's bones (<see cref="Thumb"/>, <see cref="Index"/> to <see cref="Little"/>).</summary>
    public ref readonly DigitBones this[int digit] => ref _digits[digit];
    /// <summary>Finger <paramref name="f"/>'s bones (0 the index).</summary>
    public ref readonly DigitBones Bones(int f) => ref _digits[Index + f];
    /// <summary>Where finger <paramref name="f"/>'s knuckle is in a relaxed palm, from the wrist (millimetres:
    /// across, forward, toward the palm's side), and the middle of the knuckles' row.</summary>
    public Vector3 KnuckleAt(int f) => _knuckles[f];
    public Vector3 Row => (_knuckles[1] + _knuckles[2]) / 2;
    /// <summary>Half the palm's thickness at its middle.</summary>
    public float PalmHalf => 9.5f * Size;
    /// <summary>From the wrist to the middle finger's knuckle.</summary>
    public float PalmLength => _knuckles[1].Y;
    /// <summary>Half the wrist's width and depth.</summary>
    public Vector2 WristHalf => new Vector2(27, 18) * Size;

    /// <summary>How far finger <paramref name="f"/> spreads sideways with its knuckle bent by <paramref name="knuckle"/>:
    /// all the way with it straight, hardly at all bent to a right angle (the knuckle's ligaments tighten).</summary>
    public float SpreadAt(int f, float knuckle) => Bones(f).Spread * MathF.Pow(MathF.Max(0, MathF.Cos(MathF.Max(knuckle, 0))), 0.7f);

    /// <summary>Where finger <paramref name="f"/>'s knuckle is and which ways it turns, in the picture, for a palm
    /// cupped by <paramref name="cup"/>.</summary>
    public FingerAxes Axes(in PalmFrame frame, int f, float cup)
    {
        // The ring and the little finger's metacarpals fold toward the palm about their bases.
        var fold = (f == 2 ? RingFold : f == 3 ? LittleFold : 0) * (cup - RestCup);
        float cos = MathF.Cos(fold), sin = MathF.Sin(fold);
        Vector3 Folded(Vector3 v) => new(v.X, v.Y * cos - v.Z * sin, v.Y * sin + v.Z * cos);
        var knuckle = _bases[Index + f] + Folded(_knuckles[f] - _bases[Index + f]);
        float fanCos = MathF.Cos(Fan[f]), fanSin = MathF.Sin(Fan[f]);
        Vector3 forward = Folded(new(fanSin, fanCos, 0)), across = Folded(new(fanCos, -fanSin, 0)), volar = Folded(new(0, 0, 1));
        var toward = volar * MathF.Cos(Converge[f]) - across * MathF.Sin(Converge[f]);
        return new(frame.At(knuckle), frame.Direction(forward), frame.Direction(across), frame.Direction(toward));
    }

    /// <summary>
    /// Every joint of the hand at <paramref name="frame"/> in <paramref name="posture"/> (<see cref="Joints"/> points,
    /// OpenXR's order): the one place angles become places.
    /// </summary>
    public void Place(in PalmFrame frame, in HandPosture posture, Span<Vector3> joints)
    {
        joints[Wrist] = frame.Wrist;
        for (var f = 0; f < 4; f++)
        {
            var axes = Axes(frame, f, posture.Cup);
            var at = Finger(f);
            // (The base stays where the wrist has it; the knuckle is where the folded metacarpal ends.)
            joints[at] = frame.At(_bases[Index + f]);
            Bend(axes, Bones(f), frame.Scale, Posture(posture, f), joints.Slice(at + 1, 4));
        }
        joints[Palm] = (joints[Finger(1)] + joints[Knuckle(1)]) / 2;
        PlaceThumb(frame, posture.Thumb, joints.Slice(ThumbBase, 4));
    }

    private static FingerAngles Posture(in HandPosture posture, int f) => f switch { 0 => posture.Index, 1 => posture.Middle, 2 => posture.Ring, _ => posture.Little };

    /// <summary>A finger's knuckle, middle joint, end joint and tip for its angles.</summary>
    public static void Bend(in FingerAxes axes, in DigitBones bones, float scale, in FingerAngles angles, Span<Vector3> joints)
    {
        var (along, toward) = Plane(axes, angles.Spread);
        Vector3 Direction(float angle) => along * MathF.Cos(angle) + toward * MathF.Sin(angle);
        joints[0] = axes.Knuckle;
        joints[1] = joints[0] + Direction(angles.Knuckle) * (bones.Proximal * scale);
        joints[2] = joints[1] + Direction(angles.Knuckle + angles.Middle) * (bones.Middle * scale);
        joints[3] = joints[2] + Direction(angles.Knuckle + angles.Middle + angles.End) * (bones.Distal * scale);
    }

    /// <summary>The plane a finger spread by <paramref name="spread"/> bends in: the direction it leaves the knuckle
    /// in, and the direction it bends toward (at right angles).</summary>
    public static (Vector3 Along, Vector3 Toward) Plane(in FingerAxes axes, float spread)
    {
        var along = axes.Forward * MathF.Cos(spread) + axes.Across * MathF.Sin(spread);
        var toward = axes.Toward - Vector3.Dot(axes.Toward, along) * along;
        return (along, Vector3.Normalize(toward));
    }

    /// <summary>The thumb's base, knuckle, end joint and tip for its angles.</summary>
    /// <summary>Where the thumb starts, in the palm's frame (millimetres).</summary>
    public Vector3 ThumbBaseAt => _bases[Thumb];

    public void PlaceThumb(in PalmFrame frame, in ThumbAngles angles, Span<Vector3> joints)
    {
        ref readonly var bones = ref _digits[Thumb];
        float radialCos = MathF.Cos(angles.Radial), radialSin = MathF.Sin(angles.Radial), palmarCos = MathF.Cos(angles.Palmar), palmarSin = MathF.Sin(angles.Palmar);
        var metacarpal = (frame.Forward * radialCos - frame.Across * radialSin) * palmarCos + frame.Volar * palmarSin;
        // The thumb's pad turns to face the fingers as it comes out of the palm's plane (it opposes them).
        var toward = ThumbToward(frame, angles);
        Vector3 Direction(float angle) => metacarpal * MathF.Cos(angle) + toward * MathF.Sin(angle);
        joints[0] = frame.At(_bases[Thumb]);
        joints[1] = joints[0] + metacarpal * (bones.Metacarpal * frame.Scale);
        joints[2] = joints[1] + Direction(angles.Knuckle) * (bones.Proximal * frame.Scale);
        joints[3] = joints[2] + Direction(angles.Knuckle + angles.End) * (bones.Distal * frame.Scale);
    }

    /// <summary>Which way the thumb's joints bend (its pad's side) for its angles: a unit vector.</summary>
    public static Vector3 ThumbToward(in PalmFrame frame, in ThumbAngles angles)
    {
        float radialCos = MathF.Cos(angles.Radial), radialSin = MathF.Sin(angles.Radial), palmarCos = MathF.Cos(angles.Palmar), palmarSin = MathF.Sin(angles.Palmar);
        var metacarpal = (frame.Forward * radialCos - frame.Across * radialSin) * palmarCos + frame.Volar * palmarSin;
        var turned = ThumbTurn + ThumbTurnMore * angles.Palmar;
        var side = frame.Across * MathF.Cos(turned) + frame.Volar * MathF.Sin(turned);
        return Vector3.Normalize(side - Vector3.Dot(side, metacarpal) * metacarpal);
    }

    /// <summary>Which way the thumb's joints bend with the thumb in the palm's plane (from across the palm toward its
    /// side), and how much further toward the palm's side per radian the thumb is out of that plane.</summary>
    private const float ThumbTurn = 0.5f, ThumbTurnMore = 0.6f;
}
