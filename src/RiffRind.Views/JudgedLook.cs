using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Views;

/// <summary>
/// A verdict's effect where a note met the line, the same in every lane view: light, added to the picture
/// (<see cref="BoxPass.Light"/>), over <see cref="NoteLook.Effect"/> (<c>k</c>: 0 → 1). A hit: a flash of the note's
/// own colour along where it was struck and a ring that opens around it, turning green as it goes. A miss: a short
/// red mark, nothing more (the note itself is dimmed by its view). <c>standing</c>: the effect stands up facing the
/// camera (a guitar's string plane); otherwise it lies on the floor (a keyboard's keys).
/// </summary>
internal static class JudgedLook
{
    public static void Hit(BoxBatch light, Vector3 at, float half, Vector4 color, float k, bool standing, float slope = 0)
    {
        var fade = (1 - k) * (1 - k);
        Patch(light, at, half * (1.5f + 2.4f * k), 0.07f + 0.04f * k, color with { W = 0.9f * fade }, standing, slope, Surfaces.Soft());
        var ring = Vector4.Lerp(Vector4.One, ViewPalette.Stage.Hit, MathF.Min(1, k * 3)) with { W = 0.85f * fade };
        Patch(light, at, half * 1.05f + 0.1f + 0.5f * k, 0.16f + 0.5f * k, ring, standing, slope, Surfaces.Soft(feather: 0.2f, round: 1, ring: 0.2f * (1 - 0.6f * k)));
    }

    public static void Miss(BoxBatch light, Vector3 at, float half, float k, bool standing, float slope = 0) =>
        Patch(light, at, half * (1.3f + 0.4f * k), 0.05f, ViewPalette.Stage.Miss with { W = 0.9f * (1 - k) * (1 - k) }, standing, slope, Surfaces.Soft());

    /// <summary>Light falling on the floor around <paramref name="at"/> from what happened above it.</summary>
    public static void Pool(BoxBatch light, Vector3 at, float halfX, float halfZ, Vector4 color) =>
        light.Add(at, new Vector3(halfX, 0.001f, halfZ), color, shape: BoxShape.FloorSoft, surface: Surfaces.Soft());

    private static void Patch(BoxBatch light, Vector3 at, float along, float across, Vector4 color, bool standing, float slope, Surface surface)
    {
        if (standing) light.Add(at, new Vector3(along, across, 0.001f), color, shape: BoxShape.Soft, slopeY: slope, surface: surface);
        else light.Add(at, new Vector3(along, 0.001f, across), color, shape: BoxShape.FloorSoft, surface: surface);
    }
}
