using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// What a box of <see cref="BoxBatch"/> is cut to. <see cref="Disc"/>: round across x and y (a coin standing up,
/// facing the camera); <see cref="FloorDisc"/>: round across x and z (lying flat). The edge is smoothed over a pixel.
/// <see cref="Rounded"/>: a box with its edges and corners rounded by <see cref="Surface.Radius"/> (as much as its
/// thinnest side allows), lit as the round thing it is. <see cref="RodX"/>, <see cref="RodY"/>, <see cref="RodZ"/>:
/// rounded across only, its two ends along that axis flat, so pieces laid end to end are one rod (a string, a fret wire).
/// <see cref="Soft"/> (standing, facing the camera) and <see cref="FloorSoft"/> (lying flat): no body, only a patch of
/// colour that fades out toward its edge, for shadows and for light (<see cref="Surface"/> says how).
/// <see cref="FloorStrip"/>: lying flat and fading out across x only, so strips laid end to end along z are one streak.
/// </summary>
public enum BoxShape { Box, Disc, FloorDisc, Rounded, Soft, FloorSoft, RodX, RodY, RodZ, FloorStrip }

/// <summary>What a box is made of, where that is more than a colour and a gloss: the detail is worked out per pixel
/// from where the pixel is in the world, and fades out where it would be finer than the picture.</summary>
public enum Material
{
    /// <summary>Only a colour and a gloss (<see cref="Surface.A"/>: how much darker it gets toward its two sides in x, for things
    /// that stand side by side with a narrow gap).</summary>
    Plain,
    /// <summary>Grain running along x and pores (<see cref="Surface.A"/>: how strong, 0..1).</summary>
    Wood,
    /// <summary>A rod along x wound with wire (<see cref="Surface.A"/>: windings per unit of length).</summary>
    Wound,
    /// <summary>Mother of pearl: a faint sheen that changes with the angle.</summary>
    Pearl,
    /// <summary>Felt: matt and a little uneven.</summary>
    Felt,
}

/// <summary>
/// A box's surface: what it is made of, how glossy (0 matt .. 1 a mirror's highlight), how round its edges are (world
/// units; <see cref="BoxShape.Rounded"/>), and the material's own amounts. For the soft shapes, all as shares (0..1) of the patch's shorter half side:
/// <paramref name="Radius"/> is how wide its fading edge is, <paramref name="A"/> how round its corners are (0 a
/// rectangle, 1 the ends of a pill), <paramref name="B"/> the width of a ring (0: filled).
/// </summary>
public readonly record struct Surface(Material Material = Material.Plain, float Gloss = 0, float Radius = 0, float A = 0, float B = 0);

/// <summary>How a batch of boxes is drawn. <see cref="Opaque"/>: writes depth. <see cref="Translucent"/>: blends over
/// what is there and only tests depth (draw after the opaque ones). <see cref="Light"/>: adds its colour to what is
/// there (glows, light falling on things): the order doesn't matter, and nothing gets darker.</summary>
public enum BoxPass { Opaque, Translucent, Light }

/// <summary>
/// Axis-aligned or skewed boxes drawn instanced in one call, in the scene's light (<see cref="Lighting"/>) and fog.
/// A box can be sheared along x and y over its depth (<c>skew</c>, <c>skewY</c>: offset per unit z), so boxes laid
/// end to end draw a continuous curve: slides, bends and vibrato tails; and along y over its width (<c>slopeY</c>:
/// offset per unit x), so a box lying across can tilt: a string pulled by a bend; and in depth over its height (<c>slopeZ</c>:
/// offset per unit y), so a box standing up can lean: a fret bar following a curved fretboard; and in depth over its width
/// (<c>slopeXZ</c>: offset per unit x): a string pressed down to the board. A box can also be cut round or rounded
/// (<see cref="BoxShape"/>) and be of a material (<see cref="Surface"/>).
/// Fill per frame, then <see cref="Draw"/>; buffers are preallocated.
/// </summary>
public sealed class BoxBatch : IDisposable
{
    // center xyz, shape; half xyz, radius; rgba; skew x, glow, skew y, slope y; slope z, slope z along x, material, gloss; the material's two amounts
    private const int Floats = 22;
    private readonly GL _gl;
    private readonly uint _program, _vao, _cube, _instances;
    private readonly int _uViewProj, _uPass;
    private readonly Lighting _lighting;
    private readonly float[] _data;
    private readonly int _max;
    private int _count;

