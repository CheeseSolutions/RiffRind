using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// One smooth translucent body made of rounded segments that melt into each other where they meet (a hand: its
/// fingers grow out of the palm, the joints have no seams). Unlike <see cref="CapsuleBatch"/>, which draws each
/// segment as its own mesh, the body is one surface: for every pixel inside the body's bounds the shader walks along
/// the line of sight to the surface of the blended segments (a distance field). Each segment's ends have their own
/// radius and opacity, so a body can fade out (toward a wrist). Outlines are more opaque than faces (a rim).
/// Draw it after everything else in the picture: it goes over all of it, whatever is in front (a ghost seen through things).
/// Fill per frame, then <see cref="Draw"/>; nothing allocates.
/// </summary>
public sealed class BodyBatch : IDisposable
{
    /// <summary>The most segments a body can have (the shader's arrays).</summary>
    public const int MaxSegments = 32;
    private readonly GL _gl;
    private readonly uint _program, _vao;
    private readonly int _uCount, _uA, _uB, _uAlpha, _uNail, _uViewProj, _uInverse, _uEye, _uLight, _uBounds, _uColor, _uBlend, _uFog, _uFogColor, _uRim, _uPixel;
    private readonly float[] _a = new float[MaxSegments * 4], _b = new float[MaxSegments * 4], _alpha = new float[MaxSegments * 4], _nail = new float[MaxSegments * 4];
    private Vector3 _min, _max;
    private int _count;

