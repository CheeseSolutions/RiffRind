using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// One smooth translucent body made of rounded parts that melt into each other where they meet (a hand: its
/// fingers grow out of the palm, the joints have no seams). Unlike <see cref="CapsuleBatch"/>, which draws each
/// segment as its own mesh, the body is one surface: for every pixel inside the body's bounds the shader walks along
/// the line of sight to the surface of the blended parts (a distance field).
/// <list type="bullet">
/// <item>A part is a bone (<see cref="Add"/>: a round cone, each end with its own radius and opacity, so a body can
/// fade out toward a wrist; broader than deep if asked, and waisted between its joints) or a slab
/// (<see cref="AddSlab"/>: a rounded triangle, for a palm).</item>
/// <item>Parts belong to groups. Group 0 is the trunk (a palm); every other group (a finger) melts into the trunk
/// and into itself, but only touches other groups: two fingers side by side stay two fingers.</item>
/// <item>The whole body can be stretched along x (<see cref="Stretch"/>): parts are given in the squeezed space, the
/// picture shows them wider, thickness and all.</item>
/// </list>
/// Outlines are more opaque than faces (a rim).
/// Draw it after everything else in the picture: it goes over all of it, whatever is in front (a ghost seen through things).
/// Fill per frame, then <see cref="Draw"/>; nothing allocates.
/// </summary>
public sealed class BodyBatch : IDisposable
{
    /// <summary>The most parts a body can have (the shader's arrays), and the most groups.</summary>
    public const int MaxSegments = 32, MaxGroups = 8;
    private readonly GL _gl;
    private readonly uint _program, _vao;
    private readonly int _uCount, _uA, _uB, _uAlpha, _uNail, _uSide, _uShape, _uViewProj, _uInverse, _uEye, _uBounds, _uColor, _uBlend, _uRim, _uPixel, _uStretch;
    private readonly Lighting _lighting;
    private readonly float[] _a = new float[MaxSegments * 4], _b = new float[MaxSegments * 4], _alpha = new float[MaxSegments * 4], _nail = new float[MaxSegments * 4];
    private readonly float[] _side = new float[MaxSegments * 4], _shape = new float[MaxSegments * 4];
    private Vector3 _min, _max;
    private int _count;
    private float _stretchCentre, _stretch = 1, _steep = 1;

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
            """, "#version 330 core\n" + Lighting.Glsl + """
            const int MAX = 32;
            const int GROUPS = 8;
            in vec2 vNdc;
            uniform int uCount;
            uniform vec4 uA[MAX];     // xyz, radius (a slab: its first corner, and its half thickness)
            uniform vec4 uB[MAX];
            uniform vec4 uAlpha[MAX]; // opacity at a and at b, a skin crease around a and around b
            uniform vec4 uNail[MAX];  // where the segment's nail faces (its end half), and whether it has one
            uniform vec4 uSide[MAX];  // the direction a bone is broader in, and by how much (1 - depth / breadth); a slab's third corner
            uniform vec4 uShape[MAX]; // group, waist, -, kind (0 a bone, 1 a slab)
            uniform mat4 uViewProj; uniform mat4 uInverse;
            uniform vec3 uEye; uniform vec4 uBounds; // a sphere around the body
            uniform vec4 uColor; uniform vec3 uBlend; uniform vec2 uRim; // blend: within a group, within the trunk, a group into the trunk
            uniform float uPixel; // a pixel's width per unit of distance
            uniform vec3 uStretch; // along x: about this centre, by one over this; and how far a step of the walk goes
            out vec4 color;