    public BoxBatch(Renderer renderer, int maxBoxes = 32768)
    {
        var gl = _gl = renderer.Gl;
        _max = maxBoxes;
        _data = new float[maxBoxes * Floats];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec3 aPos;
            layout(location = 1) in vec3 aNormal;
            layout(location = 2) in vec4 iCenter;   // xyz, shape
            layout(location = 3) in vec4 iHalf;     // xyz, radius
            layout(location = 4) in vec4 iColor;
            layout(location = 5) in vec4 iSkewGlow; // x skew, glow, y skew, y slope along x
            layout(location = 6) in vec4 iSlope;    // z slope along y, z slope along x, material, gloss
            layout(location = 7) in vec2 iAmounts;  // the material's two amounts
            uniform mat4 uViewProj; uniform vec3 uEye;
            out vec3 vNormal; out vec4 vColor; out vec3 vWorld; out vec3 vLocal;
            flat out int vShape; flat out int vMaterial; flat out vec4 vHalf; flat out vec4 vSurface; // glow, gloss, the two amounts
            flat out vec3 vEyeLocal; flat out mat3 vToLocal;
            void main() {
                vShape = int(iCenter.w + 0.5);
                // The box's own space to the world's: sheared (the columns are where its x, y and z go).
                mat3 shear = mat3(vec3(1.0, iSkewGlow.w, iSlope.y), vec3(0.0, 1.0, iSlope.x), vec3(iSkewGlow.x, iSkewGlow.z, 1.0));
                vec3 world = iCenter.xyz + shear * (aPos * iHalf.xyz);
                gl_Position = uViewProj * vec4(world, 1.0);
                // (A soft shape is its one face that is looked at.)
                if ((vShape == 4 && aNormal.z < 0.5) || ((vShape == 5 || vShape == 9) && aNormal.y < 0.5)) gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
                vNormal = aNormal; vColor = iColor; vWorld = world; vLocal = aPos;
                vMaterial = int(iSlope.z + 0.5); vHalf = iHalf; vSurface = vec4(iSkewGlow.y, iSlope.w, iAmounts);
                vToLocal = mat3(1.0); vEyeLocal = vec3(0.0);
                if (vShape == 3 || (vShape >= 6 && vShape <= 8)) { vToLocal = inverse(shear); vEyeLocal = vToLocal * (uEye - iCenter.xyz); }
            }
            """, "#version 330 core\n" + Lighting.Glsl + """
            in vec3 vNormal; in vec4 vColor; in vec3 vWorld; in vec3 vLocal;
            flat in int vShape; flat in int vMaterial; flat in vec4 vHalf; flat in vec4 vSurface;
            flat in vec3 vEyeLocal; flat in mat3 vToLocal;
            uniform int uPass; // 0 opaque, 1 translucent, 2 light
            out vec4 color;

            float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
            float noise(vec2 p) {
                vec2 i = floor(p), f = fract(p);
                f = f * f * (3.0 - 2.0 * f);
                return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
            }
            float fbm(vec2 p) { return 0.5 * noise(p) + 0.3 * noise(p * 2.03 + 7.1) + 0.2 * noise(p * 4.1 + 3.3); }
            // How much of a detail `period` wide (in the units of `x`) the picture can show here: 1 all, 0 none.
            float shown(float x, float period) { return 1.0 - smoothstep(0.25, 0.7, fwidth(x) / period); }

            void main() {
                float cover = 1.0;
                vec3 n = normalize(vNormal);
                float glow = vSurface.x, gloss = vSurface.y;
                if (vShape == 1 || vShape == 2) {
                    // Round shapes: how much of the pixel lies inside the circle (smooth over one pixel).
                    vec2 p = vShape == 1 ? vLocal.xy : vLocal.xz;
                    float r = length(p);
                    cover = clamp((1.0 - r) / max(fwidth(r), 1e-4) + 0.5, 0.0, 1.0);
                } else if (vShape == 3 || (vShape >= 6 && vShape <= 8)) {
                    // A rounded box: the ray from the camera through this pixel, walked through the box's own space
                    // to the rounded surface (a distance field). Past it: nothing here.
                    vec3 q = vLocal * vHalf.xyz;
                    vec3 ray = normalize(q - vEyeLocal);
                    // (A rod isn't rounded along its length: that side counts as far inside.)
                    vec3 along = vShape == 6 ? vec3(1.0, 0.0, 0.0) : vShape == 7 ? vec3(0.0, 1.0, 0.0) : vShape == 8 ? vec3(0.0, 0.0, 1.0) : vec3(0.0);
                    vec3 sides = vHalf.xyz + along * 1e3;
                    float radius = min(vHalf.w, min(sides.x, min(sides.y, sides.z)));
                    vec3 inner = vHalf.xyz - radius + along * 1e3;
                    float pixel = max(length(fwidth(q)), 1e-5);
                    float t = 0.0, nearest = 1e9, reach = 2.0 * length(vHalf.xyz);
                    vec3 p = q, a = abs(p) - inner;
                    for (int i = 0; i < 20; i++) {
                        p = q + ray * t;
                        a = abs(p) - inner;
                        float d = length(max(a, 0.0)) + min(max(a.x, max(a.y, a.z)), 0.0) - radius;
                        nearest = min(nearest, d);
                        if (d < 0.2 * pixel || t > reach) break;
                        t += d;
                    }
                    cover = clamp(1.0 - nearest / pixel, 0.0, 1.0);
                    vec3 out3 = sign(p) * max(a, 0.0);
                    if (dot(out3, out3) > 1e-12) n = normalize(normalize(out3) * vToLocal);
                } else if (vShape == 4 || vShape == 5) {
                    // A soft patch: opaque in its middle, fading out over its edge; or only a ring of it.
                    vec2 size = vShape == 4 ? vHalf.xy : vHalf.xz;
                    vec2 p = (vShape == 4 ? vLocal.xy : vLocal.xz) * size;
                    float least = min(size.x, size.y);
                    float round = clamp(vSurface.z, 0.0, 1.0) * least, feather = max(vHalf.w * least, 1e-5);
                    vec2 a = abs(p) - (size - round);
                    float inside = -(length(max(a, 0.0)) + min(max(a.x, a.y), 0.0) - round);
                    cover = smoothstep(0.0, 1.0, clamp(inside / feather, 0.0, 1.0));
                    if (vSurface.w > 0.0) cover *= 1.0 - smoothstep(vSurface.w * least, vSurface.w * least + feather, inside);
                } else if (vShape == 9) {
                    cover = smoothstep(0.0, 1.0, clamp((1.0 - abs(vLocal.x)) / max(vHalf.w, 1e-3), 0.0, 1.0));
                }
                if (cover <= 0.0) discard;

                vec3 albedo = vColor.rgb;
                if (vMaterial == 0 && vSurface.z > 0.0 && (vShape == 0 || vShape == 3)) {
                    // Things standing side by side (a keyboard's keys): darker toward the sides, where little light gets in.
                    float fromSide = (1.0 - abs(vLocal.x)) * vHalf.x;
                    albedo *= 1.0 - vSurface.z * (1.0 - smoothstep(0.0, 0.035, fromSide));
                }
                if (vMaterial == 1) {
                    // Wood: grain along x, wandering a little, and fine dark pores.
                    float across = vWorld.z + vWorld.y;
                    vec2 g = vec2(vWorld.x * 1.3, across * 26.0);
                    float grain = fbm(g + 2.0 * fbm(g * vec2(0.6, 0.25)));
                    float pores = smoothstep(0.7, 0.92, noise(vec2(vWorld.x * 7.0, across * 150.0)));
                    float fine = shown(across, 1.0 / 26.0), finer = shown(across, 1.0 / 150.0);
                    albedo *= 1.0 + vSurface.z * fine * (grain - 0.5) * 0.9;
                    albedo *= 1.0 - vSurface.z * finer * pores * 0.3;
                    gloss *= 1.0 - 0.5 * finer * pores;
                } else if (vMaterial == 2) {
                    // Wound wire: each winding is a little ridge, lit on one side and dark between two.
                    float turns = vWorld.x * vSurface.z;
                    float seen = shown(turns, 1.0);
                    float along = fract(turns) - 0.5;
                    n = normalize(n + vec3(along * 1.6 * seen, 0.0, 0.0));
                    albedo *= 1.0 - 0.28 * seen * smoothstep(0.3, 0.5, abs(along));
                } else if (vMaterial == 3) {
                    float facing = max(dot(n, normalize(uEye - vWorld)), 0.0);
                    float cloud = fbm(vWorld.xz * 14.0 + vWorld.y * 14.0);
                    albedo += 0.06 * cos(6.2832 * (vec3(0.0, 0.33, 0.67) + 1.2 * facing + 1.5 * cloud));
                } else if (vMaterial == 4) {
                    albedo *= 0.88 + 0.24 * shown(vWorld.x, 1.0 / 90.0) * noise(vWorld.xz * 90.0 + vWorld.y * 90.0);
                }

                float fog = Fog(-vWorld.z);
                vec3 lit;
                if (vShape == 4 || vShape == 5 || vShape == 9) lit = albedo; // a patch of shadow or of light is its colour
                else lit = mix(Lit(albedo, n, vWorld, gloss), albedo, glow) + glow * 0.35;
                if (uPass == 0) color = vec4(Fogged(lit, fog), cover); // alpha to coverage smooths the edges
                else if (uPass == 1) color = vec4(Fogged(lit, fog), vColor.a * Faded(fog) * cover);
                else color = vec4(lit * (vColor.a * cover * (1.0 - fog)), 0.0);
            }
            """);
        _uViewProj = gl.GetUniformLocation(_program, "uViewProj");
        _lighting = new Lighting(gl, _program);
        _uPass = gl.GetUniformLocation(_program, "uPass");

        var cube = new List<float>();
        void Face(Vector3 n, Vector3 u, Vector3 v)
        {
            Vector3[] c = [n - u - v, n + u - v, n + u + v, n - u - v, n + u + v, n - u + v];
            foreach (var p in c) cube.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z]);
        }
        Face(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ); Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        Face(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX); Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY); Face(-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
        var cubeData = cube.ToArray();

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _cube = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _cube);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, cubeData, BufferUsageARB.StaticDraw);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 24, 0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 24, 12);
        _instances = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _data, BufferUsageARB.StreamDraw); // allocates the storage (the data is still zeros)
        uint[] sizes = [4, 4, 4, 4, 4, 2];
        var offset = 0;
        for (uint a = 0; a < sizes.Length; a++)
        {
            gl.EnableVertexAttribArray(2 + a);
            gl.VertexAttribPointer(2 + a, (int)sizes[a], VertexAttribPointerType.Float, false, Floats * 4, offset * 4);
            gl.VertexAttribDivisor(2 + a, 1);
            offset += (int)sizes[a];
        }
        gl.BindVertexArray(0);
    }

    public int Count => _count;
    public void Clear() => _count = 0;

    public void Add(Vector3 center, Vector3 half, Vector4 color, float skew = 0, float glow = 0, float skewY = 0, BoxShape shape = BoxShape.Box, float slopeY = 0, float slopeZ = 0, float slopeXZ = 0,
        Surface surface = default)
    {
        if (_count >= _max) return;
        var d = _data.AsSpan(_count++ * Floats, Floats);
        d[0] = center.X; d[1] = center.Y; d[2] = center.Z; d[3] = (float)shape;
        d[4] = half.X; d[5] = half.Y; d[6] = half.Z; d[7] = surface.Radius;
        d[8] = color.X; d[9] = color.Y; d[10] = color.Z; d[11] = color.W;
        d[12] = skew; d[13] = glow; d[14] = skewY; d[15] = slopeY;
        d[16] = slopeZ; d[17] = slopeXZ; d[18] = (float)surface.Material; d[19] = surface.Gloss;
        d[20] = surface.A; d[21] = surface.B;
    }

    /// <summary>Draws the boxes as <paramref name="pass"/> says (<see cref="BoxPass"/>).</summary>
    public void Draw(in Scene scene, BoxPass pass = BoxPass.Opaque)
    {
        if (_count == 0) return;
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        if (pass == BoxPass.Opaque)
        {
            _gl.Disable(EnableCap.Blend);
            _gl.Enable(EnableCap.SampleAlphaToCoverage);
        }
        else
        {
            _gl.Enable(EnableCap.Blend);
            if (pass == BoxPass.Light) _gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
            else _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
            _gl.DepthMask(false);
        }
        _gl.UseProgram(_program);
        var viewProj = scene.ViewProj;
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11); // the 16 floats, row-major, from the first one
        _lighting.Set(_gl, scene);
        _gl.Uniform1(_uPass, (int)pass);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        _gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _data.AsSpan(0, _count * Floats));
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, 36, (uint)_count);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.SampleAlphaToCoverage);
        _gl.Disable(EnableCap.DepthTest);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_cube);
        _gl.DeleteBuffer(_instances);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