    public BodyBatch(Renderer renderer)
    {
        var gl = _gl = renderer.Gl;
        _program = Shaders.Program(gl, """
            #version 330 core
            out vec2 vNdc;
            void main() {
                // One triangle over the whole picture.
                vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)) * 2.0 - 1.0;
                vNdc = p;
                gl_Position = vec4(p, 0.0, 1.0);
            }
            """, """
            #version 330 core
            const int MAX = 32;
            in vec2 vNdc;
            uniform int uCount;
            uniform vec4 uA[MAX];     // xyz, radius
            uniform vec4 uB[MAX];
            uniform vec4 uAlpha[MAX]; // opacity at a and at b, a skin crease around a and around b
            uniform vec4 uNail[MAX];  // where the segment's nail faces (its end half), and whether it has one
            uniform mat4 uViewProj; uniform mat4 uInverse;
            uniform vec3 uEye; uniform vec3 uLight; uniform vec4 uBounds; // a sphere around the body
            uniform vec4 uColor; uniform float uBlend; uniform vec2 uFog; uniform vec3 uFogColor; uniform vec2 uRim;
            uniform float uPixel; // a pixel's width per unit of distance
            out vec4 color;

            // The distance to segment i (its radius runs from one end's to the other's), and where along it.
            float segment(vec3 p, int i, out float h) {
                vec3 a = uA[i].xyz, ba = uB[i].xyz - a, pa = p - a;
                float l2 = dot(ba, ba);
                h = l2 > 1e-8 ? clamp(dot(pa, ba) / l2, 0.0, 1.0) : 0.0;
                return length(pa - ba * h) - mix(uA[i].w, uB[i].w, h);
            }
            // The smaller of two distances, rounded where they are close: surfaces that meet melt together.
            float blend(float a, float b) {
                float h = max(uBlend - abs(a - b), 0.0) / uBlend;
                return min(a, b) - h * h * uBlend * 0.25;
            }
            float body(vec3 p) {
                float d = 1e9, h;
                for (int i = 0; i < uCount; i++) d = blend(d, segment(p, i, h));
                return d;
            }
            void main() {
                vec4 far = uInverse * vec4(vNdc, 1.0, 1.0);
                vec3 ray = normalize(far.xyz / far.w - uEye);
                vec3 oc = uEye - uBounds.xyz;
                float b = dot(oc, ray), disc = b * b - (dot(oc, oc) - uBounds.w * uBounds.w);
                if (disc < 0.0) discard;
                float s = sqrt(disc), t = max(-b - s, 0.05), end = -b + s;
                if (end <= 0.0) discard;
                // Walk to the surface; remember the closest pass for the pixels at the outline (a soft edge).
                float nearest = 1e9, nearestT = t;
                bool hit = false;
                for (int i = 0; i < 64; i++) {
                    float d = body(uEye + ray * t);
                    if (d / t < nearest) { nearest = d / t; nearestT = t; }
                    if (d < 0.0008 * t) { hit = true; break; }
                    t += d * 0.9;
                    if (t > end) break;
                }
                float cover = hit ? 1.0 : clamp(1.0 - nearest / uPixel, 0.0, 1.0);
                if (cover <= 0.0) discard;
                if (!hit) t = nearestT;
                vec3 p = uEye + ray * t;
                float e = 0.002 * t;
                vec2 k = vec2(1.0, -1.0);
                vec3 n = normalize(k.xyy * body(p + k.xyy * e) + k.yyx * body(p + k.yyx * e) + k.yxy * body(p + k.yxy * e) + k.xxx * body(p + k.xxx * e));
                // The opacity of the segments nearest to the point.
                float sum = 0.0, weight = 0.0, closest = 1e9, at = 0.0;
                int owner = 0;
                for (int i = 0; i < uCount; i++) {
                    float h, d = segment(p, i, h);
                    float w = exp(-max(d, 0.0) / (uBlend * 0.5));
                    sum += w * mix(uAlpha[i].x, uAlpha[i].y, h);
                    weight += w;
                    if (d < closest) { closest = d; owner = i; at = h; }
                }
                float opacity = weight > 0.0 ? sum / weight : 0.0;
                // Skin: a crease around a joint (two fine lines), and a nail on the far half of a fingertip's back.
                float along = length(uB[owner].xyz - uA[owner].xyz);
                float thick = mix(uA[owner].w, uB[owner].w, at);
                float fromA = at * along / thick, fromB = (1.0 - at) * along / thick;
                float crease = uAlpha[owner].z * (1.0 - smoothstep(0.03, 0.09, abs(fromA - 0.08))) + uAlpha[owner].z * 0.6 * (1.0 - smoothstep(0.03, 0.08, abs(fromA - 0.3)))
                    + uAlpha[owner].w * (1.0 - smoothstep(0.03, 0.09, abs(fromB - 0.08))) + uAlpha[owner].w * 0.6 * (1.0 - smoothstep(0.03, 0.08, abs(fromB - 0.3)));
                crease = clamp(crease, 0.0, 1.0);
                float nail = uNail[owner].w * smoothstep(0.5, 0.62, dot(n, uNail[owner].xyz)) * smoothstep(0.5, 0.58, at);
                float facing = max(dot(n, -ray), 0.0);
                float rim = pow(1.0 - facing, uRim.y);
                float l = 0.5 + 0.5 * max(dot(n, uLight), 0.0);
                float fog = clamp((-p.z - uFog.x) / max(uFog.y - uFog.x, 0.001), 0.0, 1.0);
                float a = clamp(uColor.a * opacity * (1.0 + uRim.x * rim + 0.9 * crease + 1.3 * nail), 0.0, 1.0) * cover * (1.0 - fog * 0.6);
                if (a < 0.003) discard;
                vec3 skin = mix(uColor.rgb * (1.0 - 0.55 * crease), vec3(1.0, 0.93, 0.9), nail * 0.8);
                color = vec4(mix(skin * l + rim * 0.2 + nail * 0.12, uFogColor, fog), a);
                vec4 clip = uViewProj * vec4(p, 1.0);
                gl_FragDepth = clamp(clip.z / clip.w * 0.5 + 0.5, 0.0, 1.0);
            }
            """);
        int U(string name) => gl.GetUniformLocation(_program, name);
        _uCount = U("uCount"); _uA = U("uA"); _uB = U("uB"); _uAlpha = U("uAlpha"); _uNail = U("uNail");
        _uViewProj = U("uViewProj"); _uInverse = U("uInverse"); _uEye = U("uEye"); _uLight = U("uLight");
        _uBounds = U("uBounds"); _uColor = U("uColor"); _uBlend = U("uBlend"); _uFog = U("uFog");
        _uFogColor = U("uFogColor"); _uRim = U("uRim"); _uPixel = U("uPixel");
        _vao = gl.GenVertexArray();
    }

    public int Count => _count;
    public void Clear() => _count = 0;

