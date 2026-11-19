using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// Draws a <see cref="DrawList"/> in its order with one shader: rounded rectangles and outlines are computed per
/// pixel (smooth edges without multisampling), text comes from the font atlas. Consecutive commands with the same
/// clip rectangle and texture become one draw call. Buffers are preallocated.
/// </summary>
public sealed class DrawListRenderer : IDisposable
{
    private const int FloatsPerVertex = 15, VerticesPerQuad = 6, QuadFloats = FloatsPerVertex * VerticesPerQuad;
    private readonly GL _gl;
    private readonly Font _font;
    private readonly uint _program, _vao, _vbo, _atlas;
    private readonly int _uScreen;
    private readonly float[] _verts;
    private readonly int _maxQuads;
    private readonly (int First, int Quads, RectF Clip, uint Texture)[] _runs = new (int, int, RectF, uint)[512];

    public DrawListRenderer(Renderer renderer, Font font, int maxQuads = 16384)
    {
        var gl = _gl = renderer.Gl;
        _font = font;
        _atlas = font.Upload(gl);
        _maxQuads = maxQuads;
        _verts = new float[maxQuads * QuadFloats];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor;
            layout(location = 3) in vec4 aBox;   // position relative to the rectangle's center, half size
            layout(location = 4) in vec3 aShape; // corner radius, outline thickness, kind (0 rectangle, 1 text, 2 image)
            uniform vec2 uScreen;
            out vec2 vUv; out vec4 vColor; out vec4 vBox; out vec3 vShape;
            void main() {
                vUv = aUv; vColor = aColor; vBox = aBox; vShape = aShape;
                gl_Position = vec4(aPos / uScreen * vec2(2, -2) + vec2(-1, 1), 0, 1);
            }
            """, """
            #version 330 core
            in vec2 vUv; in vec4 vColor; in vec4 vBox; in vec3 vShape;
            uniform sampler2D uTex;
            out vec4 color;
            void main() {
                if (vShape.z < 0.5) {
                    vec2 q = abs(vBox.xy) - vBox.zw + vShape.x;
                    float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - vShape.x; // distance to the edge, negative inside
                    float a = clamp(0.5 - d, 0.0, 1.0);
                    if (vShape.y > 0.0) a *= clamp(0.5 + d + vShape.y, 0.0, 1.0);
                    color = vec4(vColor.rgb, vColor.a * a);
                } else if (vShape.z < 1.5) color = vec4(vColor.rgb, vColor.a * texture(uTex, vUv).r);
                else color = vColor * texture(uTex, vUv);
            }
            """);
        _uScreen = gl.GetUniformLocation(_program, "uScreen");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _verts, BufferUsageARB.StreamDraw); // allocates the storage
        uint[] sizes = [2, 2, 4, 4, 3];
        var offset = 0;
        for (uint a = 0; a < sizes.Length; a++)
        {
            gl.EnableVertexAttribArray(a);
            gl.VertexAttribPointer(a, (int)sizes[a], VertexAttribPointerType.Float, false, FloatsPerVertex * 4, offset * 4);
            offset += (int)sizes[a];
        }
        gl.BindVertexArray(0);
    }

    /// <summary>Draws <paramref name="list"/> into the current framebuffer of <paramref name="width"/>×<paramref name="height"/> pixels.</summary>
    public void Draw(DrawList list, int width, int height)
    {
        var quads = 0;
        var runs = 0;
        foreach (ref readonly var c in list.Commands)
        {
            // A rectangle draws with any texture bound; text and images need theirs.
            var texture = c.Kind switch { DrawKind.Text => _atlas, DrawKind.Image => c.Texture.Id, _ => 0u };
            if (runs == 0 || _runs[runs - 1].Clip != c.Clip || (texture != 0 && _runs[runs - 1].Texture != 0 && _runs[runs - 1].Texture != texture))
            {
                if (runs == _runs.Length) break;
                _runs[runs++] = (quads, 0, c.Clip, texture);
            }
            ref var run = ref _runs[runs - 1];
            if (texture != 0) run.Texture = texture;
            var before = quads;
            switch (c.Kind)
            {
                case DrawKind.Rect:
                    if (quads < _maxQuads) Box(quads++, c.Rect, 0, 0, 1, 1, c, 0, margin: 1);
                    break;
                case DrawKind.Image:
                    if (quads < _maxQuads) Box(quads++, c.Rect, 0, 1, 1, 0, c, 2, margin: 0); // textures are bottom row first
                    break;
                case DrawKind.Text:
                    var scale = c.Px / Font.BakedPx;
                    var baseline = c.Rect.Y + _font.Ascent(c.Face, c.Px);
                    float pen = 0;
                    foreach (var ch in list.TextOf(c))
                    {
                        if (!_font.Quad(c.Face, ch, ref pen, out var q) || ch == ' ' || quads >= _maxQuads) continue;
                        var glyph = new RectF(c.Rect.X + q.x0 * scale, baseline + q.y0 * scale, (q.x1 - q.x0) * scale, (q.y1 - q.y0) * scale);
                        Box(quads++, glyph, q.s0, q.t0, q.s1, q.t1, c, 1, margin: 0);
                    }
                    break;
            }
            run.Quads += quads - before;
        }
        if (quads == 0) return;

        _gl.Viewport(0, 0, (uint)width, (uint)height); // a render target drawn this frame left its own
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.UseProgram(_program);
        _gl.Uniform2(_uScreen, (float)width, height);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _verts.AsSpan(0, quads * QuadFloats));
        _gl.BindVertexArray(_vao);
        for (var r = 0; r < runs; r++)
        {
            ref readonly var run = ref _runs[r];
            var clip = run.Clip.Intersect(new RectF(0, 0, width, height));
            if (run.Quads == 0 || clip.IsEmpty) continue;
            int x0 = (int)MathF.Round(clip.X), y0 = (int)MathF.Round(clip.Y), x1 = (int)MathF.Round(clip.Right), y1 = (int)MathF.Round(clip.Bottom);
            if (x1 <= x0 || y1 <= y0) continue;
            _gl.Scissor(x0, height - y1, (uint)(x1 - x0), (uint)(y1 - y0));
            if (run.Texture != 0) _gl.BindTexture(TextureTarget.Texture2D, run.Texture);
            _gl.DrawArrays(PrimitiveType.Triangles, run.First * VerticesPerQuad, (uint)(run.Quads * VerticesPerQuad));
        }
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.ScissorTest);
    }

    /// <summary>One quad over <paramref name="rect"/>, grown by <paramref name="margin"/> pixels so smooth edges have room.</summary>
    private void Box(int quad, RectF rect, float u0, float v0, float u1, float v1, in DrawCommand c, float kind, float margin)
    {
        var v = _verts.AsSpan(quad * QuadFloats, QuadFloats);
        float x0 = rect.X - margin, y0 = rect.Y - margin, x1 = rect.Right + margin, y1 = rect.Bottom + margin;
        Vertex(v, 0, x0, y0, u0, v0, rect, c, kind); Vertex(v, 1, x1, y0, u1, v0, rect, c, kind); Vertex(v, 2, x1, y1, u1, v1, rect, c, kind);
        Vertex(v, 3, x0, y0, u0, v0, rect, c, kind); Vertex(v, 4, x1, y1, u1, v1, rect, c, kind); Vertex(v, 5, x0, y1, u0, v1, rect, c, kind);
    }

    private static void Vertex(Span<float> v, int i, float x, float y, float u, float t, RectF rect, in DrawCommand c, float kind)
    {
        var o = v.Slice(i * FloatsPerVertex, FloatsPerVertex);
        o[0] = x; o[1] = y; o[2] = u; o[3] = t;
        o[4] = c.Color.X; o[5] = c.Color.Y; o[6] = c.Color.Z; o[7] = c.Color.W;
        o[8] = x - rect.CenterX; o[9] = y - rect.CenterY; o[10] = rect.W / 2; o[11] = rect.H / 2;
        o[12] = c.Radius; o[13] = c.Stroke; o[14] = kind;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