            // The distance to bone i, a round cone (its radius runs from one end's to the other's), and where along it.
            float bone(vec3 p, int i, out float h) {
                vec3 a = uA[i].xyz, ba = uB[i].xyz - a, pa = p - a;
                // Broader than deep: the space is squeezed along the bone's side.
                pa -= uSide[i].xyz * (dot(pa, uSide[i].xyz) * uSide[i].w);
                float r1 = uA[i].w, r2 = uB[i].w;
                float l2 = dot(ba, ba), rr = r1 - r2, a2 = l2 - rr * rr;
                if (l2 < 1e-8 || a2 <= 0.0) { h = 0.0; return min(length(pa) - r1, length(pa - ba) - r2); }
                float il2 = 1.0 / l2, y = dot(pa, ba), z = y - l2;
                h = clamp(y * il2, 0.0, 1.0);
                vec3 x = pa * l2 - ba * y;
                float x2 = dot(x, x), y2 = y * y * l2, z2 = z * z * l2, k = sign(rr) * rr * rr * x2;
                float d = sign(z) * a2 * z2 > k ? sqrt(x2 + z2) * il2 - r2
                    : sign(y) * a2 * y2 < k ? sqrt(x2 + y2) * il2 - r1
                    : (sqrt(x2 * a2 * il2) + y * rr) * il2 - r1;
                // Waisted between its joints.
                return d + uShape[i].y * mix(r1, r2, h) * 4.0 * h * (1.0 - h);
            }
            // The distance to slab i: a triangle with a thickness.
            float slab(vec3 p, int i) {
                vec3 a = uA[i].xyz, b = uB[i].xyz, c = uSide[i].xyz;
                vec3 ba = b - a, pa = p - a, cb = c - b, pb = p - b, ac = a - c, pc = p - c, n = cross(ba, ac);
                float d2 = sign(dot(cross(ba, n), pa)) + sign(dot(cross(cb, n), pb)) + sign(dot(cross(ac, n), pc)) < 2.0
                    ? min(min(dot(ba * clamp(dot(ba, pa) / dot(ba, ba), 0.0, 1.0) - pa, ba * clamp(dot(ba, pa) / dot(ba, ba), 0.0, 1.0) - pa),
                              dot(cb * clamp(dot(cb, pb) / dot(cb, cb), 0.0, 1.0) - pb, cb * clamp(dot(cb, pb) / dot(cb, cb), 0.0, 1.0) - pb)),
                          dot(ac * clamp(dot(ac, pc) / dot(ac, ac), 0.0, 1.0) - pc, ac * clamp(dot(ac, pc) / dot(ac, ac), 0.0, 1.0) - pc))
                    : dot(n, pa) * dot(n, pa) / dot(n, n);
                return sqrt(d2) - uA[i].w;
            }
            float part(vec3 p, int i, out float h) {
                if (uShape[i].w > 0.5) { h = 0.0; return slab(p, i); }
                return bone(p, i, h);
            }
            // The smaller of two distances, rounded where they are close: surfaces that meet melt together.
            float blend(float a, float b, float k) {
                float h = max(k - abs(a - b), 0.0) / k;
                return min(a, b) - h * h * k * 0.25;
            }
            // Into the space the parts are given in (squeezed along x).
            vec3 squeezed(vec3 q) { return vec3(uStretch.x + (q.x - uStretch.x) * uStretch.y, q.y, q.z); }
            float body(vec3 q) {
                vec3 p = squeezed(q);
                float g[GROUPS];
                for (int k = 0; k < GROUPS; k++) g[k] = 1e9;
                float h;
                for (int i = 0; i < uCount; i++) {
                    int k = int(uShape[i].x);
                    g[k] = blend(g[k], part(p, i, h), k == 0 ? uBlend.y : uBlend.x);
                }
                // Each group melts into the trunk; between themselves they only touch.
                float d = g[0];
                for (int k = 1; k < GROUPS; k++) d = min(d, blend(g[0], g[k], uBlend.z));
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
                    t += d * uStretch.z;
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
                    float h, d = part(squeezed(p), i, h);
                    float w = exp(-max(d, 0.0) / (uBlend.z * 0.5));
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
                // (A nail's shape: narrower than the finger, its base curved, further back in the middle than at the
                // sides. Drawn as a plate a little lighter than the skin: on a fingertip drawn solid it is still a nail.)
                float onBack = dot(n, uNail[owner].xyz);
                float nailBase = 0.5 + 0.22 * (1.0 - smoothstep(0.72, 1.0, onBack));
                float nail = uNail[owner].w * smoothstep(0.72, 0.8, onBack) * smoothstep(nailBase, nailBase + 0.06, at);
                float facing = max(dot(n, -ray), 0.0);
                float rim = pow(1.0 - facing, uRim.y);
                float l = Diffuse(n, 0.5, 0.5);
                float fog = Fog(-p.z);
                float a = clamp(uColor.a * opacity * (1.0 + uRim.x * rim + 0.9 * crease + 1.3 * nail), 0.0, 1.0) * cover * Faded(fog);
                if (a < 0.003) discard;
                vec3 skin = mix(uColor.rgb * (1.0 - 0.55 * crease), vec3(1.0, 0.93, 0.9), nail * 0.5);
                color = vec4(mix(skin * l + rim * 0.2 + nail * 0.05, uFogColor, fog), a);
                vec4 clip = uViewProj * vec4(p, 1.0);
                gl_FragDepth = clamp(clip.z / clip.w * 0.5 + 0.5, 0.0, 1.0);
            }
            """);
        int U(string name) => gl.GetUniformLocation(_program, name);
        _uCount = U("uCount"); _uA = U("uA"); _uB = U("uB"); _uAlpha = U("uAlpha"); _uNail = U("uNail");
        _uSide = U("uSide"); _uShape = U("uShape"); _uStretch = U("uStretch");
        _uViewProj = U("uViewProj"); _uInverse = U("uInverse"); _uEye = U("uEye");
        _uBounds = U("uBounds"); _uColor = U("uColor"); _uBlend = U("uBlend");
        _lighting = new Lighting(gl, _program); _uRim = U("uRim"); _uPixel = U("uPixel");
        _vao = gl.GenVertexArray();
    }

    public int Count => _count;
    public void Clear() => (_count, _stretch, _stretchCentre, _steep) = (0, 1, 0, 1);

    /// <summary>
    /// A bone from <paramref name="a"/> to <paramref name="b"/>; the opacities multiply the body's. Skin: a crease
    /// around the segment near <paramref name="a"/> or <paramref name="b"/> (a joint), and a nail on the far half's
    /// side facing <paramref name="nail"/> (a unit vector; none by default). <paramref name="group"/>: see the class.
    /// The radii are half its depth; along <paramref name="side"/> (a unit vector square to the bone) it is
    /// <paramref name="broad"/> times as wide. <paramref name="waist"/>: how much thinner than its ends its middle is
    /// (a share of the radius).
    /// </summary>
    public void Add(Vector3 a, float radiusA, Vector3 b, float radiusB, float opacityA = 1, float opacityB = 1,
        bool creaseA = false, bool creaseB = false, Vector3 nail = default, int group = 0, Vector3 side = default, float broad = 1, float waist = 0)
    {
        if (_count >= MaxSegments) return;
        var i = _count++;
        _a[i * 4] = a.X; _a[i * 4 + 1] = a.Y; _a[i * 4 + 2] = a.Z; _a[i * 4 + 3] = radiusA;
        _b[i * 4] = b.X; _b[i * 4 + 1] = b.Y; _b[i * 4 + 2] = b.Z; _b[i * 4 + 3] = radiusB;
        _alpha[i * 4] = opacityA; _alpha[i * 4 + 1] = opacityB; _alpha[i * 4 + 2] = creaseA ? 1 : 0; _alpha[i * 4 + 3] = creaseB ? 1 : 0;
        _nail[i * 4] = nail.X; _nail[i * 4 + 1] = nail.Y; _nail[i * 4 + 2] = nail.Z; _nail[i * 4 + 3] = nail == default ? 0 : 1;
        // (Narrower than deep makes the field steeper than a distance: the walk takes shorter steps.)
        broad = side == default ? 1 : MathF.Max(broad, 0.5f);
        _steep = MathF.Max(_steep, 1 / broad);
        _side[i * 4] = side.X; _side[i * 4 + 1] = side.Y; _side[i * 4 + 2] = side.Z; _side[i * 4 + 3] = 1 - 1 / broad;
        _shape[i * 4] = Math.Clamp(group, 0, MaxGroups - 1); _shape[i * 4 + 1] = waist; _shape[i * 4 + 2] = 0; _shape[i * 4 + 3] = 0;
        Grow(i, a, radiusA * MathF.Max(broad, 1));
        Grow(i + 1, b, radiusB * MathF.Max(broad, 1));
    }

    /// <summary>A slab: the triangle <paramref name="a"/> <paramref name="b"/> <paramref name="c"/>, <paramref name="radius"/> thick either way and rounded.</summary>
    public void AddSlab(Vector3 a, Vector3 b, Vector3 c, float radius, float opacity = 1, int group = 0)
    {
        if (_count >= MaxSegments) return;
        var i = _count++;
        _a[i * 4] = a.X; _a[i * 4 + 1] = a.Y; _a[i * 4 + 2] = a.Z; _a[i * 4 + 3] = radius;
        _b[i * 4] = b.X; _b[i * 4 + 1] = b.Y; _b[i * 4 + 2] = b.Z; _b[i * 4 + 3] = radius;
        _side[i * 4] = c.X; _side[i * 4 + 1] = c.Y; _side[i * 4 + 2] = c.Z; _side[i * 4 + 3] = 0;
        _alpha[i * 4] = opacity; _alpha[i * 4 + 1] = opacity; _alpha[i * 4 + 2] = 0; _alpha[i * 4 + 3] = 0;
        _nail[i * 4] = 0; _nail[i * 4 + 1] = 0; _nail[i * 4 + 2] = 0; _nail[i * 4 + 3] = 0;
        _shape[i * 4] = Math.Clamp(group, 0, MaxGroups - 1); _shape[i * 4 + 1] = 0; _shape[i * 4 + 2] = 0; _shape[i * 4 + 3] = 1;
        Grow(i, a, radius);
        Grow(i + 1, b, radius);
        Grow(i + 1, c, radius);
    }

    private void Grow(int i, Vector3 at, float radius)
    {
        Vector3 low = at - new Vector3(radius), high = at + new Vector3(radius);
        (_min, _max) = i == 0 ? (low, high) : (Vector3.Min(_min, low), Vector3.Max(_max, high));
    }

    /// <summary>
    /// The picture shows the body <paramref name="factor"/> times as wide along x about <paramref name="centre"/>
    /// as its parts say: a body posed in a squeezed space, put back into the picture's whole (its thickness too, so
    /// its proportions stay).
    /// </summary>
    public void Stretch(float centre, float factor) => (_stretchCentre, _stretch) = (centre, MathF.Max(factor, 1e-3f));

    /// <summary>
    /// Draws the body in <paramref name="color"/> (its alpha: how opaque its faces are). <paramref name="blend"/>:
    /// how far apart a group's surface and the trunk's start to melt together (a group's own parts: at
    /// <paramref name="within"/> of that, the trunk's: at <paramref name="trunk"/> of it); <paramref name="rim"/>: how much more opaque the outline is.
    /// <paramref name="height"/>: the picture's height in pixels, <paramref name="fov"/>: the camera's vertical field of view.
    /// The body is drawn over the picture whatever is in front of it. <paramref name="leaveDepth"/>: afterwards the
    /// depth buffer holds the body's surface alone (nearest everywhere else), so that what is drawn next with a depth
    /// test shows only on the body, and only where it is in front of it (strings a fingertip reaches behind).
    /// </summary>
    public void Draw(Matrix4x4 viewProj, Vector3 eye, Vector3 light, Vector4 color, float blend, int height, float fov,
        float fogStart, float fogEnd, Vector3 fogColor, float rim = 1.4f, float within = 1, float trunk = 1, bool leaveDepth = false)
    {
        if (_count == 0 || !Matrix4x4.Invert(viewProj, out var inverse)) return;
        Vector3 min = _min with { X = _stretchCentre + (_min.X - _stretchCentre) * _stretch }, max = _max with { X = _stretchCentre + (_max.X - _stretchCentre) * _stretch };
        var center = (min + max) / 2;
        var radius = (max - min).Length() / 2 + blend * MathF.Max(1, MathF.Max(within, trunk)) * MathF.Max(1, _stretch);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Always);
        _gl.DepthMask(leaveDepth);
        if (leaveDepth)
        {
            _gl.ClearDepth(0);
            _gl.Clear(ClearBufferMask.DepthBufferBit);
            _gl.ClearDepth(1);
        }
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.Uniform1(_uCount, _count);
        _gl.Uniform4(_uA, (uint)_count, in _a[0]);
        _gl.Uniform4(_uB, (uint)_count, in _b[0]);
        _gl.Uniform4(_uAlpha, (uint)_count, in _alpha[0]);
        _gl.Uniform4(_uNail, (uint)_count, in _nail[0]);
        _gl.Uniform4(_uSide, (uint)_count, in _side[0]);
        _gl.Uniform4(_uShape, (uint)_count, in _shape[0]);
        _gl.Uniform3(_uStretch, _stretchCentre, 1 / _stretch, 0.9f * MathF.Min(1, _stretch) / _steep);
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11);
        _gl.UniformMatrix4(_uInverse, 1, false, in inverse.M11);
        _gl.Uniform3(_uEye, eye.X, eye.Y, eye.Z);
        _gl.Uniform4(_uBounds, center.X, center.Y, center.Z, radius);
        _gl.Uniform4(_uColor, color.X, color.Y, color.Z, color.W);
        blend = MathF.Max(blend, 1e-4f);
        _gl.Uniform3(_uBlend, MathF.Max(blend * within, 1e-4f), MathF.Max(blend * trunk, 1e-4f), blend);
        _lighting.Set(_gl, light, fogStart, fogEnd, fogColor);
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