    /// <summary>
    /// A segment from <paramref name="a"/> to <paramref name="b"/>; the opacities multiply the body's. Skin: a crease
    /// around the segment near <paramref name="a"/> or <paramref name="b"/> (a joint), and a nail on the far half's
    /// side facing <paramref name="nail"/> (a unit vector; none by default).
    /// </summary>
    public void Add(Vector3 a, float radiusA, Vector3 b, float radiusB, float opacityA = 1, float opacityB = 1,
        bool creaseA = false, bool creaseB = false, Vector3 nail = default)
    {
        if (_count >= MaxSegments) return;
        var i = _count++;
        _a[i * 4] = a.X; _a[i * 4 + 1] = a.Y; _a[i * 4 + 2] = a.Z; _a[i * 4 + 3] = radiusA;
        _b[i * 4] = b.X; _b[i * 4 + 1] = b.Y; _b[i * 4 + 2] = b.Z; _b[i * 4 + 3] = radiusB;
        _alpha[i * 4] = opacityA; _alpha[i * 4 + 1] = opacityB; _alpha[i * 4 + 2] = creaseA ? 1 : 0; _alpha[i * 4 + 3] = creaseB ? 1 : 0;
        _nail[i * 4] = nail.X; _nail[i * 4 + 1] = nail.Y; _nail[i * 4 + 2] = nail.Z; _nail[i * 4 + 3] = nail == default ? 0 : 1;
        Vector3 lowA = a - new Vector3(radiusA), highA = a + new Vector3(radiusA), lowB = b - new Vector3(radiusB), highB = b + new Vector3(radiusB);
        _min = i == 0 ? Vector3.Min(lowA, lowB) : Vector3.Min(_min, Vector3.Min(lowA, lowB));
        _max = i == 0 ? Vector3.Max(highA, highB) : Vector3.Max(_max, Vector3.Max(highA, highB));
    }

    /// <summary>
    /// Stretches the body's segments along x by <paramref name="factor"/> about <paramref name="centre"/> (their
    /// radii stay): a body posed in a squeezed space put back into the picture's.
    /// </summary>
    public void StretchX(float centre, float factor)
    {
        for (var i = 0; i < _count; i++)
        {
            _a[i * 4] = centre + (_a[i * 4] - centre) * factor;
            _b[i * 4] = centre + (_b[i * 4] - centre) * factor;
            Vector3 a = new(_a[i * 4], _a[i * 4 + 1], _a[i * 4 + 2]), b = new(_b[i * 4], _b[i * 4 + 1], _b[i * 4 + 2]);
            float ra = _a[i * 4 + 3], rb = _b[i * 4 + 3];
            Vector3 low = Vector3.Min(a - new Vector3(ra), b - new Vector3(rb)), high = Vector3.Max(a + new Vector3(ra), b + new Vector3(rb));
            (_min, _max) = i == 0 ? (low, high) : (Vector3.Min(_min, low), Vector3.Max(_max, high));
        }
    }

    /// <summary>
    /// Draws the body in <paramref name="color"/> (its alpha: how opaque its faces are). <paramref name="blend"/>:
    /// how far apart surfaces start to melt together; <paramref name="rim"/>: how much more opaque the outline is.
    /// <paramref name="height"/>: the picture's height in pixels, <paramref name="fov"/>: the camera's vertical field of view.
    /// </summary>
    public void Draw(Matrix4x4 viewProj, Vector3 eye, Vector3 light, Vector4 color, float blend, int height, float fov,
        float fogStart, float fogEnd, Vector3 fogColor, float rim = 1.4f)
    {
        if (_count == 0 || !Matrix4x4.Invert(viewProj, out var inverse)) return;
        var center = (_min + _max) / 2;
        var radius = (_max - _min).Length() / 2 + blend;
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Always);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.Uniform1(_uCount, _count);
        _gl.Uniform4(_uA, (uint)_count, in _a[0]);
        _gl.Uniform4(_uB, (uint)_count, in _b[0]);
        _gl.Uniform4(_uAlpha, (uint)_count, in _alpha[0]);
        _gl.Uniform4(_uNail, (uint)_count, in _nail[0]);
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11);
        _gl.UniformMatrix4(_uInverse, 1, false, in inverse.M11);
        _gl.Uniform3(_uEye, eye.X, eye.Y, eye.Z);
        _gl.Uniform3(_uLight, light.X, light.Y, light.Z);
        _gl.Uniform4(_uBounds, center.X, center.Y, center.Z, radius);
        _gl.Uniform4(_uColor, color.X, color.Y, color.Z, color.W);
        _gl.Uniform1(_uBlend, MathF.Max(blend, 1e-4f));
        _gl.Uniform2(_uFog, fogStart, fogEnd);
        _gl.Uniform3(_uFogColor, fogColor.X, fogColor.Y, fogColor.Z);
        _gl.Uniform2(_uRim, rim, 2.2f);
        _gl.Uniform1(_uPixel, 2 * MathF.Tan(fov / 2) / Math.Max(1, height));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.Disable(EnableCap.DepthTest);
    }

    public void Dispose()
    {
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
