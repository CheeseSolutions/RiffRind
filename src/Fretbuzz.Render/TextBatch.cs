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

    /// <summary>How far a text's dark edge reaches, as a share of its size, and how dark it is (<c>edge</c> in <see cref="Add"/>).</summary>
    private const float EdgeReach = 0.05f, EdgeInk = 0.6f;

    /// <summary>Queues text with its top-left corner at (x, y) pixels (y down). Returns the width.
    /// <paramref name="edge"/>: with a dark edge around it, so it reads over whatever is behind (words over a picture).</summary>
    public float Add(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0, bool edge = false)
    {
        if (edge)
        {
            // (The same text four times, dark, a little off to each corner, under the text itself.)
            var reach = MathF.Max(1, px * EdgeReach);
            var ink = new Vector4(0, 0, 0, EdgeInk * color.W);
            Add(text, x - reach, y - reach, px, ink, face);
            Add(text, x + reach, y - reach, px, ink, face);
            Add(text, x - reach, y + reach, px, ink, face);
            Add(text, x + reach, y + reach, px, ink, face);
        }
        var scale = px / Font.BakedPx;
        var baseline = y + Font.Ascent(face, px);
        float pen = 0;
        foreach (var c in text)
        {
            if (!Font.Quad(face, c, ref pen, out var q) || c == ' ' || _quads >= _maxQuads) continue;
            Put(q, x + q.x0 * scale, baseline + q.y0 * scale, x + q.x1 * scale, baseline + q.y1 * scale, color);
        }
        return pen * scale;
    }

    /// <summary>
    /// Music symbol <paramref name="codepoint"/> (SMuFL) with its pen at (x, <paramref name="baseline"/>), on a staff
    /// whose em (its height) is <paramref name="em"/> pixels. Returns its advance.
    /// </summary>
    public float Music(int codepoint, float x, float baseline, float em, Vector4 color)
    {
        float pen = 0;
        if (!Font.Quad(0, codepoint, ref pen, out var q) || _quads >= _maxQuads) return 0;
        var scale = em / Font.MusicEm;
        Put(q, x + q.x0 * scale, baseline + q.y0 * scale, x + q.x1 * scale, baseline + q.y1 * scale, color);
        return pen * scale;
    }

    /// <summary>Queues glyph <paramref name="q"/>'s texels over the rectangle (x0, y0)–(x1, y1).</summary>
    private void Put(in StbTrueTypeSharp.StbTrueType.stbtt_aligned_quad q, float x0, float y0, float x1, float y1, Vector4 color)
    {
        var v = _verts.AsSpan(_quads++ * VerticesPerQuad * FloatsPerVertex, VerticesPerQuad * FloatsPerVertex);
        Vertex(v, 0, x0, y0, q.s0, q.t0, color); Vertex(v, 1, x1, y0, q.s1, q.t0, color); Vertex(v, 2, x1, y1, q.s1, q.t1, color);
        Vertex(v, 3, x0, y0, q.s0, q.t0, color); Vertex(v, 4, x1, y1, q.s1, q.t1, color); Vertex(v, 5, x0, y1, q.s0, q.t1, color);
    }

    /// <summary>Text centered on (x, y).</summary>
    public void AddCentered(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, int face = 0, bool edge = false)
    {
        var w = Font.Width(text, px, face);
        Add(text, x - w / 2, y - px * 0.62f, px, color, face, edge);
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
