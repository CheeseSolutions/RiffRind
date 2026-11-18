using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>Screen-space text: glyph quads collected into a preallocated buffer and drawn in one call.</summary>
public sealed class TextBatch : IDisposable
{
    private const int FloatsPerVertex = 8, VerticesPerQuad = 6;
    private readonly GL _gl;
    private readonly uint _program, _vao, _vbo, _atlas;
    private readonly int _uScreen;
    private readonly float[] _verts;
    private readonly int _maxQuads;
    private int _quads;

    public Font Font { get; }

    public TextBatch(Renderer renderer, Font font, int maxQuads = 16384)
    {
        var gl = _gl = renderer.Gl;
        _atlas = font.Upload(gl);
        Font = font;
        _maxQuads = maxQuads;
        _verts = new float[maxQuads * VerticesPerQuad * FloatsPerVertex];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor;
            uniform vec2 uScreen; out vec2 vUv; out vec4 vColor;
            void main() { vUv = aUv; vColor = aColor; gl_Position = vec4(aPos / uScreen * vec2(2, -2) + vec2(-1, 1), 0, 1); }
            """, """
            #version 330 core
            in vec2 vUv; in vec4 vColor; uniform sampler2D uAtlas; out vec4 color;
            void main() { color = vec4(vColor.rgb, vColor.a * texture(uAtlas, vUv).r); }
            """);
        _uScreen = gl.GetUniformLocation(_program, "uScreen");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _verts, BufferUsageARB.StreamDraw); // allocates the storage (the data is still zeros)
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 32, 0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 32, 8);
        gl.EnableVertexAttribArray(2);
        gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, 32, 16);
        gl.BindVertexArray(0);
    }

    public int Quads => _quads;

    /// <summary>Queues text with its top-left corner at (x, y) pixels (y down). Returns the width.</summary>
    public float Add(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0)
    {
        var scale = px / Font.BakedPx;
        var baseline = y + Font.Ascent(face, px);
        float pen = 0;
        foreach (var c in text)
        {
            if (!Font.Quad(face, c, ref pen, out var q) || c == ' ' || _quads >= _maxQuads) continue;
            float x0 = x + q.x0 * scale, x1 = x + q.x1 * scale, y0 = baseline + q.y0 * scale, y1 = baseline + q.y1 * scale;
            var v = _verts.AsSpan(_quads++ * VerticesPerQuad * FloatsPerVertex, VerticesPerQuad * FloatsPerVertex);
            Vertex(v, 0, x0, y0, q.s0, q.t0, color); Vertex(v, 1, x1, y0, q.s1, q.t0, color); Vertex(v, 2, x1, y1, q.s1, q.t1, color);
            Vertex(v, 3, x0, y0, q.s0, q.t0, color); Vertex(v, 4, x1, y1, q.s1, q.t1, color); Vertex(v, 5, x0, y1, q.s0, q.t1, color);
        }
        return pen * scale;
    }

    /// <summary>Text centered on (x, y).</summary>
    public void AddCentered(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0)
    {
        var w = Font.Width(text, px, face);
        Add(text, x - w / 2, y - px * 0.62f, px, color, face);
    }

    private static void Vertex(Span<float> v, int i, float x, float y, float u, float t, Vector4 c)
    {
        var o = i * FloatsPerVertex;
        v[o] = x; v[o + 1] = y; v[o + 2] = u; v[o + 3] = t; v[o + 4] = c.X; v[o + 5] = c.Y; v[o + 6] = c.Z; v[o + 7] = c.W;
    }

    /// <summary>Draws and clears the queued text into the current framebuffer of <paramref name="width"/>×<paramref name="height"/>.</summary>
    public void Flush(int width, int height)
    {
        if (_quads == 0) return;
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.Uniform2(_uScreen, (float)width, height);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _atlas);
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
