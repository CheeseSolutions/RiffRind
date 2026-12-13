using System.Numerics;

namespace RiffRind.Body;

/// <summary>
/// What a digit can be asked to do, each answered in joint angles a hand can take (<see cref="HandAnatomy"/>'s
/// ranges): put its tip somewhere (<see cref="Touch"/>), close round a rod (<see cref="Wrap"/>), go along with its neighbours (<see cref="Follow"/>), or, a
/// thumb, put its tip against something (<see cref="Oppose"/>). Pure geometry; nothing here knows an instrument.
/// </summary>
public static class HandSolver
{
    /// <summary>
    /// A finger closed round a rod (a point <paramref name="on"/> its axis, the axis' <paramref name="direction"/>,
    /// its <paramref name="radius"/>), as a hand holds a bar: each bone in turn, from the knuckle, is bent from open
    /// until its pad's side lies against the rod (a bone the rod lies beyond points past it at that distance, so
    /// that the next one can close on it), as far as its joint turns. A rod at the finger's back, or out of its
    /// reach, leaves the finger as near as its joints get it.
    /// <paramref name="gap"/>: how far the nearest bone's surface is from the rod's (0: it holds it; negative: it
    /// is in it).
    /// </summary>
    public static FingerAngles Wrap(HandAnatomy hand, int f, in FingerAxes axes, float scale, Vector3 on, Vector3 direction, float radius,
        float spread, out float gap)
    {
        ref readonly var bones = ref hand.Bones(f);
        direction = Vector3.Normalize(direction);
        Span<float> lengths = [bones.Proximal * scale, bones.Middle * scale, bones.Distal * scale];
        Span<float> depths = [bones.AtKnuckle * scale, bones.AtMiddle * scale, bones.AtEnd * scale, bones.AtTip * scale];
        ReadOnlySpan<float> least = [-HandAnatomy.KnuckleBack, 0, 0], most = [HandAnatomy.KnuckleBend, HandAnatomy.MiddleBend, HandAnatomy.EndBend];
        Span<Vector3> joints = stackalloc Vector3[4];
        Span<float> turns = stackalloc float[3];
        var axesCopy = axes;
        // How far bone j's pad is from the rod with its joint turned by `turn` (the bones before it as found): along
        // the bone and, but for the last, on past its end.
        float Clear(Span<float> turns, Span<Vector3> joints, Span<float> lengths, Span<float> depths, in DigitBones bones, int j, float turn)
        {
            turns[j] = turn;
            for (var k = j + 1; k < 3; k++) turns[k] = 0;
            HandAnatomy.Bend(axesCopy, bones, scale, new() { Spread = spread, Knuckle = turns[0], Middle = turns[1], End = turns[2] }, joints);
            var past = j < 2 ? WrapPast : 1;
            var far = FromLine(joints[j], joints[j] + (joints[j + 1] - joints[j]) * past, on, direction, out var share);
            return far - radius - float.Lerp(depths[j], depths[j + 1], MathF.Min(share * past, 1));
        }
        for (var j = 0; j < 3; j++)
        {
            // From open: the first turn at which the bone meets the rod, else the turn that brings it nearest.
            float before = least[j], clearBefore = Clear(turns, joints, lengths, depths, bones, j, before), best = before, bestClear = clearBefore;
            var found = clearBefore <= 0;
            for (var step = 1; step <= WrapSteps && !found; step++)
            {
                var turn = float.Lerp(least[j], most[j], step / (float)WrapSteps);
                var clear = Clear(turns, joints, lengths, depths, bones, j, turn);
                if (clear <= 0)
                {
                    float lo = before, hi = turn;
                    for (var i = 0; i < 14; i++)
                    {
                        var mid = (lo + hi) / 2;
                        if (Clear(turns, joints, lengths, depths, bones, j, mid) > 0) lo = mid; else hi = mid;
                    }
                    (best, found) = (lo, true);
                }
                else if (clear < bestClear)
                {
                    (best, bestClear) = (turn, clear);
                }

                (before, clearBefore) = (turn, clear);
            }
            turns[j] = best;
        }
        var angles = new FingerAngles { Spread = spread, Knuckle = turns[0], Middle = turns[1], End = turns[2] };
        gap = Gap(hand, f, axes, scale, angles, on, direction, radius);
        return angles;
    }

