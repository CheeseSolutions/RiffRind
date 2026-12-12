using System.Numerics;

namespace RiffRind.Body;

/// <summary>
/// The forearm a hand hangs on and the wrist between them: what any placement of a hand on an instrument keeps to.
/// A wrist is neither bent nor leaned further than a wrist goes (docs/hand-anatomy.md).
/// </summary>
public static class Arm
{
    /// <summary>The forearm's length, elbow to wrist (millimetres).</summary>
    public const float ForearmLength = 255f;
    /// <summary>A wrist's range (radians): bent toward the palm and away from it, leaning toward the little finger
    /// and toward the thumb.</summary>
    public const float WristFlexed = 1.22f, WristExtended = 1.13f, WristUlnar = 0.61f, WristRadial = 0.35f;

    /// <summary>
    /// How a wrist is bent with the hand lying along <paramref name="forward"/> and <paramref name="across"/>, its
    /// palm facing <paramref name="volar"/>, on a forearm that comes from <paramref name="elbow"/>: toward the palm
    /// (negative: away from it) and toward the little finger (negative: toward the thumb), radians.
    /// </summary>
    public static (float Flexed, float Ulnar) Wrist(Vector3 wrist, Vector3 elbow, Vector3 forward, Vector3 across, Vector3 volar)
    {
        var arm = Vector3.Normalize(wrist - elbow);
        return (MathF.Atan2(-Vector3.Dot(arm, volar), Vector3.Dot(arm, forward)), -MathF.Asin(Math.Clamp(Vector3.Dot(arm, across), -1, 1)));
    }

    /// <summary>How far past a wrist's range a bend and a lean are (radians; 0: within it).</summary>
    public static float PastBend(float flexed) => MathF.Max(MathF.Max(0, flexed - WristFlexed), -WristExtended - flexed);
    public static float PastLean(float ulnar) => MathF.Max(MathF.Max(0, ulnar - WristUlnar), -WristRadial - ulnar);
}
