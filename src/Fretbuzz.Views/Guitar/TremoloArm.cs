using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// A tremolo arm's shape, in millimetres and degrees: a rod (<see cref="Radius"/>) that rises out of the bridge
/// (<see cref="Riser"/>: what shows above the plate), bends (<see cref="Bend"/>: how far it turns from straight on),
/// runs over the body (<see cref="Leg"/>), turns a little toward the strings (<see cref="Kink"/>) and ends in the
/// stretch a hand holds (<see cref="Hold"/>), with or without a plastic tip (<see cref="TipRadius"/>,
/// <see cref="TipLength"/>). docs/whammy.md has the sources.
/// </summary>
public sealed record TremoloArmShape(string Id, float Radius, float Riser, float Bend, float Leg, float Kink, float Hold, float TipRadius, float TipLength)
{
    /// <summary>A Stratocaster's: a 4.8 mm rod (10-32 thread), 35 to 40 mm threaded leg of which about 18 show, a first
    /// bend of 75 to 95 degrees, 95 to 100 mm, a second bend of about 8 degrees, 60 to 65 mm with a 9.5 × 28 mm
    /// plastic tip. [The bend's angle within that range: so that the held stretch is high enough over the strings for
    /// fingers to close under it.]</summary>
    public static TremoloArmShape Strat { get; } = new("strat", 2.4f, 18f, 80f, 100f, 8f, 65f, 4.75f, 28f);
    /// <summary>A Floyd Rose's: a 6 mm bar, one bend, about 150 mm, no tip.</summary>
    public static TremoloArmShape Floyd { get; } = new("floyd", 3f, 18f, 80f, 85f, 0f, 65f, 3f, 0f);

    public static TremoloArmShape[] All { get; } = [Strat, Floyd];
}

/// <summary>
/// Where a tremolo arm is: screwed into the bridge, it turns freely about its riser (<c>turn</c>, radians from
/// pointing at the neck toward the low strings) and pitches with the bridge about the bridge's pivot line, which runs
/// across the strings in front of the socket (<c>pitch</c>, radians: positive pushed in toward the body, a dive).
/// Pure geometry: a centre line of <see cref="Points"/> points.
/// </summary>
public static class TremoloArm
{
    /// <summary>The centre line's points: the socket, the riser below its bend, two round the bend, the leg after it,
    /// the kink (<see cref="Hold"/>: where the held stretch starts), the end.</summary>
    public const int Points = 7, Hold = 5;
    /// <summary>The bend's fillet (how far from the corner the rod leaves the straight), and how far toward the neck
    /// from the socket the bridge pivots (millimetres). [EST: a Strat's pivot screws are at the plate's front edge.]</summary>
    public const float Fillet = 8f, PivotAhead = 12f;
    /// <summary>How far a whole dive pitches the bridge (radians). [EST: about 6 mm at a Strat arm's tip; the real
    /// travel is larger, the picture's fingers have less room over the strings.]</summary>
    public const float FullPitch = 0.04f;

    /// <summary>The centre line of <paramref name="shape"/> from <paramref name="socket"/>, at
    /// <paramref name="scale"/> units per millimetre; unit vectors to the neck, to the low strings and out of the body.</summary>
    public static void Build(TremoloArmShape shape, Vector3 socket, Vector3 toNeck, Vector3 toBass, Vector3 outOf, float turn, float pitch,
        float scale, Span<Vector3> points)
    {
        var rise = (90 - shape.Bend) * MathF.PI / 180;
        Vector3 Heading(float angle) => (toNeck * MathF.Cos(angle) + toBass * MathF.Sin(angle)) * MathF.Cos(rise) + outOf * MathF.Sin(rise);
        Vector3 leg = Heading(turn), hold = Heading(turn + shape.Kink * MathF.PI / 180);
        var corner = socket + outOf * (shape.Riser * scale);
        var fillet = MathF.Min(Fillet, shape.Riser * 0.8f) * scale;
        points[0] = socket;
        points[1] = corner - outOf * fillet;
        points[4] = corner + leg * fillet;
        // (Round the corner: two points of the curve between the straights.)
        points[2] = Vector3.Lerp(Vector3.Lerp(points[1], corner, 1 / 3f), Vector3.Lerp(corner, points[4], 1 / 3f), 1 / 3f);
        points[3] = Vector3.Lerp(Vector3.Lerp(points[1], corner, 2 / 3f), Vector3.Lerp(corner, points[4], 2 / 3f), 2 / 3f);
        points[5] = corner + leg * (shape.Leg * scale);
        points[6] = points[5] + hold * (shape.Hold * scale);
        if (pitch == 0) return;
        // The bridge pitches about its pivot line: what is toward the neck from it goes in toward the body.
        var pivot = socket + toNeck * (PivotAhead * scale);
        float cos = MathF.Cos(pitch), sin = MathF.Sin(pitch);
        for (var k = 0; k < Points; k++)
        {
            var from = points[k] - pivot;
            float along = Vector3.Dot(from, toNeck), off = Vector3.Dot(from, outOf);
            points[k] += toNeck * (along * cos + off * sin - along) + outOf * (off * cos - along * sin - off);
        }
    }

    /// <summary>How far the stretches a to b and c to d are from each other at their nearest.</summary>
    public static float Apart(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 u = b - a, v = d - c, w = a - c;
        float uu = Vector3.Dot(u, u), uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
        var denominator = uu * vv - uv * uv;
        var s = denominator > 1e-9f ? Math.Clamp((uv * vw - vv * uw) / denominator, 0, 1) : 0;
        var t = vv > 1e-9f ? Math.Clamp((uv * s + vw) / vv, 0, 1) : 0;
        s = uu > 1e-9f ? Math.Clamp((uv * t - uw) / uu, 0, 1) : 0;
        return (w + u * s - v * t).Length();
    }
}