    /// <summary>How many turns of a joint are tried to find where its bone meets the rod, and how many of its lengths
    /// past its end a bone is taken to go on for a rod that lies beyond it.</summary>
    private const int WrapSteps = 24;
    private const float WrapPast = 3f;

    /// <summary>How far the nearest bone's surface of a finger bent by <paramref name="angles"/> is from the surface of
    /// a rod (a point on its axis, the axis' direction, its radius): negative when the finger is in it.</summary>
    public static float Gap(HandAnatomy hand, int f, in FingerAxes axes, float scale, in FingerAngles angles, Vector3 on, Vector3 direction, float radius)
    {
        ref readonly var bones = ref hand.Bones(f);
        Span<Vector3> joints = stackalloc Vector3[4];
        HandAnatomy.Bend(axes, bones, scale, angles, joints);
        Span<float> depths = [bones.AtKnuckle * scale, bones.AtMiddle * scale, bones.AtEnd * scale, bones.AtTip * scale];
        var gap = float.PositiveInfinity;
        for (var j = 0; j < 3; j++)
        {
            var far = FromLine(joints[j], joints[j + 1], on, direction, out var share);
            gap = MathF.Min(gap, far - radius - float.Lerp(depths[j], depths[j + 1], share));
        }
        return gap;
    }

    /// <summary>How far the stretch from <paramref name="a"/> to <paramref name="b"/> is from a line (a point on it, its
    /// unit direction) at their nearest, and where along the stretch that is (0 at a, 1 at b).</summary>
    public static float FromLine(Vector3 a, Vector3 b, Vector3 on, Vector3 direction, out float share)
    {
        Vector3 stretch = b - a, from = a - on;
        float aa = Vector3.Dot(stretch, stretch), ab = Vector3.Dot(stretch, direction), ad = Vector3.Dot(stretch, from), bd = Vector3.Dot(direction, from);
        var denominator = aa - ab * ab;
        share = denominator > 1e-9f ? Math.Clamp((ab * bd - ad) / denominator, 0, 1) : 0;
        var off = from + stretch * share;
        return (off - direction * Vector3.Dot(off, direction)).Length();
    }

    /// <summary>
    /// A finger with nothing on its tip bent toward <paramref name="tip"/> as nearly as its joints get it there (its
    /// two outer joints bending together), and the tip's place in the plane the finger bends in
    /// (<paramref name="u"/> along it, <paramref name="v"/> toward the palm's side).
    /// </summary>
    private static void Unloaded(HandAnatomy hand, int f, in FingerAxes axes, float scale, Vector3 tip, out FingerAngles angles,
        out float u, out float v, out Vector3 along, out Vector3 toward)
    {
        ref readonly var bones = ref hand.Bones(f);
        float l1 = bones.Proximal * scale, l2 = bones.Middle * scale, l3 = bones.Distal * scale;
        var to = tip - axes.Knuckle;
        // Sideways first: the plane the finger bends in. (A tip beside or behind the knuckle asks for no more spread
        // than one a quarter finger ahead.) A bent knuckle spreads less: once more with the bend the first pass found.
        var wanted = MathF.Atan2(Vector3.Dot(to, axes.Across), MathF.Max(Vector3.Dot(to, axes.Forward), 0.25f * (l1 + l2 + l3)));
        var ahead = Math.Clamp(Vector3.Dot(to, axes.Forward) / (0.25f * (l1 + l2 + l3)), 0, 1);
        var useful = ahead * ahead * (3 - 2 * ahead);
        float spread = 0, bend = 0, knuckle = 0;
        (u, v, along, toward) = (0, 0, default, default);
        for (var pass = 0; pass < 5; pass++)
        {
            var most = hand.SpreadAt(f, knuckle);
            // (A fingertip under or behind its knuckle isn't moved sideways by spreading: curled that far the finger
            // doesn't spread for it, or a hair of the palm's motion would throw it from one side to the other.)
            spread = Math.Clamp(wanted, -most, most) * useful;
            (along, toward) = HandAnatomy.Plane(axes, spread);
            (u, v) = (Vector3.Dot(to, along), Vector3.Dot(to, toward));
            // A finger doesn't bend straight toward the palm's side (bent fingers converge): what the tip is still
            // beside the finger's plane by, the next pass spreads for.
            var beside = axes.Across * MathF.Cos(spread) - axes.Forward * MathF.Sin(spread);
            beside -= Vector3.Dot(beside, toward) * toward;
            if (beside.LengthSquared() > 1e-8f)
                wanted += MathF.Atan2(Vector3.Dot(to, Vector3.Normalize(beside)), MathF.Max(u, 0.25f * (l1 + l2 + l3)));
            // The distance from knuckle to tip shrinks as the finger bends: find the bend for this distance.
            var d = MathF.Sqrt(u * u + v * v);
            float lo = 0, hi = HandAnatomy.MiddleBend;
            for (var i = 0; i < 18; i++)
            {
                var mid = (lo + hi) / 2;
                if (Span(l1, l2, l3, mid) > d) lo = mid; else hi = mid;
            }
            bend = (lo + hi) / 2;
            // The bent finger's own turn from its first bone to its tip, and the knuckle's bend that points the tip at the target.
            var own = MathF.Atan2(l2 * MathF.Sin(bend) + l3 * MathF.Sin(bend * (1 + HandAnatomy.EndShare)),
                l1 + l2 * MathF.Cos(bend) + l3 * MathF.Cos(bend * (1 + HandAnatomy.EndShare)));
            knuckle = Math.Clamp(MathF.Atan2(v, u) - own, -HandAnatomy.KnuckleBack, HandAnatomy.KnuckleBend);
        }
        angles = new() { Spread = spread, Knuckle = knuckle, Middle = bend, End = bend * HandAnatomy.EndShare };
    }

