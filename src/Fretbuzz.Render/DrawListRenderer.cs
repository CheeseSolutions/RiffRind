using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// Draws a <see cref="DrawList"/> in its order with one shader: rectangles, outlines, shadows, lines and arcs are
/// computed per pixel (smooth edges without multisampling), text comes from the font atlas, images and icons from
/// their textures. Consecutive commands with the same clip rectangle and texture become one draw call. Buffers are
/// preallocated, and grow when a screen draws more than any before it.
/// </summary>
public sealed class DrawListRenderer : IDisposable
{
    private const int FloatsPerVertex = 19, VerticesPerQuad = 6, QuadFloats = FloatsPerVertex * VerticesPerQuad;
    // What the shader draws a quad as.
    private const float AsRect = 0, AsText = 1, AsImage = 2, AsMask = 3, AsArc = 4;
    private readonly GL _gl;
    private readonly Font _font;
    private readonly uint _program, _vao, _vbo, _atlas, _sized;
    private readonly int _uScreen;
    private float[] _verts;
    private int _maxQuads;
    private (int First, int Quads, RectF Clip, uint Texture)[] _runs = new (int, int, RectF, uint)[512];

    public DrawListRenderer(Renderer renderer, Font font, int maxQuads = 16384)
    {
        var gl = _gl = renderer.Gl;
        _font = font;
        _atlas = font.Upload(gl);
        _sized = font.Sized.Texture(gl);
        _maxQuads = maxQuads;
        _verts = new float[maxQuads * QuadFloats];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor;
            layout(location = 3) in vec4 aBox;   // position relative to the shape's centre (before turning), half size
            layout(location = 4) in vec4 aRadii; // corner radii: top left, top right, bottom right, bottom left (arc: middle angle, half its angle)
            layout(location = 5) in vec3 aShape; // outline thickness, kind (0 rectangle, 1 text, 2 image, 3 mask, 4 arc), soft edge
            uniform vec2 uScreen;
            out vec2 vUv; out vec4 vColor; out vec4 vBox; out vec4 vRadii; out vec3 vShape;
            void main() {
                vUv = aUv; vColor = aColor; vBox = aBox; vRadii = aRadii; vShape = aShape;
                gl_Position = vec4(aPos / uScreen * vec2(2, -2) + vec2(-1, 1), 0, 1);
            }
            """, """
            #version 330 core
            in vec2 vUv; in vec4 vColor; in vec4 vBox; in vec4 vRadii; in vec3 vShape;
            uniform sampler2D uTex;
            out vec4 color;
            void main() {
                float kind = vShape.y;
                if (kind > 0.5 && kind < 1.5) { color = vec4(vColor.rgb, vColor.a * texture(uTex, vUv).r); return; }
                float d; // distance to the shape's edge, negative inside
                if (kind > 3.5) {
                    // An arc: turned so that its middle points up, then mirrored: one end to measure to.
                    float t = 1.5707963 - vRadii.x;
                    vec2 p = vec2(vBox.x, -vBox.y);
                    p = vec2(cos(t) * p.x - sin(t) * p.y, sin(t) * p.x + cos(t) * p.y);
                    p.x = abs(p.x);
                    vec2 sc = vec2(sin(vRadii.y), cos(vRadii.y));
                    float ra = vBox.z - vShape.x * 0.5;
                    d = (sc.y * p.x > sc.x * p.y ? length(p - sc * ra) : abs(length(p) - ra)) - vShape.x * 0.5;
                    color = vec4(vColor.rgb, vColor.a * clamp(0.5 - d, 0.0, 1.0));
                    return;
                }
                vec2 side = step(0.0, vBox.xy);
                float r = mix(mix(vRadii.x, vRadii.y, side.x), mix(vRadii.w, vRadii.z, side.x), side.y);
                vec2 q = abs(vBox.xy) - vBox.zw + r;
                d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
                float a = vShape.z > 0.0 ? 1.0 - smoothstep(-vShape.z, vShape.z, d) : clamp(0.5 - d, 0.0, 1.0);
                if (kind < 0.5) {
                    if (vShape.x > 0.0) a *= clamp(0.5 + d + vShape.x, 0.0, 1.0);
                    color = vec4(vColor.rgb, vColor.a * a);
                }
                else if (kind < 2.5) color = vColor * texture(uTex, vUv) * vec4(1.0, 1.0, 1.0, a);
                else color = vec4(vColor.rgb, vColor.a * texture(uTex, vUv).r * a);
            }
            """);
        _uScreen = gl.GetUniformLocation(_program, "uScreen");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _verts, BufferUsageARB.StreamDraw); // allocates the storage
        uint[] sizes = [2, 2, 4, 4, 4, 3];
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
        var sized = _font.Sized;
        if (sized.Full) sized.Clear(); // sizes no longer shown make room; this frame's are drawn again
        foreach (ref readonly var c in list.Commands)
        {
            // Text at a whole size is drawn from glyphs made at that size, pixel for pixel.
            var px = (int)MathF.Round(c.Px);
            var exact = c.Kind == DrawKind.Text && px is >= 4 and <= SizedGlyphs.MaxPx && MathF.Abs(c.Px - px) < 0.01f && !sized.Full;
            // Shapes draw with any texture bound; text, images and masks need theirs.
            var texture = c.Kind switch { DrawKind.Text => exact ? _sized : _atlas, DrawKind.Image or DrawKind.Mask => c.Texture.Id, _ => 0u };
            if (runs == 0 || _runs[runs - 1].Clip != c.Clip || (texture != 0 && _runs[runs - 1].Texture != 0 && _runs[runs - 1].Texture != texture))
            {
                if (runs == _runs.Length) Array.Resize(ref _runs, runs * 2);
                _runs[runs++] = (quads, 0, c.Clip, texture);
            }
            // (Room for this command, grown before a reference into the runs is taken.)
            var needs = c.Kind == DrawKind.Text ? c.TextLength : 1;
            if (quads + needs > _maxQuads) Grow(quads + needs);
            ref var run = ref _runs[runs - 1];
            if (texture != 0) run.Texture = texture;
            var before = quads;
            switch (c.Kind)
            {
                case DrawKind.Rect:
                    Box(quads++, c.Rect, 0, 0, 1, 1, c, AsRect, margin: 1 + c.Soft);
                    break;
                case DrawKind.Arc:
                    Box(quads++, c.Rect, 0, 0, 1, 1, c, AsArc, margin: 1);
                    break;
                case DrawKind.Image:
                case DrawKind.Mask:
                    // (Textures are bottom row first; a part is given from the top left.)
                    Box(quads++, c.Rect, c.Uv.X, 1 - c.Uv.Y, c.Uv.Right, 1 - c.Uv.Bottom, c, c.Kind == DrawKind.Image ? AsImage : AsMask, margin: 0);
                    break;
                case DrawKind.Text:
                    var scale = c.Px / Font.BakedPx;
                    var baseline = c.Rect.Y + _font.Ascent(c.Face, c.Px);
                    float pen = 0;
                    var tracked = 0f;
                    var line = MathF.Round(baseline);
                    foreach (var ch in list.TextOf(c))
                    {
                        var at = c.Rect.X + tracked;
                        tracked += c.Tracking;
                        var penBefore = pen;
                        if (!_font.Quad(c.Face, ch, ref pen, out var q) || ch == ' ') continue;
                        if (exact)
                        {
                            // Where the pen is, to a part of a pixel: the glyph made for that part, on whole pixels.
                            var x = at + penBefore * scale;
                            var whole = MathF.Floor(x);
                            var bin = (int)((x - whole) * SizedGlyphs.Bins + 0.5f);
                            if (bin == SizedGlyphs.Bins) { bin = 0; whole += 1; }
                            if (!sized.TryGet(_font.SizedFont(c.Face, ch), ch, px, bin, out var g) || g.W == 0) continue;
                            const float texel = 1f / SizedGlyphs.Size;
                            Box(quads++, new RectF(whole + g.Left, line + g.Top, g.W, g.H), g.X * texel, g.Y * texel, (g.X + g.W) * texel, (g.Y + g.H) * texel, c, AsText, margin: 0);
                            continue;
                        }
                        var glyph = new RectF(at + q.x0 * scale, baseline + q.y0 * scale, (q.x1 - q.x0) * scale, (q.y1 - q.y0) * scale);
                        Box(quads++, glyph, q.s0, q.t0, q.s1, q.t1, c, AsText, margin: 0);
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
        sized.Upload(); // the glyphs this frame was the first to need
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        if (_stored != _maxQuads)
        {
            // The list outgrew the buffer on the card: a new one of the new size.
            _gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _verts, BufferUsageARB.StreamDraw);
            _stored = _maxQuads;
        }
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

    private int _stored;

    /// <summary>Room for at least <paramref name="quads"/> quads (a screen that draws more than any before it).</summary>
    private void Grow(int quads)
    {
        _maxQuads = Math.Max(quads, _maxQuads * 2);
        Array.Resize(ref _verts, _maxQuads * QuadFloats);
    }

    /// <summary>
    /// One quad over <paramref name="rect"/>, grown by <paramref name="margin"/> pixels so smooth and soft edges
    /// have room, and turned by the command's rotation.
    /// </summary>
    private void Box(int quad, RectF rect, float u0, float v0, float u1, float v1, in DrawCommand c, float kind, float margin)
    {
        var v = _verts.AsSpan(quad * QuadFloats, QuadFloats);
        float hw = rect.W / 2 + margin, hh = rect.H / 2 + margin;
        Vertex(v, 0, -hw, -hh, u0, v0, rect, c, kind); Vertex(v, 1, hw, -hh, u1, v0, rect, c, kind); Vertex(v, 2, hw, hh, u1, v1, rect, c, kind);
        Vertex(v, 3, -hw, -hh, u0, v0, rect, c, kind); Vertex(v, 4, hw, hh, u1, v1, rect, c, kind); Vertex(v, 5, -hw, hh, u0, v1, rect, c, kind);
    }

    /// <summary>A corner at (<paramref name="lx"/>, <paramref name="ly"/>) from the rectangle's centre, before turning.</summary>
    private static void Vertex(Span<float> v, int i, float lx, float ly, float u, float t, RectF rect, in DrawCommand c, float kind)
    {
        var o = v.Slice(i * FloatsPerVertex, FloatsPerVertex);
        float x = lx, y = ly;
        if (c.Rotation != 0)
        {
            var (sin, cos) = MathF.SinCos(c.Rotation);
            (x, y) = (lx * cos - ly * sin, lx * sin + ly * cos);
        }
        o[0] = rect.CenterX + x; o[1] = rect.CenterY + y; o[2] = u; o[3] = t;
        // A gradient: the first colour at the top (or left), the second at the bottom (or right).
        var color = (c.Sideways ? lx : ly) < 0 ? c.Color : c.Color2;
        o[4] = color.X; o[5] = color.Y; o[6] = color.Z; o[7] = color.W;
        o[8] = lx; o[9] = ly; o[10] = rect.W / 2; o[11] = rect.H / 2;
        if (kind == AsArc)
        {
            const float radians = MathF.PI / 180;
            o[12] = (c.FromAngle + c.ToAngle) / 2 * radians; o[13] = (c.ToAngle - c.FromAngle) / 2 * radians; o[14] = o[15] = 0;
        }
        else { o[12] = c.Corners.TopLeft; o[13] = c.Corners.TopRight; o[14] = c.Corners.BottomRight; o[15] = c.Corners.BottomLeft; }
        o[16] = c.Stroke; o[17] = kind; o[18] = c.Soft;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
