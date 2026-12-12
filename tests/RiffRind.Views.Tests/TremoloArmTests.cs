using System.Numerics;
using RiffRind.Views.Guitar;
using Xunit;

namespace RiffRind.Views.Tests;

public class TremoloArmTests
{
    private static readonly Vector3 ToNeck = -Vector3.UnitX, ToBass = Vector3.UnitY, Out = Vector3.UnitZ;

    private static Vector3[] Arm(TremoloArmShape shape, float turn = 0, float pitch = 0)
    {
        var points = new Vector3[TremoloArm.Points];
        TremoloArm.Build(shape, Vector3.Zero, ToNeck, ToBass, Out, turn, pitch, 1, points);
        return points;
    }

    public static TheoryData<string> Shapes => new(TremoloArmShape.All.Select(s => s.Id));

    [Theory, MemberData(nameof(Shapes))]
    public void The_arm_is_as_long_as_its_shape_says(string id)
    {
        var shape = TremoloArmShape.All.Single(s => s.Id == id);
        var arm = Arm(shape);
        // The riser stands out of the body, the leg and the held stretch have their lengths, the bend its angle.
        Assert.Equal(0, arm[1].X, 3);
        Assert.Equal(0, arm[1].Y, 3);
        var corner = Out * shape.Riser;
        Assert.Equal(shape.Leg, Vector3.Distance(corner, arm[TremoloArm.Hold]), 2);
        Assert.Equal(shape.Hold, Vector3.Distance(arm[TremoloArm.Hold], arm[^1]), 2);
        var leg = Vector3.Normalize(arm[TremoloArm.Hold] - corner);
        // (The bend: how far the rod turns from going straight on out of the body.)
        Assert.Equal(shape.Bend, MathF.Acos(Vector3.Dot(leg, Out)) * 180 / MathF.PI, 1);
        // It runs to the neck, off the body all the way.
        Assert.True(Vector3.Dot(arm[^1], ToNeck) > shape.Leg);
        Assert.All(arm.Skip(1), p => Assert.True(p.Z > 0));
    }

    [Fact]
    public void Turning_swings_the_arm_about_its_riser()
    {
        Vector3[] rest = Arm(TremoloArmShape.Strat), turned = Arm(TremoloArmShape.Strat, turn: 0.5f);
        Assert.Equal(rest[1], turned[1]);
        for (var k = 0; k < TremoloArm.Points; k++)
        {
            // As far from the riser and as far off the body as before, only elsewhere.
            Assert.Equal(rest[k].Z, turned[k].Z, 3);
            Assert.Equal(new Vector2(rest[k].X, rest[k].Y).Length(), new Vector2(turned[k].X, turned[k].Y).Length(), 3);
        }
        Assert.True(Vector3.Dot(turned[^1], ToBass) > 50);
    }

    [Fact]
    public void A_dive_pushes_the_arm_in_toward_the_body()
    {
        Vector3[] rest = Arm(TremoloArmShape.Strat), dived = Arm(TremoloArmShape.Strat, pitch: TremoloArm.FullPitch);
        Assert.True(dived[^1].Z < rest[^1].Z - 4);
        Assert.True(dived[^1].Z > 0);
        // The whole arm goes with the bridge: it keeps its shape.
        for (var k = 0; k + 1 < TremoloArm.Points; k++)
            Assert.Equal(Vector3.Distance(rest[k], rest[k + 1]), Vector3.Distance(dived[k], dived[k + 1]), 3);
        Vector3[] raised = Arm(TremoloArmShape.Strat, pitch: -TremoloArm.FullPitch);
        Assert.True(raised[^1].Z > rest[^1].Z + 4);
    }

    [Fact]
    public void Two_stretches_are_as_far_apart_as_their_nearest_points()
    {
        Assert.Equal(3, TremoloArm.Apart(new(0, 0, 0), new(10, 0, 0), new(5, -5, 3), new(5, 5, 3)), 4);
        Assert.Equal(5, TremoloArm.Apart(new(0, 0, 0), new(10, 0, 0), new(15, 0, 0), new(20, 0, 0)), 4);
        Assert.Equal(0, TremoloArm.Apart(new(0, 0, 0), new(10, 0, 0), new(5, -5, 0), new(5, 5, 0)), 4);
    }
}