    /// <summary>How far from <paramref name="tip"/> a finger's tip ends at the nearest its joints get it (0: it
    /// reaches). For placing a palm so that its fingers reach (<see cref="LeastSquares"/>).</summary>
    public static float Miss(HandAnatomy hand, int f, in FingerAxes axes, float scale, Vector3 tip)
    {
        Unloaded(hand, f, axes, scale, tip, out var angles, out _, out _, out _, out _);
        Span<Vector3> joints = stackalloc Vector3[4];
        HandAnatomy.Bend(axes, hand.Bones(f), scale, angles, joints);
        return Vector3.Distance(joints[3], tip);
    }

    /// <summary>
    /// Bends a finger so that its tip is at <paramref name="tip"/>. With nothing on the fingertip its two outer joints
    /// bend together (<see cref="HandAnatomy.EndShare"/>), so the knuckle and the tip decide the whole finger. A
    /// fingertip that presses (<paramref name="press"/> 0 to 1) comes down along <paramref name="approach"/> (the
    /// direction its last bone should point in; none: default) as far as the joints allow: arched onto its tip, or laid
    /// flat (<paramref name="flat"/> 0 to 1: how far the end joint may bend backward for it). A tip no finger gets to
    /// is met as nearly as one can: false.
    /// </summary>
    public static bool Touch(HandAnatomy hand, int f, in FingerAxes axes, float scale, Vector3 tip, out FingerAngles angles,
        Vector3 approach = default, float press = 0, float flat = 0) =>
        Touch(hand, f, axes, scale, tip, out angles, out _, approach, press, flat);

