using System.Numerics;
using RiffRind.Body;

namespace RiffRind.Body.Tests;

public sealed class HandSolverTests
{
    private static readonly HandAnatomy Hand = HandAnatomy.Medium;
    private static readonly PalmFrame Right = new(Vector3.Zero, Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ, 1);
    private static readonly PalmFrame Left = Right with { Across = Vector3.UnitX };

    private static void InRange(int f, in FingerAngles a, float back = HandAnatomy.EndBack)
    {
        Assert.InRange(a.Knuckle, -HandAnatomy.KnuckleBack - 1e-3f, HandAnatomy.KnuckleBend + 1e-3f);
        Assert.InRange(a.Middle, -1e-3f, HandAnatomy.MiddleBend + 1e-3f);
        Assert.InRange(a.End, -back - 1e-3f, HandAnatomy.EndBend + 1e-3f);
        Assert.InRange(MathF.Abs(a.Spread), 0, Hand.Bones(f).Spread + 1e-3f);
    }

    [Fact]
    public void Bones_keep_their_lengths_in_any_posture()
    {
        var random = new Random(4);
        Span<Vector3> joints = stackalloc Vector3[HandAnatomy.Joints];
        for (var n = 0; n < 200; n++)
        {
            var posture = HandAnatomy.Rest;
            for (var f = 0; f < 4; f++)
                posture[f] = new() { Spread = random.NextSingle() * 0.4f - 0.2f, Knuckle = random.NextSingle() * 1.6f, Middle = random.NextSingle() * 1.9f, End = random.NextSingle() * 1.5f };
            posture.Thumb = new() { Radial = random.NextSingle(), Palmar = random.NextSingle() * 0.8f, Knuckle = random.NextSingle(), End = random.NextSingle() };
            posture.Cup = random.NextSingle();
            Hand.Place(Right, posture, joints);
            for (var f = 0; f < 4; f++)
            {
                ref readonly var bones = ref Hand.Bones(f);
                var at = HandAnatomy.Knuckle(f);
                Assert.Equal(bones.Proximal, Vector3.Distance(joints[at], joints[at + 1]), 2);
                Assert.Equal(bones.Middle, Vector3.Distance(joints[at + 1], joints[at + 2]), 2);
                Assert.Equal(bones.Distal, Vector3.Distance(joints[at + 2], joints[at + 3]), 2);
            }
            ref readonly var thumb = ref Hand[HandAnatomy.Thumb];
            Assert.Equal(thumb.Metacarpal, Vector3.Distance(joints[HandAnatomy.ThumbBase], joints[HandAnatomy.ThumbKnuckle]), 2);
            Assert.Equal(thumb.Proximal, Vector3.Distance(joints[HandAnatomy.ThumbKnuckle], joints[HandAnatomy.ThumbEnd]), 2);
            Assert.Equal(thumb.Distal, Vector3.Distance(joints[HandAnatomy.ThumbEnd], joints[HandAnatomy.ThumbTip]), 2);
        }
    }

    [Fact]
    public void A_left_hand_is_the_right_hands_mirror_image()
    {
        Span<Vector3> right = stackalloc Vector3[HandAnatomy.Joints], left = stackalloc Vector3[HandAnatomy.Joints];
        var posture = HandAnatomy.Rest;
        posture.Index.Spread = -0.2f;
        Hand.Place(Right, posture, right);
        Hand.Place(Left, posture, left);
        for (var j = 0; j < HandAnatomy.Joints; j++)
            Assert.True(Vector3.Distance(right[j] with { X = -right[j].X }, left[j]) < 1e-3f);
    }

