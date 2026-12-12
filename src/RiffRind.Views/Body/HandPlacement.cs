using System.Numerics;
using RiffRind.Body;
using RiffRind.Render;

namespace RiffRind.Views.Body;

/// <summary>
/// A hand to draw: where it is, what its joints do, where its forearm fades out and how opaque its knuckles are.
/// <see cref="IndexAt"/>: where the index's tip has to be although no finger bends that way (none: default), its
/// joints then bulging toward <see cref="Pole"/> (<see cref="HandSolver.Reach"/>).
/// </summary>
internal readonly record struct HandPlacement(PalmFrame Frame, HandPosture Posture, Vector3 ArmEnd, float Knuckles, Vector3 IndexAt, Vector3 Pole)
{
    /// <summary>How opaque a ghost hand's palm is against its colour, and how much more solid a fingertip that holds
    /// something (a string, a key) is drawn.</summary>
    public const float PalmOpacity = 1.2f, GripOpacity = 1.9f;

    /// <summary>How firmly each fingertip (index to little finger) and the thumb's holds what it plays, 0 to 1: drawn
    /// solid (<see cref="GripOpacity"/>).</summary>
    public Vector4 Grips { get; init; }
    public float ThumbGrips { get; init; }

    /// <summary>Between two: a hand changing what it does (its joints turn from the one posture into the other).</summary>
    public static HandPlacement Lerp(in HandPlacement a, in HandPlacement b, float t) =>
        new(PalmFrame.Lerp(a.Frame, b.Frame, t), HandPosture.Lerp(a.Posture, b.Posture, t), Vector3.Lerp(a.ArmEnd, b.ArmEnd, t),
            float.Lerp(a.Knuckles, b.Knuckles, t), t >= 0.5f ? b.IndexAt : a.IndexAt, t >= 0.5f ? b.Pole : a.Pole)
        { Grips = Vector4.Lerp(a.Grips, b.Grips, t), ThumbGrips = float.Lerp(a.ThumbGrips, b.ThumbGrips, t) };

    /// <summary>Draws the placed <paramref name="hand"/> into <paramref name="body"/>; <paramref name="joints"/>
    /// (<see cref="HandAnatomy.Joints"/> of them) is left holding where its joints are.</summary>
    public void Emit(BodyBatch body, HandAnatomy hand, Span<Vector3> joints)
    {
        hand.Place(Frame, Posture, joints);
        if (IndexAt != default) HandSolver.Reach(joints[HandAnatomy.Knuckle(0)], IndexAt, Pole, hand.Bones(0), Frame.Scale, joints.Slice(HandAnatomy.Knuckle(0), 4));
        HandBody.Emit(body, hand, Frame, joints, HandAnatomy.ThumbToward(Frame, Posture.Thumb), new(PalmOpacity, Knuckles, 1, true, ArmEnd) { Grips = Grips * GripOpacity, ThumbGrips = ThumbGrips * GripOpacity });
    }
}
