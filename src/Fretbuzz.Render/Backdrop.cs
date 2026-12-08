using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

/// <summary>
/// The backdrop of a lit picture: no scenery, only light. A dark ground that is lightest in a band where the lane runs
/// out (<see cref="Scene.Vanish"/>) and darker toward the corners, so the far end of the lane fades into something and
/// the eye is led down it. Draw it first, right after <see cref="RenderTarget.Begin"/>; what the fog takes fades into
/// exactly this (<see cref="Lighting"/>).
/// </summary>
public sealed class Backdrop : IDisposable
{
    private readonly GL _gl;
    private readonly uint _program, _vao;
    private readonly Lighting _lighting;

    public Backdrop(Renderer renderer)
    {
        var gl = _gl = renderer.Gl;
        _program = Shaders.Program(gl, """
            #version 330 core
            void main() {
                // One triangle over the whole picture.
                vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)) * 2.0 - 1.0;
                gl_Position = vec4(p, 0.0, 1.0);
            }
            """, "#version 330 core\n" + Lighting.Glsl + """
            out vec4 color;
            void main() {
                // (A little noise, less than a level of the picture's 8 bits: a dark, slow gradient would show as bands.)
                float grain = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5;
                color = vec4(BackdropAt(gl_FragCoord.xy / uView.xy) + grain / 255.0, 1.0);
            }
            """);
        _lighting = new Lighting(gl, _program);
        _vao = gl.GenVertexArray();
    }

    public void Draw(in Scene scene)
    {
        _gl.Disable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.Blend);
        _gl.DepthMask(false);
        _gl.UseProgram(_program);
        _lighting.Set(_gl, scene);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    public void Dispose()
    {
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