    [Fact]
    public void A_finger_touches_what_it_can_reach_with_every_joint_in_its_range()
    {
        var random = new Random(7);
        Span<Vector3> joints = stackalloc Vector3[4];
        int reached = 0, missed = 0;
        for (var n = 0; n < 4000; n++)
        {
            var f = n % 4;
            var axes = Hand.Axes(Right, f, HandAnatomy.RestCup);
            var tip = axes.Knuckle + new Vector3(random.NextSingle() * 80 - 40, random.NextSingle() * 110 - 15, random.NextSingle() * 90 - 15);
            var press = n % 3 == 0 ? 0 : random.NextSingle();
            var flat = n % 5 == 0 ? random.NextSingle() : 0;
            var approach = Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle()));
            var ok = HandSolver.Touch(Hand, f, axes, 1, tip, out var angles, approach, press, flat);
            // Whatever was asked, the finger drawn is one a hand has.
            InRange(f, angles, HandAnatomy.EndFlat);
            Assert.True(MathF.Abs(angles.Spread) <= Hand.SpreadAt(f, angles.Knuckle) + 0.02f || !ok);
            HandAnatomy.Bend(axes, Hand.Bones(f), 1, angles, joints);
            if (ok)
            {
                reached++;
                Assert.True(Vector3.Distance(joints[3], tip) < 0.03f * Hand.Bones(f).Length, $"finger {f} at {tip}: {Vector3.Distance(joints[3], tip)}");
            }
            else
            {
                missed++;
            }
        }
        Assert.True(reached > 150 && missed > 150, $"{reached} reached, {missed} missed");
    }

    [Fact]
    public void An_unloaded_fingertips_end_joint_bends_with_the_middle_one_and_a_pressing_one_arches()
    {
        var axes = Hand.Axes(Right, 0, HandAnatomy.RestCup);
        var tip = axes.Knuckle + new Vector3(0, 55, 35);
        Assert.True(HandSolver.Touch(Hand, 0, axes, 1, tip, out var free));
        Assert.Equal(free.Middle * HandAnatomy.EndShare, free.End, 4);
        // Pressing straight down (toward the palm's side), the last bone turns toward that.
        Assert.True(HandSolver.Touch(Hand, 0, axes, 1, tip, out var pressing, Right.Volar, 1));
        float before = free.Knuckle + free.Middle + free.End, after = pressing.Knuckle + pressing.Middle + pressing.End;
        Assert.True(MathF.Abs(after - MathF.PI / 2) < MathF.Abs(before - MathF.PI / 2));
        // Half pressing is between the two.
        Assert.True(HandSolver.Touch(Hand, 0, axes, 1, tip, out var half, Right.Volar, 0.5f));
        Assert.InRange(half.End, MathF.Min(free.End, pressing.End) - 1e-3f, MathF.Max(free.End, pressing.End) + 1e-3f);
    }

    [Fact]
    public void A_lifted_finger_keeps_its_shape_and_opens_only_at_the_knuckle()
    {
        Span<Vector3> joints = stackalloc Vector3[4];
        for (var f = 0; f < 4; f++)
        {
            var axes = Hand.Axes(Right, f, HandAnatomy.RestCup);
            var down = new FingerAngles { Knuckle = 0.5f, Middle = 1.2f, End = 0.3f };
            HandAnatomy.Bend(axes, Hand.Bones(f), 1, down, joints);
            var tip = joints[3];
            // Lifted 8 mm off what it touches (the palm's side: toward where it came down from).
            var by = Vector3.Normalize(joints[2] - tip) * 8;
            var up = HandSolver.Lift(Hand, f, axes, 1, down, by);
            Assert.Equal(down.Middle, up.Middle);
            Assert.Equal(down.End, up.End);
            Assert.Equal(down.Spread, up.Spread);
            Assert.NotEqual(down.Knuckle, up.Knuckle);
            InRange(f, up);
            HandAnatomy.Bend(axes, Hand.Bones(f), 1, up, joints);
            Assert.InRange(Vector3.Dot(joints[3] - tip, by / 8), 6f, 9f);
            // Not lifted: as it was.
            Assert.Equal(down.Knuckle, HandSolver.Lift(Hand, f, axes, 1, down, default).Knuckle);
        }
    }

    [Fact]
    public void A_pressing_finger_keeps_its_shape_as_its_place_goes_out_of_reach()
    {
        // The place moves sideways until the knuckle can't follow: the tip isn't met any more, but no joint jumps for
        // that (the finger would flip between two shapes as the palm comes nearer; given up, the arch alone is 0.6).
        var axes = Hand.Axes(Right, 0, HandAnatomy.RestCup);
        var from = axes.Knuckle + new Vector3(0, 55, 35);
        var (met, missed) = (false, false);
        FingerAngles last = default;
        for (var i = 0; i <= 80; i++)
        {
            var reached = HandSolver.Touch(Hand, 0, axes, 1, from + Right.Across * (i * 0.5f), out var now, Right.Volar, 1);
            (met, missed) = (met | reached, missed | !reached);
            if (i > 0)
            {
                Assert.InRange(now.End - last.End, -0.2f, 0.2f);
                Assert.InRange(now.Middle - last.Middle, -0.2f, 0.2f);
                Assert.InRange(now.Knuckle - last.Knuckle, -0.2f, 0.2f);
            }
            last = now;
        }
        Assert.True(met && missed);
    }

    [Fact]
    public void A_finger_moves_smoothly_as_its_tip_does()
    {
        // No jump in any joint for a small move of the tip, pressing or not: nothing switches.
        foreach (var press in new[] { 0f, 0.5f, 1f })
        {
            for (var f = 0; f < 4; f++)
            {
                var axes = Hand.Axes(Right, f, HandAnatomy.RestCup);
                FingerAngles last = default;
                for (var k = 0; k <= 400; k++)
                {
                    var u = k / 400f;
                    var tip = axes.Knuckle + new Vector3(10 * MathF.Sin(u * 5), 35 + 25 * u, 20 + 25 * MathF.Sin(u * 9));
                    if (!HandSolver.Touch(Hand, f, axes, 1, tip, out var angles, Right.Volar, press)) { last = default; continue; }
                    if (k > 0 && (last.Knuckle != 0 || last.Middle != 0))
                    {
                        Assert.True(MathF.Abs(angles.Knuckle - last.Knuckle) < 0.12f, $"finger {f} press {press} step {k}: knuckle {last.Knuckle} -> {angles.Knuckle}");
                        Assert.True(MathF.Abs(angles.Middle - last.Middle) < 0.12f, $"finger {f} press {press} step {k}: middle {last.Middle} -> {angles.Middle}");
                        Assert.True(MathF.Abs(angles.End - last.End) < 0.15f, $"finger {f} press {press} step {k}: end {last.End} -> {angles.End}");
                    }
                    last = angles;
                }
            }
        }
    }

    [Fact]
    public void A_free_finger_goes_along_with_its_neighbours()
    {
        var posture = HandAnatomy.Rest;
        ReadOnlySpan<float> none = [0, 0, 0, 0], middle = [0, 1, 0, 0];
        // Nobody busy: a relaxed hand.
        Assert.Equal(HandAnatomy.Rest.Ring.Knuckle, HandSolver.Follow(posture, 2, none).Knuckle, 4);
        // The middle finger curls: the ring finger comes along, more than the index, and less than the middle one itself.
        posture.Middle = new() { Knuckle = 1.4f, Middle = 1.6f, End = 1.0f };
        FingerAngles ring = HandSolver.Follow(posture, 2, middle), index = HandSolver.Follow(posture, 0, middle);
        Assert.True(ring.Knuckle > HandAnatomy.Rest.Ring.Knuckle + 0.2f);
        Assert.True(ring.Knuckle - HandAnatomy.Rest.Ring.Knuckle > index.Knuckle - HandAnatomy.Rest.Index.Knuckle);
        Assert.True(ring.Knuckle < posture.Middle.Knuckle);
        // And it never leaves its neighbour's knuckle further behind than knuckles go apart.
        posture.Middle = new() { Knuckle = -0.3f };
        Assert.True(MathF.Abs(HandSolver.Follow(posture, 2, middle).Knuckle - posture.Middle.Knuckle) <= HandAnatomy.KnuckleApart[1] + 1e-3f);
        for (var f = 0; f < 4; f++) InRange(f, HandSolver.Follow(posture, f, middle));
        // A neighbour only half busy pulls half as hard: nothing switches.
        posture.Middle = new() { Knuckle = 1.4f, Middle = 1.6f, End = 1.0f };
        ReadOnlySpan<float> half = [0, 0.5f, 0, 0];
        var between = HandSolver.Follow(posture, 2, half).Knuckle;
        Assert.InRange(between, HandAnatomy.Rest.Ring.Knuckle, ring.Knuckle);
    }

    [Fact]
    public void A_thumb_opposes_what_it_can_reach_within_its_ranges()
    {
        Span<Vector3> joints = stackalloc Vector3[4];
        // The index's side of the palm, in front of it: a pinch.
        foreach (var frame in new[] { Right, Left })
        {
            var at = frame.At(new Vector3(-30, 100, 45));
            Assert.True(HandSolver.Oppose(Hand, frame, at, out var angles));
            Hand.PlaceThumb(frame, angles, joints);
            Assert.True(Vector3.Distance(joints[3], at) < 4);
            Assert.InRange(angles.Radial, HandAnatomy.ThumbRadialMin, HandAnatomy.ThumbRadialMax);
            Assert.InRange(angles.Palmar, 0, HandAnatomy.ThumbPalmarMax);
            Assert.InRange(angles.Knuckle, HandAnatomy.ThumbKnuckleMin, HandAnatomy.ThumbKnuckleMax);
            Assert.InRange(angles.End, HandAnatomy.ThumbEndMin, HandAnatomy.ThumbEndMax);
        }
        // Behind the hand: no thumb goes there. It gets as near as it can, still a thumb.
        Assert.False(HandSolver.Oppose(Hand, Right, Right.At(new Vector3(40, 60, -80)), out var far));
        Assert.InRange(far.Palmar, 0, HandAnatomy.ThumbPalmarMax);
        // Nearly the same question, nearly the same answer.
        HandSolver.Oppose(Hand, Right, Right.At(new Vector3(-30, 100, 45)), out var one);
        HandSolver.Oppose(Hand, Right, Right.At(new Vector3(-30.5f, 100, 45)), out var other);
        Assert.True(MathF.Abs(one.Radial - other.Radial) < 0.03f && MathF.Abs(one.Knuckle - other.Knuckle) < 0.03f);
    }

    [Fact]
    public void A_larger_hand_is_larger_in_every_measure()
    {
        var large = new HandAnatomy(1.07f);
        Assert.Equal(Hand.Bones(1).Length * 1.07f, large.Bones(1).Length, 3);
        Assert.Equal(Hand.KnuckleAt(3).X * 1.07f, large.KnuckleAt(3).X, 3);
        Assert.Equal(Hand.PalmLength * 1.07f, large.PalmLength, 3);
    }

    /// <summary>Where a rod lies in finger <paramref name="f"/>'s crook: against the pad of its first bone, a
    /// centimetre before the middle joint, with the finger curled as a loose fist's.</summary>
    private static Vector3 Crook(in FingerAxes axes, int f, float radius)
    {
        Span<Vector3> joints = stackalloc Vector3[4];
        HandAnatomy.Bend(axes, Hand.Bones(f), 1, new() { Knuckle = 1.0f, Middle = 1.3f, End = 0.9f }, joints);
        var bone = Vector3.Normalize(joints[1] - joints[0]);
        var (along, toward) = HandAnatomy.Plane(axes, 0);
        var pad = Vector3.Normalize(toward - Vector3.Dot(toward, bone) * bone);
        return joints[1] - bone * 10 + pad * (Hand.Bones(f).AtMiddle + radius);
    }

    [Theory]
    [InlineData(2.4f)]
    [InlineData(3f)]
    public void A_finger_closes_round_a_rod_in_its_crook(float radius)
    {
        var random = new Random(7);
        foreach (var frame in new[] { Right, Left })
        {
            for (var f = 0; f < 4; f++)
            {
                var axes = Hand.Axes(frame, f, HandAnatomy.RestCup);
                var (along, toward) = HandAnatomy.Plane(axes, 0);
                var normal = Vector3.Cross(along, toward);
                for (var n = 0; n < 60; n++)
                {
                    // The rod across the finger, or up to 50 degrees aslant, in the crook or up to 6 mm from it.
                    var slant = n == 0 ? 0 : (random.NextSingle() - 0.5f) * 1.75f;
                    var tilt = n == 0 ? Vector3.Zero : (along * (random.NextSingle() - 0.5f) + toward * (random.NextSingle() - 0.5f));
                    var direction = Vector3.Normalize(normal * MathF.Cos(slant) + (tilt.LengthSquared() > 0 ? Vector3.Normalize(tilt) : along) * MathF.Sin(slant));
                    var on = Crook(axes, f, radius) + (n == 0 ? Vector3.Zero : (along * (random.NextSingle() - 0.5f) + toward * (random.NextSingle() - 0.5f)) * 12);
                    var angles = HandSolver.Wrap(Hand, f, axes, 1, on, direction, radius, 0, out var gap);
                    InRange(f, angles, back: 0);
                    Assert.True(gap > -0.6f, $"finger {f} is {-gap} mm in the rod ({n})");
                    Assert.True(gap < 0.6f, $"finger {f} is {gap} mm off the rod ({n})");
                }
            }
        }
    }

    [Fact]
    public void A_finger_stays_open_for_a_rod_it_cannot_hold()
    {
        for (var f = 0; f < 4; f++)
        {
            var axes = Hand.Axes(Right, f, HandAnatomy.RestCup);
            var (along, toward) = HandAnatomy.Plane(axes, 0);
            var normal = Vector3.Cross(along, toward);
            // Out of reach ahead; behind the hand's back.
            var ahead = HandSolver.Wrap(Hand, f, axes, 1, axes.Knuckle + along * 150 + toward * 20, normal, 2.4f, 0, out var far);
            InRange(f, ahead, back: 0);
            Assert.True(far > 30, $"{far}");
            var behind = HandSolver.Wrap(Hand, f, axes, 1, axes.Knuckle + along * 30 - toward * 40, normal, 2.4f, 0, out var back);
            InRange(f, behind, back: 0);
            Assert.True(back > 10, $"{back}");
            Assert.True(behind.Knuckle <= 0, $"{behind.Knuckle}");
        }
    }
}

