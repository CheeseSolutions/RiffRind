using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// What a box of <see cref="BoxBatch"/> is cut to. <see cref="Disc"/>: round across x and y (a coin standing up,
/// facing the camera); <see cref="FloorDisc"/>: round across x and z (lying flat). The edge is smoothed over a pixel.
/// </summary>
public enum BoxShape { Box, Disc, FloorDisc }

/// <summary>
/// Axis-aligned or skewed boxes drawn instanced in one call, with simple directional light and distance fog.
/// A box can be sheared along x and y over its depth (<c>skew</c>, <c>skewY</c>: offset per unit z), so boxes laid
/// end to end draw a continuous curve: slides, bends and vibrato tails; and along y over its width (<c>slopeY</c>:
/// offset per unit x), so a box lying across can tilt: a string pulled by a bend; and in depth over its height (<c>slopeZ</c>:
/// offset per unit y), so a box standing up can lean: a fret bar following a curved fretboard; and in depth over its width
/// (<c>slopeXZ</c>: offset per unit x): a string pressed down to the board. A box can also be cut round (<see cref="BoxShape"/>).
/// Fill per frame, then <see cref="Draw"/>; buffers are preallocated.
/// </summary>
public sealed class BoxBatch : IDisposable
{
    private const int Floats = 17; // center xyz, half xyz, rgba, skew x, glow, skew y, slope y, shape, slope z, slope z along x
    private readonly GL _gl;
    private readonly uint _program, _vao, _cube, _instances;
    private readonly int _uViewProj, _uLight, _uFog, _uFogColor, _uOpaque;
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
            layout(location = 2) in vec3 iCenter;
            layout(location = 3) in vec3 iHalf;
            layout(location = 4) in vec4 iColor;
            layout(location = 5) in vec4 iSkewGlow; // x skew, glow, y skew, y slope along x
            layout(location = 6) in vec3 iShape; // shape, z slope along y, z slope along x
            uniform mat4 uViewProj;
            out vec3 vNormal; out vec4 vColor; out float vDepth; out float vGlow; out vec3 vLocal; flat out int vShape;
            void main() {
                vec3 world = iCenter + aPos * iHalf;
                world.x += (world.z - iCenter.z) * iSkewGlow.x;
                world.y += (world.z - iCenter.z) * iSkewGlow.z + aPos.x * iHalf.x * iSkewGlow.w;
                world.z += aPos.y * iHalf.y * iShape.y + aPos.x * iHalf.x * iShape.z;
                gl_Position = uViewProj * vec4(world, 1.0);
                vNormal = aNormal; vColor = iColor; vDepth = -world.z; vGlow = iSkewGlow.y;
                vLocal = aPos; vShape = int(iShape.x + 0.5);
            }
            """, """
            #version 330 core
            in vec3 vNormal; in vec4 vColor; in float vDepth; in float vGlow; in vec3 vLocal; flat in int vShape;
            uniform vec3 uLight; uniform vec2 uFog; uniform vec3 uFogColor; uniform int uOpaque;
            out vec4 color;
            void main() {
                // Round shapes: how much of the pixel lies inside the circle (smooth over one pixel).
                float cover = 1.0;
                if (vShape != 0) {
                    vec2 p = vShape == 1 ? vLocal.xy : vLocal.xz;
                    float r = length(p);
                    cover = clamp((1.0 - r) / max(fwidth(r), 1e-4) + 0.5, 0.0, 1.0);
                    if (cover <= 0.0) discard;
                }
                float l = mix(0.5 + 0.5 * max(dot(normalize(vNormal), uLight), 0.0), 1.0, vGlow);
                float fog = clamp((vDepth - uFog.x) / max(uFog.y - uFog.x, 0.001), 0.0, 1.0);
                // Opaque boxes: alpha is the coverage only (alpha to coverage smooths the round edges).
                float a = uOpaque != 0 ? cover : vColor.a * (1.0 - fog * 0.6) * cover;
                color = vec4(mix(vColor.rgb * l + vGlow * 0.35, uFogColor, fog), a);
            }
            """);
        _uViewProj = gl.GetUniformLocation(_program, "uViewProj");
        _uLight = gl.GetUniformLocation(_program, "uLight");
        _uFog = gl.GetUniformLocation(_program, "uFog");
        _uFogColor = gl.GetUniformLocation(_program, "uFogColor");
        _uOpaque = gl.GetUniformLocation(_program, "uOpaque");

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
        uint[] sizes = [3, 3, 4, 4, 3];
        var offset = 0;
        for (uint a = 0; a < 5; a++)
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

    public void Add(Vector3 center, Vector3 half, Vector4 color, float skew = 0, float glow = 0, float skewY = 0, BoxShape shape = BoxShape.Box, float slopeY = 0, float slopeZ = 0, float slopeXZ = 0)
    {
        if (_count >= _max) return;
        var d = _data.AsSpan(_count++ * Floats, Floats);
        d[0] = center.X; d[1] = center.Y; d[2] = center.Z;
        d[3] = half.X; d[4] = half.Y; d[5] = half.Z;
        d[6] = color.X; d[7] = color.Y; d[8] = color.Z; d[9] = color.W;
        d[10] = skew; d[11] = glow; d[12] = skewY; d[13] = slopeY; d[14] = (float)shape; d[15] = slopeZ; d[16] = slopeXZ;
    }

    /// <summary>
    /// Draws the boxes. Opaque batches write depth; <paramref name="translucent"/> ones blend and only test it
    /// (draw them after the opaque ones).
    /// </summary>
    public void Draw(Matrix4x4 viewProj, Vector3 light, float fogStart, float fogEnd, Vector3 fogColor, bool translucent = false)
    {
        if (_count == 0) return;
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        if (translucent)
        {
            _gl.Enable(EnableCap.Blend);
            _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
            _gl.DepthMask(false);
        }
        else
        {
            _gl.Disable(EnableCap.Blend);
            _gl.Enable(EnableCap.SampleAlphaToCoverage);
        }
        _gl.UseProgram(_program);
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11); // the 16 floats, row-major, from the first one
        _gl.Uniform3(_uLight, light.X, light.Y, light.Z);
        _gl.Uniform2(_uFog, fogStart, fogEnd);
        _gl.Uniform3(_uFogColor, fogColor.X, fogColor.Y, fogColor.Z);
        _gl.Uniform1(_uOpaque, translucent ? 0 : 1);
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
