using System.Numerics;
using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// Flat coloured triangles in the picture's space, seen from both sides: thin things with a shape of their own (a
/// pick). Tested against the picture's depth and written into it, so what is in front of them hides them and they
/// hide what is behind. Fill per frame, then <see cref="Draw"/>; the buffer is preallocated.
/// </summary>
public sealed class FlatBatch : IDisposable
{
    private const int Floats = 7; // xyz, rgba
    private readonly GL _gl;
    private readonly uint _program, _vao, _buffer;
    private readonly int _uViewProj;
    private readonly float[] _data;
    private readonly int _max;
    private int _count; // vertices

    public FlatBatch(Renderer renderer, int maxTriangles = 64)
    {
        var gl = _gl = renderer.Gl;
        _max = maxTriangles * 3;
        _data = new float[_max * Floats];
        _program = Shaders.Program(gl, """
            #version 330 core
            layout(location = 0) in vec3 aPosition;
            layout(location = 1) in vec4 aColor;
            uniform mat4 uViewProj;
            out vec4 vColor;
            void main() {
                vColor = aColor;
                gl_Position = uViewProj * vec4(aPosition, 1.0);
            }
            """, """
            #version 330 core
            in vec4 vColor;
            out vec4 color;
            void main() {
                if (vColor.a < 0.004) discard;
                color = vColor;
            }
            """);
        _uViewProj = gl.GetUniformLocation(_program, "uViewProj");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _buffer = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _buffer);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, _data, BufferUsageARB.StreamDraw); // allocates the storage
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, Floats * 4, 0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, Floats * 4, 12);
        gl.BindVertexArray(0);
    }

    public void Clear() => _count = 0;

    /// <summary>A triangle in one colour (dropped when the batch is full).</summary>
    public void Add(Vector3 a, Vector3 b, Vector3 c, Vector4 color)
    {
        if (_count + 3 > _max) return;
        Vertex(a, color);
        Vertex(b, color);
        Vertex(c, color);
    }

    private void Vertex(Vector3 at, Vector4 color)
    {
        var d = _data.AsSpan(_count++ * Floats, Floats);
        d[0] = at.X; d[1] = at.Y; d[2] = at.Z;
        d[3] = color.X; d[4] = color.Y; d[5] = color.Z; d[6] = color.W;
    }

    public void Draw(Matrix4x4 viewProj)
    {
        if (_count == 0) return;
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.UseProgram(_program);
        _gl.UniformMatrix4(_uViewProj, 1, false, in viewProj.M11);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _buffer);
        _gl.BufferSubData<float>(BufferTargetARB.ArrayBuffer, 0, _data.AsSpan(0, _count * Floats));
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_count);
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.DepthTest);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_buffer);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
