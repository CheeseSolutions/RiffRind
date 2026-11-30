using Fretbuzz.Views.Guitar;
using System.Numerics;
using Fretbuzz.Views;

namespace Fretbuzz.Views.Tests;

public class HandRigTests
{
    private const float Scale = 0.03f;
    private static readonly Vector3 Knuckle = new(1, 0.5f, 2);

    [Theory]
    [InlineData(0.45f)]
    [InlineData(0.6f)]
    [InlineData(0.8f)]
    [InlineData(0.98f)]
    public void A_finger_reaches_its_tip_with_bones_of_their_own_length(float share)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        foreach (var bones in HandRig.Fingers)
        {
            var tip = Knuckle + Vector3.Normalize(new Vector3(0.2f, -0.3f, -1)) * (bones.Length * Scale * share);
            Assert.True(HandRig.Reach(Knuckle, tip, Vector3.UnitY, bones, Scale, joints));
            Assert.Equal(Knuckle, joints[0]);
            Assert.True(Vector3.Distance(tip, joints[3]) < 1e-3f, $"tip off by {Vector3.Distance(tip, joints[3])}");
            Assert.Equal(bones.Proximal * Scale, Vector3.Distance(joints[0], joints[1]), 4);
            Assert.Equal(bones.Middle * Scale, Vector3.Distance(joints[1], joints[2]), 4);
            Assert.Equal(bones.Distal * Scale, Vector3.Distance(joints[2], joints[3]), 4);
        }
    }

    [Fact]
    public void The_joints_bulge_toward_the_pole()
    {
        var bones = HandRig.Fingers[HandRig.Index];
        var tip = Knuckle - Vector3.UnitZ * (bones.Length * Scale * 0.7f);
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        HandRig.Reach(Knuckle, tip, Vector3.UnitY, bones, Scale, joints);
        Assert.True(joints[1].Y > Knuckle.Y + 0.01f);
        Assert.True(joints[2].Y > Knuckle.Y + 0.01f);
        Assert.Equal(Knuckle.X, joints[1].X, 4); // the finger stays in the plane of the knuckle, the tip and the pole
    }

    [Fact]
    public void A_tip_out_of_reach_gets_a_straight_finger_toward_it()
    {
        var bones = HandRig.Fingers[HandRig.Index];
        var tip = Knuckle - Vector3.UnitZ * (bones.Length * Scale * 2);
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        Assert.False(HandRig.Reach(Knuckle, tip, Vector3.UnitY, bones, Scale, joints));
        Assert.True(Vector3.Distance(joints[3], Knuckle - Vector3.UnitZ * (bones.Length * Scale)) < 2e-3f);
    }

    [Fact]
    public void A_tip_closer_than_a_curled_finger_gets_is_not_reached()
    {
        var bones = HandRig.Fingers[HandRig.Index];
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        Assert.False(HandRig.Reach(Knuckle, Knuckle - Vector3.UnitZ * 0.001f, Vector3.UnitY, bones, Scale, joints));
    }

    [Fact]
    public void A_curled_finger_keeps_its_bones()
    {
        var bones = HandRig.Fingers[HandRig.Pinky];
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        HandRig.Curl(Knuckle, Vector3.UnitY, -Vector3.UnitZ, bones, Scale, 0.5f, 1.2f, 0.9f, joints);
        Assert.Equal(bones.Proximal * Scale, Vector3.Distance(joints[0], joints[1]), 4);
        Assert.Equal(bones.Distal * Scale, Vector3.Distance(joints[2], joints[3]), 4);
        Assert.True(joints[3].Z < Knuckle.Z); // curled toward the palm
    }

    [Fact]
    public void A_hands_finger_never_bends_as_no_finger_can()
    {
        // Tips all around the knuckle, also where no finger gets: the joints stay within a real finger's.
        Vector3 forward = Vector3.UnitY, volar = -Vector3.UnitZ, across = Vector3.UnitX;
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        var random = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var bones = HandRig.Fingers[1 + i % 4];
            var tip = Knuckle + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * (bones.Length * Scale * 3);
            HandRig.Flex(Knuckle, forward, volar, across, tip, bones, Scale, joints);
            Vector3 b1 = Vector3.Normalize(joints[1] - joints[0]), b2 = Vector3.Normalize(joints[2] - joints[1]), b3 = Vector3.Normalize(joints[3] - joints[2]);
            // Sideways only at the knuckle, and little.
            var spread = MathF.Asin(Math.Clamp(Vector3.Dot(b1, across), -1, 1));
            Assert.InRange(MathF.Abs(spread), 0, bones.Spread + 1e-3f);
            // The knuckle: from a little back to a right angle forward, toward the palm.
            var flex = MathF.Atan2(Vector3.Dot(b1, volar), Vector3.Dot(b1, forward * MathF.Cos(spread) + across * MathF.Sin(spread)));
            Assert.InRange(flex, -HandRig.KnuckleExtend - 1e-3f, HandRig.KnuckleFlex + 1e-3f);
            // The outer joints bend toward the palm only, the end joint with the middle one.
            float middle = MathF.Acos(Math.Clamp(Vector3.Dot(b1, b2), -1, 1)), end = MathF.Acos(Math.Clamp(Vector3.Dot(b2, b3), -1, 1));
            Assert.InRange(middle, 0, HandRig.MaxBend + 1e-3f);
            Assert.Equal(middle * HandRig.EndShare, end, 2);
            var turn = Vector3.Cross(forward * MathF.Cos(spread) + across * MathF.Sin(spread), volar);
            Assert.True(Vector3.Dot(Vector3.Cross(b1, b2), turn) >= -1e-3f);
        }
    }

    [Fact]
    public void A_hands_finger_reaches_a_tip_in_front_of_its_palm()
    {
        Vector3 forward = Vector3.UnitY, volar = -Vector3.UnitZ, across = Vector3.UnitX;
        var bones = HandRig.Fingers[HandRig.Index];
        var tip = Knuckle + (forward * 0.5f + volar * 0.4f + across * 0.1f) * (bones.Length * Scale);
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        Assert.True(HandRig.Flex(Knuckle, forward, volar, across, tip, bones, Scale, joints));
    }

    [Fact]
    public void A_thumb_opposes_from_the_palm_with_two_short_bones()
    {
        var bones = HandRig.Fingers[HandRig.Thumb];
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints];
        var root = new Vector3(1, 2, 3);
        var home = root + new Vector3(-0.4f, 1, 0.1f);
        foreach (var tip in new[] { root + new Vector3(-0.3f, 1, 0.4f) * (90 * Scale), root + new Vector3(-2, 0.2f, 1), root + new Vector3(-0.2f, 0.5f, 0.1f) * (40 * Scale) })
        {
            var reached = HandRig.Oppose(root, home, tip, Vector3.UnitZ, bones, Scale, joints);
            // Its bones keep their lengths, whatever is asked of it.
            Assert.Equal(bones.Proximal * Scale, Vector3.Distance(joints[0], joints[1]), 4);
            Assert.Equal(bones.Middle * Scale, Vector3.Distance(joints[1], joints[2]), 4);
            Assert.Equal(bones.Distal * Scale, Vector3.Distance(joints[2], joints[3]), 3);
            // The bone in the palm stays near where it rests; the free joint bends only so far.
            var swing = MathF.Acos(Vector3.Dot(Vector3.Normalize(joints[1] - root), Vector3.Normalize(home - root)));
            Assert.InRange(swing, 0, 1.0f);
            var bend = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(joints[2] - joints[1]), Vector3.Normalize(joints[3] - joints[2])), -1, 1));
            Assert.InRange(bend, 0, HandRig.ThumbBend + 0.02f);
            if (reached) Assert.Equal(0, Vector3.Distance(joints[3], tip), 3);
        }
    }
}