    /// <summary>
    /// <see cref="Touch(HandAnatomy, int, in FingerAxes, float, Vector3, out FingerAngles, Vector3, float, float)"/>, and
    /// what <see cref="Miss"/> says of the same tip (<paramref name="miss"/>): both from one unloaded finger.
    /// </summary>
    public static bool Touch(HandAnatomy hand, int f, in FingerAxes axes, float scale, Vector3 tip, out FingerAngles angles, out float miss,
        Vector3 approach = default, float press = 0, float flat = 0)
    {
        ref readonly var bones = ref hand.Bones(f);
        float l1 = bones.Proximal * scale, l2 = bones.Middle * scale, l3 = bones.Distal * scale;
        Unloaded(hand, f, axes, scale, tip, out angles, out var u, out var v, out var along, out var toward);
        float spread = angles.Spread, bend = angles.Middle, knuckle = angles.Knuckle;
        Span<Vector3> joints = stackalloc Vector3[4];
        HandAnatomy.Bend(axes, bones, scale, angles, joints);
        miss = Vector3.Distance(joints[3], tip);
        var reached = miss < 0.02f * (l1 + l2 + l3);
        // (A tip that isn't quite met still comes down the same way where its joints can: a finger a hair short of its
        // string doesn't change its shape for that.)
        if (press <= 0 || approach == default) return reached;

        // Loaded, the end joint is its own: the last bone turns toward the wanted approach, the tip staying where it
        // is, as far as every joint stays in its range (found along the way from the unloaded finger).
        var back = float.Lerp(HandAnatomy.EndBack, HandAnatomy.EndFlat, flat);
        var aim = MathF.Atan2(Vector3.Dot(approach, toward), Vector3.Dot(approach, along));
        var from = knuckle + bend * (1 + HandAnatomy.EndShare);
        var turn = MathF.IEEERemainder(aim - from, MathF.Tau);
        bool Bent(float last, out FingerAngles a)
        {
            // The end joint's place from the tip, then two bones from the knuckle to it.
            float x = u - l3 * MathF.Cos(last), y = v - l3 * MathF.Sin(last), r2 = x * x + y * y;
            var cos = (r2 - l1 * l1 - l2 * l2) / (2 * l1 * l2);
            var middle = MathF.Acos(Math.Clamp(cos, -1, 1));
            var first = MathF.Atan2(y, x) - MathF.Atan2(l2 * MathF.Sin(middle), l1 + l2 * MathF.Cos(middle));
            a = new() { Spread = spread, Knuckle = first, Middle = middle, End = last - first - middle };
            return cos is >= -1 and <= 1 && middle <= HandAnatomy.MiddleBend
                && first >= -HandAnatomy.KnuckleBack && first <= HandAnatomy.KnuckleBend
                && a.End >= -back && a.End <= HandAnatomy.EndBend && MathF.Abs(spread) <= hand.SpreadAt(f, first) + 1e-3f;
        }
        float can = 0, cannot = 1;
        if (Bent(from + turn, out _))
        {
            can = 1;
        }
        else
        {
            for (var i = 0; i < 14; i++)
            {
                var mid = (can + cannot) / 2;
                if (Bent(from + turn * mid, out _)) can = mid; else cannot = mid;
            }
        }
        // (A finger already near the end of a joint's range arches less: what it can do there changes quickly with
        // where its tip is, and it would twitch.)
        var room = MathF.Min(MathF.Min(knuckle + HandAnatomy.KnuckleBack, HandAnatomy.KnuckleBend - knuckle), HandAnatomy.MiddleBend - bend) / Roomy;
        room = Math.Clamp(room, 0, 1);
        room = room * room * (3 - 2 * room);
        if (can > 0 && Bent(from + turn * can * press * Arched * room, out var arched)) angles = arched;
        return reached;
    }

    /// <summary>
    /// A finger lifted off what it touches by <paramref name="by"/>, from its knuckle alone: over its place and about
    /// to come down, a finger is already the shape it lands in, and falls from the knuckle. (As far as the knuckle
    /// goes; a turn of more than <see cref="MostLift"/> isn't a lift.)
    /// </summary>
    public static FingerAngles Lift(HandAnatomy hand, int f, in FingerAxes axes, float scale, in FingerAngles angles, Vector3 by)
    {
        var height = by.Length();
        if (height <= 1e-6f) return angles;
        ref readonly var bones = ref hand.Bones(f);
        Span<Vector3> joints = stackalloc Vector3[4];
        HandAnatomy.Bend(axes, bones, scale, angles, joints);
        var tip = joints[3];
        // How far the tip goes that way for each radian the knuckle opens.
        const float step = 0.02f;
        HandAnatomy.Bend(axes, bones, scale, angles with { Knuckle = angles.Knuckle - step }, joints);
        var each = Vector3.Dot(joints[3] - tip, by / height) / step;
        if (MathF.Abs(each) < 1e-4f * scale) return angles;
        var turn = Math.Clamp(height / each, -MostLift, MostLift);
        return angles with { Knuckle = Math.Clamp(angles.Knuckle - turn, -HandAnatomy.KnuckleBack, HandAnatomy.KnuckleBend) };
    }

    /// <summary>How far a knuckle turns at most to lift its finger (radians).</summary>
    private const float MostLift = 0.5f;

    /// <summary>How much of the way to the wanted approach a pressing finger goes of what its joints allow (not to the
    /// very end of a joint's range).</summary>
    private const float Arched = 0.9f;
    /// <summary>How far from the end of its knuckle's or its middle joint's range a finger arches all it can (radians).</summary>
    private const float Roomy = 0.45f;

