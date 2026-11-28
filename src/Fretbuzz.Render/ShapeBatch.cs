using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// Flat 2D shapes in pixels (y down): rectangles and thick lines, colored per shape, drawn in one call with
/// alpha blending. Fill per frame, then <see cref="Flush"/>; buffers are preallocated.
/// </summary>
public sealed class ShapeBatch : IDisposable
{
    private const int FloatsPerVertex = 6, VerticesPerQuad = 6;
    private readonly GL _gl;
    private readonly uint _program, _vao, _vbo;
    private readonly int _uScreen;
    private readonly float[] _verts;
    private readonly int _max;
    private int _quads;

    public ShapeBatch(Renderer renderer, int maxQuads = 32768)
    {
        var gl = _gl = renderer.Gl;
        _max = maxQuads;
        _verts = new float[maxQuads * VerticesPerQuad * FloatsPerVertex];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos;
            layout(location = 1) in vec4 aColor;
            uniform vec2 uScreen;
            out vec4 vColor;
            void main() {
                gl_Position = vec4(aPos.x / uScreen.x * 2.0 - 1.0, 1.0 - aPos.y / uScreen.y * 2.0, 0.0, 1.0);
                vColor = aColor;
            }
            """, """
            #version 330 core
            in vec4 vColor;
            out vec4 color;
            void main() { color = vColor; }
            """);
        _uScreen = gl.GetUniformLocation(_program, "uScreen");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _verts, BufferUsageARB.StreamDraw); // allocates the storage (the data is still zeros)
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, FloatsPerVertex * 4, 0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, FloatsPerVertex * 4, 8);
        gl.BindVertexArray(0);
    }

    public int Quads => _quads;

    /// <summary>An axis-aligned rectangle with its top-left corner at (x, y).</summary>
    public void Rect(float x, float y, float width, float height, Vector4 color) =>
        Quad(new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height), color);

    /// <summary>A line <paramref name="thickness"/> pixels wide.</summary>
    public void Line(float x0, float y0, float x1, float y1, float thickness, Vector4 color)
    {
        var d = new Vector2(x1 - x0, y1 - y0);
        var length = d.Length();
        if (length < 1e-4f) return;
        var n = new Vector2(-d.Y, d.X) / length * (thickness / 2);
        Quad(new Vector2(x0, y0) + n, new Vector2(x1, y1) + n, new Vector2(x1, y1) - n, new Vector2(x0, y0) - n, color);
    }

    /// <summary>A dashed horizontal line.</summary>
    public void Dashed(float x0, float x1, float y, float dash, float thickness, Vector4 color)
    {
        for (var x = x0; x < x1; x += dash * 2) Rect(x, y - thickness / 2, Math.Min(dash, x1 - x), thickness, color);
    }

    /// <summary>A quadratic curve from (x0, y0) to (x1, y1) bulging to <paramref name="bulge"/> pixels (negative: up).</summary>
    public void Arc(float x0, float y0, float x1, float y1, float bulge, float thickness, Vector4 color, int segments = 10)
    {
        var cx = (x0 + x1) / 2;
        var cy = (y0 + y1) / 2 + bulge * 2;
        float px = x0, py = y0;
        for (var i = 1; i <= segments; i++)
        {
            var t = i / (float)segments;
            var u = 1 - t;
            var x = u * u * x0 + 2 * u * t * cx + t * t * x1;
            var y = u * u * y0 + 2 * u * t * cy + t * t * y1;
            Line(px, py, x, y, thickness, color);
            px = x;
            py = y;
        }
    }

    /// <summary>
    /// A filled capsule: every point within <paramref name="radius"/> of the segment from <paramref name="a"/> to
    /// <paramref name="b"/> (a disc when they are the same point). Its triangles don't overlap, so a translucent one is
    /// evenly translucent.
    /// </summary>
    public void Capsule(Vector2 a, Vector2 b, float radius, Vector4 color, int segments = 12)
    {
        var d = b - a;
        var length = d.Length();
        var dir = length > 1e-4f ? d / length : new Vector2(1, 0);
        var normal = new Vector2(-dir.Y, dir.X);
        var centre = (a + b) / 2;
        // Around the outline: half a circle around b, then half a circle around a; a fan from the middle.
        var total = 2 * (segments + 1);
        Vector2 Rim(int k)
        {
            var end = k <= segments ? b : a;
            var angle = MathF.PI * (k <= segments ? k : k - segments - 1) / segments;
            var side = k <= segments ? 1 : -1;
            return end + (normal * MathF.Cos(angle) + dir * MathF.Sin(angle)) * (radius * side);
        }
        var before = Rim(0);
        for (var k = 1; k <= total; k++)
        {
            var rim = Rim(k % total);
            Quad(centre, before, rim, rim, color);
            before = rim;
        }
    }

    public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector4 color)
    {
        if (_quads >= _max) return;
        var v = _verts.AsSpan(_quads++ * VerticesPerQuad * FloatsPerVertex, VerticesPerQuad * FloatsPerVertex);
        Vertex(v, 0, a, color); Vertex(v, 1, b, color); Vertex(v, 2, c, color);
        Vertex(v, 3, a, color); Vertex(v, 4, c, color); Vertex(v, 5, d, color);
    }

    private static void Vertex(Span<float> v, int i, Vector2 p, Vector4 c)
    {
        var o = i * FloatsPerVertex;
        v[o] = p.X; v[o + 1] = p.Y; v[o + 2] = c.X; v[o + 3] = c.Y; v[o + 4] = c.Z; v[o + 5] = c.W;
    }

    /// <summary>Draws and clears the queued shapes into the current framebuffer of <paramref name="width"/>×<paramref name="height"/>.</summary>
    public void Flush(int width, int height)
    {
        if (_quads == 0) return;
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.Uniform2(_uScreen, (float)width, height);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _verts.AsSpan(0, _quads * VerticesPerQuad * FloatsPerVertex));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(_quads * VerticesPerQuad));
        _gl.BindVertexArray(0);
        _quads = 0;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
