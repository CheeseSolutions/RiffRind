using System.Numerics;
using RiffRind.Body;
using RiffRind.Render;

namespace RiffRind.Views.Body;

/// <summary>How a hand is drawn: how opaque its palm, its knuckles and its fingertips are (times the body's own
/// faintness), whether its fingers show nails, and where its forearm fades out.</summary>
internal readonly record struct HandLook(float Palm, float Knuckles, float Tips, bool Nails, Vector3 ArmEnd)
{
    /// <summary>How many times as wide as deep the digits are drawn (a body stretched across them afterwards
    /// (<see cref="BodyBatch.Stretch"/>) asks for less, or its fingers come out as paddles).</summary>
    public float Broader { get; init; } = HandAnatomy.Broader;

    /// <summary>How much more opaque the last bone of the index to the little finger (X to W) and of the thumb is: a
    /// fingertip that holds something hides what is behind it.</summary>
    public Vector4 Grips { get; init; }
    public float ThumbGrips { get; init; }
}

/// <summary>
/// A hand's skin over its joints (<see cref="HandAnatomy.Place"/>), as parts of a <see cref="BodyBatch"/>: every hand
/// the views draw is made here, whatever it is doing. Fingers are three bones each, broader than deep, thicker at the
/// joints, tapering to a round tip with a nail on its back; each finger is its own group, so two fingers side by side
/// stay two. The palm is a slab from the wrist to the knuckles with the ball of the thumb and the heel of the hand on
/// it, webs between the fingers and from the thumb to the index; the forearm is broader than deep and fades out.
/// </summary>
internal static class HandBody
{
    /// <summary>The body's groups: the palm (the trunk), the fingers from the index, the thumb.</summary>
    private const int PalmGroup = 0, FirstFinger = 1, ThumbGroup = 5;
    /// <summary>How much thinner a finger's bones are between their joints, and how far up the first bone the web
    /// between two fingers reaches.</summary>
    private const float Waist = 0.1f, WebReach = 0.32f;

    /// <summary>
    /// Adds the hand at <paramref name="joints"/> to <paramref name="body"/>. <paramref name="thumbToward"/>: the side
    /// the thumb's pad is on (<see cref="HandAnatomy.ThumbToward"/>).
    /// </summary>
    public static void Emit(BodyBatch body, HandAnatomy hand, in PalmFrame frame, ReadOnlySpan<Vector3> joints, Vector3 thumbToward, in HandLook look)
    {
        var scale = frame.Scale;
        var palm = frame;
        Vector3 Local(float across, float forward, float volar) => palm.At(new Vector3(across, forward, volar) * hand.Size);

        // The palm: a slab from the wrist's two sides to the knuckles (set back a little: the knuckles' heads stand
        // out of it), in four pieces that follow the knuckles' arc.
        var half = hand.PalmHalf * scale;
        var wrist = hand.WristHalf;
        Vector3 radial = Local(-wrist.X * 0.84f, 12, 1), ulnar = Local(wrist.X * 0.84f, 12, 1);
        Span<Vector3> heads = stackalloc Vector3[4];
        for (var f = 0; f < 4; f++)
        {
            var knuckle = joints[HandAnatomy.Knuckle(f)];
            heads[f] = knuckle + (Vector3.Normalize(joints[HandAnatomy.Finger(f)] - knuckle) * 4 + frame.Volar * 1.5f) * (hand.Size * scale);
        }
        body.AddSlab(radial, heads[0], heads[1], half, look.Palm, PalmGroup);
        body.AddSlab(radial, heads[1], ulnar, half, look.Palm, PalmGroup);
        body.AddSlab(ulnar, heads[1], heads[2], half, look.Palm, PalmGroup);
        body.AddSlab(ulnar, heads[2], heads[3], half * 0.92f, look.Palm, PalmGroup);
        // The heel of the hand, on the little finger's side.
        body.Add(Local(wrist.X * 0.62f, 14, 5), half * 1.25f, Vector3.Lerp(ulnar, heads[3], 0.72f) + frame.Volar * (2 * hand.Size * scale), half * 0.95f, look.Palm, look.Palm, group: PalmGroup);

        // The fingers.
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref hand.Bones(f);
            var at = joints.Slice(HandAnatomy.Knuckle(f), 4);
            // (Most of the way to the fingertips' faintness by the middle joint: one sees through the fingers.)
            float middle = float.Lerp(look.Knuckles, look.Tips, 0.65f), end = float.Lerp(look.Knuckles, look.Tips, 0.92f);
            var group = FirstFinger + f;
            body.Add(at[0], bones.AtKnuckle * scale, at[1], bones.AtMiddle * scale, look.Knuckles, middle, creaseA: true, creaseB: true,
                group: group, side: Side(frame.Across, at[0], at[1]), broad: look.Broader, waist: Waist);
            body.Add(at[1], bones.AtMiddle * scale, at[2], bones.AtEnd * scale, middle, end, creaseA: true, creaseB: true,
                group: group, side: Side(frame.Across, at[1], at[2]), broad: look.Broader, waist: Waist * 0.8f);
            var grips = f == 0 ? look.Grips.X : f == 1 ? look.Grips.Y : f == 2 ? look.Grips.Z : look.Grips.W;
            body.Add(at[2], bones.AtEnd * scale, at[3], bones.AtTip * scale, end + grips, look.Tips + grips, creaseA: true,
                nail: look.Nails ? Side(-frame.Volar, at[2], at[3]) : default, group: group, side: Side(frame.Across, at[2], at[3]), broad: look.Broader);
        }
        // The webs between them: skin from between two knuckles a little way up the fingers.
        for (var f = 0; f < 3; f++)
        {
            Vector3 a = joints[HandAnatomy.Knuckle(f)], b = joints[HandAnatomy.Knuckle(f + 1)];
            var up = (Vector3.Lerp(a, joints[HandAnatomy.Knuckle(f) + 1], WebReach) + Vector3.Lerp(b, joints[HandAnatomy.Knuckle(f + 1) + 1], WebReach)) / 2;
            body.Add((a + b) / 2, half * 0.8f, up, half * 0.5f, look.Palm, look.Knuckles, group: PalmGroup);
        }