    /// <summary>
    /// A free finger: no place to be, it goes along with the others. Its bend is a relaxed hand's
    /// (<see cref="HandAnatomy.Rest"/>) plus a share of how far its neighbours are from theirs
    /// (<see cref="HandAnatomy.Dependence"/>: fingers share tendons), never further from a neighbour's knuckle than
    /// knuckles go apart; sideways it stays between its neighbours. <paramref name="busy"/>: how much each finger of
    /// <paramref name="posture"/> is doing something of its own (0 to 1: those are followed).
    /// </summary>
    public static FingerAngles Follow(in HandPosture posture, int f, ReadOnlySpan<float> busy)
    {
        var rest = Angles(HandAnatomy.Rest, f);
        float knuckle = 0, middle = 0, end = 0, spread = 0, weight = 0, pull = 0;
        for (var g = 0; g < 4; g++)
        {
            if (g == f || busy[g] <= 0) continue;
            // (The nearest neighbour counts most.)
            var w = busy[g] / (MathF.Abs(g - f) * MathF.Abs(g - f));
            FingerAngles other = Angles(posture, g), relaxed = Angles(HandAnatomy.Rest, g);
            knuckle += w * (other.Knuckle - relaxed.Knuckle);
            middle += w * (other.Middle - relaxed.Middle);
            end += w * (other.End - relaxed.End);
            spread += w * other.Spread;
            weight += w;
            pull = MathF.Max(pull, busy[g] / MathF.Abs(g - f));
        }
        if (weight <= 0) return rest;
        var share = HandAnatomy.Dependence[f] * MathF.Min(1, pull);
        var angles = new FingerAngles
        {
            Spread = spread / weight * MathF.Min(1, pull),
            Knuckle = rest.Knuckle + share * knuckle / weight,
            Middle = Math.Clamp(rest.Middle + share * middle / weight, 0, HandAnatomy.MiddleBend),
            End = Math.Clamp(rest.End + share * end / weight, 0, HandAnatomy.EndBend),
        };
        // No knuckle further from its neighbour's than knuckles go apart.
        for (var g = f - 1; g <= f + 1; g += 2)
        {
            if ((uint)g >= 4 || busy[g] <= 0) continue;
            var apart = HandAnatomy.KnuckleApart[Math.Min(f, g)];
            var other = Angles(posture, g).Knuckle;
            angles.Knuckle = float.Lerp(angles.Knuckle, Math.Clamp(angles.Knuckle, other - apart, other + apart), busy[g]);
        }
        angles.Knuckle = Math.Clamp(angles.Knuckle, -HandAnatomy.KnuckleBack, HandAnatomy.KnuckleBend);
        return angles;
    }

    private static FingerAngles Angles(in HandPosture posture, int f) => f switch { 0 => posture.Index, 1 => posture.Middle, 2 => posture.Ring, _ => posture.Little };

    /// <summary>
    /// Brings a thumb's tip to <paramref name="tip"/>, as near as its joints get it (false: not all the way), staying
    /// as close to how a relaxed thumb lies as that allows.
    /// </summary>
    public static bool Oppose(HandAnatomy hand, in PalmFrame frame, Vector3 tip, out ThumbAngles angles)
    {
        // Four angles for three coordinates: damped least squares from the relaxed thumb, a fixed number of steps
        // (the same answer for the same question, and nearly the same for nearly the same).
        Span<float> x = [HandAnatomy.RestThumb.Radial, HandAnatomy.RestThumb.Palmar, HandAnatomy.RestThumb.Knuckle, HandAnatomy.RestThumb.End];
        ReadOnlySpan<float> rest = [x[0], x[1], x[2], x[3]];
        ReadOnlySpan<float> low = [HandAnatomy.ThumbRadialMin, 0, HandAnatomy.ThumbKnuckleMin, HandAnatomy.ThumbEndMin];
        ReadOnlySpan<float> high = [HandAnatomy.ThumbRadialMax, HandAnatomy.ThumbPalmarMax, HandAnatomy.ThumbKnuckleMax, HandAnatomy.ThumbEndMax];
        Span<Vector3> joints = stackalloc Vector3[4], column = stackalloc Vector3[4];
        Span<float> m = stackalloc float[20];
        var length = (hand[HandAnatomy.Thumb].Metacarpal + hand[HandAnatomy.Thumb].Length) * frame.Scale;
        var palm = frame;
        Vector3 Tip(ReadOnlySpan<float> a)
        {
            Span<Vector3> j = stackalloc Vector3[4];
            hand.PlaceThumb(palm, new() { Radial = a[0], Palmar = a[1], Knuckle = a[2], End = a[3] }, j);
            return j[3];
        }
        for (var step = 0; step < 24; step++)
        {
            var at = Tip(x);
            var miss = (tip - at) / length;
            const float h = 1e-3f;
            for (var k = 0; k < 4; k++)
            {
                var kept = x[k];
                x[k] = kept + h;
                column[k] = (Tip(x) - at) / (h * length);
                x[k] = kept;
            }
            // (JᵀJ + damping + the pull toward rest) Δ = Jᵀ miss − pull (x − rest)
            for (var r = 0; r < 4; r++)
            {
                for (var c = 0; c < 4; c++) m[r * 5 + c] = Vector3.Dot(column[r], column[c]) + (r == c ? Damping + Homing : 0);
                m[r * 5 + 4] = Vector3.Dot(column[r], miss) - Homing * (x[r] - rest[r]);
            }
            if (!Solve(m)) break;
            for (var k = 0; k < 4; k++) x[k] = Math.Clamp(x[k] + m[k * 5 + 4], low[k], high[k]);
        }
        angles = new() { Radial = x[0], Palmar = x[1], Knuckle = x[2], End = x[3] };
        return Vector3.Distance(Tip(x), tip) < 0.04f * length;
    }

