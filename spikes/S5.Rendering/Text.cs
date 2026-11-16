using System.Numerics;
using Silk.NET.OpenGL;
using StbTrueTypeSharp;

namespace S5.Rendering;

/// <summary>Screen-space text from an stb_truetype baked atlas (ASCII), batched into one preallocated vertex buffer.</summary>
internal sealed unsafe class Text : IDisposable
{
    private const int AtlasSize = 1024;
    private const float BakedPx = 64;
    private const int First = 32, Count = 95;
    private readonly GL _gl;
    private readonly uint _program, _vao, _vbo, _texture;
    private readonly int _uScreen;
    private readonly StbTrueType.stbtt_bakedchar[] _chars = new StbTrueType.stbtt_bakedchar[Count];
    private readonly float[] _verts;
    private int _quads;
    private readonly int _maxQuads;

    public Text(GL gl, string fontPath, int maxQuads = 8192)
    {
        _gl = gl;
        _maxQuads = maxQuads;
        _verts = new float[maxQuads * 6 * 8];
        var ttf = File.ReadAllBytes(fontPath);
        var pixels = new byte[AtlasSize * AtlasSize];
        fixed (byte* f = ttf) fixed (byte* p = pixels) fixed (StbTrueType.stbtt_bakedchar* c = _chars)
            StbTrueType.stbtt_BakeFontBitmap(f, 0, BakedPx, p, AtlasSize, AtlasSize, First, Count, c);

        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = pixels)
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8, AtlasSize, AtlasSize, 0, PixelFormat.Red, PixelType.UnsignedByte, p);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.GenerateMipmap(TextureTarget.Texture2D);

        _program = Gfx.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor;
            uniform vec2 uScreen;
            out vec2 vUv; out vec4 vColor;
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
        gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_verts.Length * 4), null, BufferUsageARB.StreamDraw);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 32, (void*)0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 32, (void*)8);
        gl.EnableVertexAttribArray(2);
        gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, 32, (void*)16);
        gl.BindVertexArray(0);
    }

    public int Quads => _quads;

    public float Width(ReadOnlySpan<char> text, float px)
    {
        var scale = px / BakedPx;
        float w = 0;
        foreach (var ch in text) if (ch >= First && ch < First + Count) w += _chars[ch - First].xadvance;
        return w * scale;
    }

    /// <summary>Queues text with its top-left at (x, y) in framebuffer pixels.</summary>
    public void Add(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color)
    {
        var scale = px / BakedPx;
        float cx = 0, cy = 0;
        foreach (var ch in text)
        {
            if (ch < First || ch >= First + Count || _quads >= _maxQuads) continue;
            StbTrueType.stbtt_aligned_quad q;
            fixed (StbTrueType.stbtt_bakedchar* c = _chars)
                StbTrueType.stbtt_GetBakedQuad(c, AtlasSize, AtlasSize, ch - First, &cx, &cy, &q, 1);
            if (ch == ' ') continue;
            var x0 = x + q.x0 * scale; var x1 = x + q.x1 * scale;
            var y0 = y + (q.y0 + BakedPx * 0.8f) * scale; var y1 = y + (q.y1 + BakedPx * 0.8f) * scale;
            var v = _verts.AsSpan(_quads++ * 48, 48);
            Vertex(v[..8], x0, y0, q.s0, q.t0, color); Vertex(v[8..16], x1, y0, q.s1, q.t0, color); Vertex(v[16..24], x1, y1, q.s1, q.t1, color);
            Vertex(v[24..32], x0, y0, q.s0, q.t0, color); Vertex(v[32..40], x1, y1, q.s1, q.t1, color); Vertex(v[40..48], x0, y1, q.s0, q.t1, color);
        }
    }

    private static void Vertex(Span<float> v, float x, float y, float u, float t, Vector4 c)
    {
        v[0] = x; v[1] = y; v[2] = u; v[3] = t; v[4] = c.X; v[5] = c.Y; v[6] = c.Z; v[7] = c.W;
    }

    public void Flush(int fbW, int fbH)
    {
        if (_quads == 0) return;
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.Uniform2(_uScreen, (float)fbW, fbH);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = _verts) _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, (nuint)(_quads * 48 * 4), p);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(_quads * 6));
        _gl.BindVertexArray(0);
        _quads = 0;
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
