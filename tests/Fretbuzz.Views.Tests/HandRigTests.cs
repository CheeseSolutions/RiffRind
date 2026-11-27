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
}