        // The thumb: the ball of the thumb on the palm, the web to the index's side, then its two bones.
        ref readonly var thumb = ref hand[HandAnatomy.Thumb];
        var t = joints.Slice(HandAnatomy.ThumbBase, 4);
        // (A mound, broad toward the middle of the palm.)
        body.Add(t[0], half * 1.3f, t[1], thumb.AtKnuckle * 1.1f * scale, look.Palm, look.Palm, group: PalmGroup,
            side: Side(Local(-6, 60, 0) - t[0], t[0], t[1]), broad: 1.5f);
        body.AddSlab(t[0], Vector3.Lerp(t[1], t[2], 0.3f), heads[0], half * 0.6f, look.Palm, PalmGroup);
        var back = -thumbToward;
        body.Add(t[1], thumb.AtKnuckle * scale, t[2], thumb.AtMiddle * scale, look.Palm, float.Lerp(look.Knuckles, look.Tips, 0.65f), creaseB: true,
            group: ThumbGroup, side: Side(Vector3.Cross(back, t[2] - t[1]), t[1], t[2]), broad: look.Broader, waist: Waist);
        body.Add(t[2], thumb.AtEnd * scale, t[3], thumb.AtTip * scale, look.Tips + look.ThumbGrips, look.Tips + look.ThumbGrips, creaseA: true,
            nail: look.Nails ? Side(back, t[2], t[3]) : default, group: ThumbGroup, side: Side(Vector3.Cross(back, t[3] - t[2]), t[2], t[3]), broad: look.Broader * 1.05f);

        // The forearm, broader than deep, fading out.
        var arm = look.ArmEnd - frame.Wrist;
        if (arm.LengthSquared() > 1e-8f)
        {
            body.Add(frame.Wrist, wrist.Y * 0.94f * scale, look.ArmEnd, wrist.Y * 1.15f * scale, look.Palm, 0, group: PalmGroup,
                side: Side(frame.Across, frame.Wrist, look.ArmEnd), broad: wrist.X / wrist.Y);
        }
    }

    /// <summary><paramref name="toward"/> squared to the bone from <paramref name="a"/> to <paramref name="b"/> (none
    /// if it runs along it).</summary>
    private static Vector3 Side(Vector3 toward, Vector3 a, Vector3 b)
    {
        var bone = b - a;
        if (bone.LengthSquared() < 1e-10f) return default;
        bone = Vector3.Normalize(bone);
        var side = toward - Vector3.Dot(toward, bone) * bone;
        return side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : default;
    }
}