public sealed class LeastSquaresTests
{
    /// <summary>A point as near as it gets to three circles' edges while staying right of a wall: hinges and all.</summary>
    private struct Circles : IResiduals
    {
        public void Evaluate(scoped ReadOnlySpan<float> x, scoped Span<float> r)
        {
            r[0] = MathF.Sqrt(x[0] * x[0] + x[1] * x[1]) - 5;                           // on the circle about (0, 0)
            r[1] = MathF.Sqrt((x[0] - 6) * (x[0] - 6) + x[1] * x[1]) - 5;               // and on the one about (6, 0)
            r[2] = 3 * MathF.Max(0, -x[1]);                                             // above the floor
            r[3] = 0.01f * x[0];                                                        // nowhere in particular otherwise
        }
    }

    [Fact]
    public void It_finds_what_satisfies_every_term()
    {
        var problem = new Circles();
        Span<float> x = [1, 1];
        var left = LeastSquares.Minimize(ref problem, x, 4, 40);
        Assert.True(left < 1e-2f, $"{left}");
        Assert.Equal(3, x[0], 1);
        Assert.Equal(4, x[1], 1);
    }

    [Fact]
    public void From_nearby_a_few_steps_get_to_the_same_place()
    {
        var problem = new Circles();
        Span<float> far = [1, 1], near = [2.8f, 3.7f];
        LeastSquares.Minimize(ref problem, far, 4, 40);
        LeastSquares.Minimize(ref problem, near, 4, 6);
        Assert.Equal(far[0], near[0], 1);
        Assert.Equal(far[1], near[1], 1);
    }

    [Fact]
    public void What_is_already_right_stays()
    {
        var problem = new Circles();
        Span<float> x = [3, 4];
        LeastSquares.Minimize(ref problem, x, 4, 10);
        Assert.Equal(3, x[0], 1);
        Assert.Equal(4, x[1], 1);
    }
}
