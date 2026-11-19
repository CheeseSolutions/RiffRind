using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// The window's graphics context: what batches, fonts and render targets are created with. It hides the graphics
/// API (OpenGL 3.3 through Silk.NET, ADR 0010), which no other project sees. Main thread only; it lives as long as
/// its <see cref="GameWindow"/>.
/// </summary>
public sealed class Renderer
{
    internal GL Gl { get; }

    internal Renderer(GL gl) => Gl = gl;
}

/// <summary>A texture on the graphics card, e.g. what a <see cref="RenderTarget"/> was drawn into.</summary>
public readonly record struct TextureHandle
{
    internal uint Id { get; }

    internal TextureHandle(uint id) => Id = id;

    public bool IsValid => Id != 0;
}

/// <summary>A rectangle, y down. The unit is the caller's (pixels in a <see cref="DrawList"/>).</summary>
public readonly record struct RectF(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public float CenterX => X + W / 2;
    public float CenterY => Y + H / 2;
    public bool IsEmpty => W <= 0 || H <= 0;

    public bool Contains(float x, float y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// <summary>The rectangle shrunk by <paramref name="x"/> on the left and right and <paramref name="y"/> on the top and bottom.</summary>
    public RectF Inset(float x, float y) => new(X + x, Y + y, Math.Max(0, W - 2 * x), Math.Max(0, H - 2 * y));

    public RectF Inset(float all) => Inset(all, all);

    /// <summary>The part both rectangles cover (empty when they don't overlap).</summary>
    public RectF Intersect(RectF other)
    {
        float x0 = Math.Max(X, other.X), y0 = Math.Max(Y, other.Y);
        float x1 = Math.Min(Right, other.Right), y1 = Math.Min(Bottom, other.Bottom);
        return new(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }
}
