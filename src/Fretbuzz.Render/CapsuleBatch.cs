using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// Rounded segments between two points, each end with its own radius and colour, drawn instanced in one mesh (what the
/// ghost hands hold and press: fingertip pads, the pick). Meant for translucent things built from overlapping segments:
/// <see cref="Draw"/> first writes the whole batch's depth and then its colour, so only the surface nearest the
/// camera shows and overlapping segments read as one body instead of darkening where they cross. The edges are more
/// opaque than the faces (a rim), which keeps a faint body readable. Draw it after everything else in the picture.
/// Fill per frame, then <see cref="Draw"/>; buffers are preallocated.
/// </summary>
public sealed class CapsuleBatch : IDisposable
{
    private const int Floats = 16; // a xyz, radius a, b xyz, radius b, rgba at a, rgba at b
    private const int Around = 14, Stacks = 4;
    private readonly GL _gl;
    private readonly uint _program, _vao, _mesh, _instances;
    private readonly int _uViewProj, _uEye, _uLight, _uFog, _uFogColor, _uRim;
    private readonly float[] _data;
    private readonly int _max, _vertices;
    private int _count;

    public CapsuleBatch(Renderer renderer, int maxCapsules = 512)
    {
        var gl = _gl = renderer.Gl;
        _max = maxCapsules;
        _data = new float[maxCapsules * Floats];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec3 aDir;  // a point of the unit sphere (y along the segment)
            layout(location = 1) in float aEnd; // which end's half sphere the vertex belongs to
            layout(location = 2) in vec4 iA;    // xyz, radius
            layout(location = 3) in vec4 iB;
            layout(location = 4) in vec4 iColorA;
            layout(location = 5) in vec4 iColorB;
            uniform mat4 uViewProj;
            out vec3 vNormal; out vec3 vWorld; out vec4 vColor;
            void main() {
                vec3 d = iB.xyz - iA.xyz;
                float len = length(d);
                vec3 axis = len > 1e-5 ? d / len : vec3(0.0, 1.0, 0.0);
                vec3 helper = abs(axis.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                vec3 u = normalize(cross(helper, axis));
                vec3 w = cross(u, axis);
                vec3 n = u * aDir.x + axis * aDir.y + w * aDir.z;
                vec4 end = mix(iA, iB, aEnd);
                vWorld = end.xyz + n * end.w;
                vNormal = n;
                vColor = mix(iColorA, iColorB, aEnd);
                gl_Position = uViewProj * vec4(vWorld, 1.0);
            }
            """, """
            #version 330 core
            in vec3 vNormal; in vec3 vWorld; in vec4 vColor;
            uniform vec3 uEye; uniform vec3 uLight; uniform vec2 uFog; uniform vec3 uFogColor; uniform vec2 uRim; // strength, power
            out vec4 color;
            void main() {
                if (vColor.a < 0.004) discard; // faded out: it hides nothing behind it either
                vec3 n = normalize(vNormal);
                float facing = max(dot(n, normalize(uEye - vWorld)), 0.0);
                float rim = pow(1.0 - facing, uRim.y);
                float l = 0.55 + 0.45 * max(dot(n, uLight), 0.0);
                float fog = clamp((-vWorld.z - uFog.x) / max(uFog.y - uFog.x, 0.001), 0.0, 1.0);
                float a = clamp(vColor.a * (1.0 + uRim.x * rim), 0.0, 1.0) * (1.0 - fog * 0.6);
                color = vec4(mix(vColor.rgb * l + rim * 0.25, uFogColor, fog), a);
            }
            """);
        _uViewProj = gl.GetUniformLocation(_program, "uViewProj");
        _uEye = gl.GetUniformLocation(_program, "uEye");
        _uLight = gl.GetUniformLocation(_program, "uLight");
        _uFog = gl.GetUniformLocation(_program, "uFog");
        _uFogColor = gl.GetUniformLocation(_program, "uFogColor");
        _uRim = gl.GetUniformLocation(_program, "uRim");

        // Two half spheres, one per end, and the side between their equators: rings of the unit sphere from the
        // pole at a (y = -1) to the pole at b (y = 1), the equator twice.
        var rings = new List<(float Latitude, float End)>();
        for (var i = 0; i <= Stacks; i++) rings.Add((-MathF.PI / 2 * (1 - (float)i / Stacks), 0));
        for (var i = 0; i <= Stacks; i++) rings.Add((MathF.PI / 2 * i / Stacks, 1));
        var mesh = new List<float>();
        void Vertex(int ring, int j)
        {
            var (latitude, end) = rings[ring];
            var angle = MathF.Tau * j / Around;
            mesh.AddRange([MathF.Cos(latitude) * MathF.Cos(angle), MathF.Sin(latitude), MathF.Cos(latitude) * MathF.Sin(angle), end]);
        }
        for (var r = 0; r + 1 < rings.Count; r++)
            for (var j = 0; j < Around; j++)
            {
                // Counter-clockwise seen from outside.
                Vertex(r, j); Vertex(r + 1, j); Vertex(r, j + 1);
                Vertex(r, j + 1); Vertex(r + 1, j); Vertex(r + 1, j + 1);
            }
        var meshData = mesh.ToArray();
        _vertices = meshData.Length / 4;

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _mesh = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _mesh);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, meshData, BufferUsageARB.StaticDraw);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 16, 0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 1, VertexAttribPointerType.Float, false, 16, 12);
        _instances = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _data, BufferUsageARB.StreamDraw); // allocates the storage
        for (uint a = 0; a < 4; a++)
        {
            gl.EnableVertexAttribArray(2 + a);
            gl.VertexAttribPointer(2 + a, 4, VertexAttribPointerType.Float, false, Floats * 4, (int)a * 16);
            gl.VertexAttribDivisor(2 + a, 1);
        }
        gl.BindVertexArray(0);
    }

    public int Count => _count;
    public void Clear() => _count = 0;

    /// <summary>A segment from <paramref name="a"/> to <paramref name="b"/>, round at both ends, its colour running from one to the other.</summary>
    public void Add(Vector3 a, float radiusA, Vector3 b, float radiusB, Vector4 colorA, Vector4 colorB)
    {
        if (_count >= _max) return;
        var d = _data.AsSpan(_count++ * Floats, Floats);
        d[0] = a.X; d[1] = a.Y; d[2] = a.Z; d[3] = radiusA;
        d[4] = b.X; d[5] = b.Y; d[6] = b.Z; d[7] = radiusB;
        d[8] = colorA.X; d[9] = colorA.Y; d[10] = colorA.Z; d[11] = colorA.W;
        d[12] = colorB.X; d[13] = colorB.Y; d[14] = colorB.Z; d[15] = colorB.W;
    }

    public void Add(Vector3 a, float radiusA, Vector3 b, float radiusB, Vector4 color) => Add(a, radiusA, b, radiusB, color, color);

    /// <summary>
    /// Draws the segments as one translucent body over what is already in the picture (which hides the parts behind it).
    /// <paramref name="rim"/>: how much more opaque the body is at its outline than where it faces the camera.
    /// </summary>
    public void Draw(Matrix4x4 viewProj, Vector3 eye, Vector3 light, float fogStart, float fogEnd, Vector3 fogColor, float rim = 1.6f)
    {
        if (_count == 0) return;
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.UseProgram(_program);
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11);
        _gl.Uniform3(_uEye, eye.X, eye.Y, eye.Z);
        _gl.Uniform3(_uLight, light.X, light.Y, light.Z);
        _gl.Uniform2(_uFog, fogStart, fogEnd);
        _gl.Uniform3(_uFogColor, fogColor.X, fogColor.Y, fogColor.Z);
        _gl.Uniform2(_uRim, rim, 2.2f);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        _gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _data.AsSpan(0, _count * Floats));
        _gl.BindVertexArray(_vao);
        // The body's depth first, then its colour where it is the nearest surface: one layer, whatever overlaps.
        _gl.Disable(EnableCap.Blend);
        _gl.ColorMask(false, false, false, false);
        _gl.DepthMask(true);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)_vertices, (uint)_count);
        _gl.ColorMask(true, true, true, true);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)_vertices, (uint)_count);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.DepthTest);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_mesh);
        _gl.DeleteBuffer(_instances);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
