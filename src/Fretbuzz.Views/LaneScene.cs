using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Views;

/// <summary>
/// What the lane views (the guitar's highway, the keyboard's lanes) are lit and faded by, the same in both: one light
/// from above and a little behind the player, and a fog over the far end of the lane.
/// </summary>
internal static class LaneScene
{
    public static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.25f, 1f, 0.7f));
    /// <summary>Where along the lane's length the fog starts (it is whole at the lane's end).</summary>
    public const float FogFrom = 0.55f;

    /// <summary>The scene of a lane <paramref name="length"/> long seen by <paramref name="camera"/>.</summary>
    public static Scene Of(in LaneCamera camera, float length) => new(camera.ViewProj, camera.Eye, Light, length * FogFrom, length, ViewColors.Background);
}