    /// <summary>The least-squares steps' damping, and how strongly the thumb is pulled toward its relaxed angles.</summary>
    private const float Damping = 0.02f, Homing = 0.004f;

    /// <summary>Solves four equations in place (rows of five: the matrix, then the right side, which becomes the answer).</summary>
    private static bool Solve(Span<float> m)
    {
        for (var c = 0; c < 4; c++)
        {
            var pivot = c;
            for (var r = c + 1; r < 4; r++)
                if (MathF.Abs(m[r * 5 + c]) > MathF.Abs(m[pivot * 5 + c])) pivot = r;
            if (MathF.Abs(m[pivot * 5 + c]) < 1e-9f) return false;
            if (pivot != c)
                for (var k = 0; k < 5; k++) (m[c * 5 + k], m[pivot * 5 + k]) = (m[pivot * 5 + k], m[c * 5 + k]);
            for (var r = 0; r < 4; r++)
            {
                if (r == c) continue;
                var by = m[r * 5 + c] / m[c * 5 + c];
                for (var k = c; k < 5; k++) m[r * 5 + k] -= by * m[c * 5 + k];
            }
        }
        for (var r = 0; r < 4; r++) m[r * 5 + 4] /= m[r * 5 + r];
        return true;
    }

    /// <summary>
    /// A finger from <paramref name="knuckle"/> to <paramref name="tip"/> whatever its knuckle would have to do for
    /// it, its joints bulging toward <paramref name="pole"/>: for a fingertip that has to be somewhere no real finger
    /// gets to (it is then drawn out of shape, and counted). A tip out of reach, or closer than a curled finger gets:
    /// false.
    /// </summary>
    public static bool Reach(Vector3 knuckle, Vector3 tip, Vector3 pole, in DigitBones bones, float scale, Span<Vector3> joints)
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
        float lo = 0, hi = HandAnatomy.MiddleBend;
        var reached = d <= Span(l1, l2, l3, 0) && d >= Span(l1, l2, l3, HandAnatomy.MiddleBend);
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
        var p3 = p2 + l3 * new Vector2(MathF.Cos(bend * (1 + HandAnatomy.EndShare)), -MathF.Sin(bend * (1 + HandAnatomy.EndShare)));
        var turn = -MathF.Atan2(p3.Y, p3.X);
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        Vector3 Place(Vector2 p) => knuckle + e1 * (p.X * cos - p.Y * sin) + e2 * (p.X * sin + p.Y * cos);
        joints[0] = knuckle;
        joints[1] = Place(p1);
        joints[2] = Place(p2);
        joints[3] = Place(p3);
        return reached;
    }

    /// <summary>How far the tip is from the knuckle when the middle joint is bent by <paramref name="bend"/> and the end joint with it.</summary>
    private static float Span(float l1, float l2, float l3, float bend)
    {
        var x = l1 + l2 * MathF.Cos(bend) + l3 * MathF.Cos(bend * (1 + HandAnatomy.EndShare));
        var y = l2 * MathF.Sin(bend) + l3 * MathF.Sin(bend * (1 + HandAnatomy.EndShare));
        return MathF.Sqrt(x * x + y * y);
    }
}
