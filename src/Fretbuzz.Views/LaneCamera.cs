using System.Numerics;

namespace Fretbuzz.Views;

/// <summary>
/// The camera of a view whose notes come toward the player along lanes (the guitar's highway, the keyboard's): above
/// and in front of the now line (z = 0), looking far down the lanes (−z), so what is played lies near the bottom of
/// the picture and what comes fills the rest. <c>zoom</c> scales its distance: 1 is the highway's usual.
/// </summary>
internal struct LaneCamera
{
    /// <summary>The vertical field of view.</summary>
    public const float Fov = MathF.PI * 46 / 180;

    public Matrix4x4 ViewProj;
    public Vector3 Eye;

    /// <summary>Looks down the lanes from over <paramref name="x"/>. <paramref name="lookDown"/> tilts it further down (room below the now line).</summary>
    public void Look(float x, float zoom, float aspect, float lookDown = 0)
    {
        Eye = new Vector3(x, 4.5f * zoom, 6.2f * zoom);
        var view = Matrix4x4.CreateLookAt(Eye, new Vector3(x, 0.3f - lookDown, -7.2f * zoom), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(Fov, aspect, 0.1f, 120f);
        ViewProj = view * proj;
    }

    /// <summary>Half the picture's width at the now line, at height <paramref name="y"/>, for a zoom.</summary>
    public static float HalfView(float zoom, float aspect, float y)
    {
        var depth = Vector3.Dot(new Vector3(0, y - 4.5f * zoom, -6.2f * zoom), Vector3.Normalize(new Vector3(0, 0.3f - 4.5f * zoom, -13.4f * zoom)));
        return depth * MathF.Tan(Fov / 2) * aspect;
    }

    /// <summary>The zoom at which <paramref name="halfWidth"/> world units fill half the picture at the now line.</summary>
    public static float ZoomFor(float halfWidth, float aspect, float y)
    {
        var zoom = halfWidth / HalfView(1, aspect, y);
        for (var i = 0; i < 3; i++) zoom *= halfWidth / HalfView(zoom, aspect, y);
        return zoom;
    }

    /// <summary>A world point in the picture's pixels. <paramref name="scale"/>: how big things there appear (text sizes follow it). False: not in the picture.</summary>
    public readonly bool Project(Vector3 world, int width, int height, out Vector2 screen, out float scale)
    {
        var clip = Vector4.Transform(new Vector4(world, 1), ViewProj);
        screen = default;
        scale = 0;
        if (clip.W <= 0.05f) return false;
        screen = new Vector2((clip.X / clip.W * 0.5f + 0.5f) * width, (0.5f - clip.Y / clip.W * 0.5f) * height);
        scale = 10f / clip.W;
        return screen.X > -100 && screen.X < width + 100 && screen.Y > -100 && screen.Y < height + 100;
    }
}
