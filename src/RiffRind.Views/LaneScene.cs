using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Views;

/// <summary>
/// What the lane views (the guitar's highway, the keyboard's lanes) are lit and faded by, the same in both: one light
/// from above and a little behind the player, and a fog over the far end of the lane.
/// </summary>
internal static class LaneScene
{
    public static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.25f, 1f, 0.7f));
    /// <summary>Where along the lane's length the fog starts (it is whole at the lane's end).</summary>
    public const float FogFrom = 0.55f;

    /// <summary>A beat's line across a lane <paramref name="half"/> wide about <paramref name="x"/>, lying at height
    /// <paramref name="y"/> and depth <paramref name="z"/>: a bar's first beat is the heavier one.</summary>
    public static void Beat(BoxBatch batch, ViewPalette colors, float x, float half, float y, float z, bool downbeat) =>
        batch.Add(new Vector3(x, y, z), new Vector3(half, 0.005f, downbeat ? 0.035f : 0.012f), downbeat ? colors.Downbeat : colors.Beat);

    /// <summary>The scene of a lane <paramref name="length"/> long seen by <paramref name="camera"/> in a picture
    /// <paramref name="width"/> by <paramref name="height"/> pixels: the backdrop is lightest where the lane runs out.</summary>
    public static Scene Of(in LaneCamera camera, ViewPalette colors, float length, int width, int height)
    {
        var end = Vector4.Transform(new Vector4(camera.Eye.X, 0, -length, 1), camera.ViewProj);
        var vanish = end.W > 0.05f ? new Vector2(end.X / end.W * 0.5f + 0.5f, end.Y / end.W * 0.5f + 0.5f) : new Vector2(0.5f, 0.8f);
        return new Scene(camera.ViewProj, camera.Eye, Light, length * FogFrom, length, colors.Background, new Vector2(width, height), vanish);
    }
}
