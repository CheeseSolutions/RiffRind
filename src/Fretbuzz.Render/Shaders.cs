using Silk.NET.OpenGL;

namespace Fretbuzz.Render;

internal static class Shaders
{
    /// <summary>Compiles and links a vertex + fragment shader pair.</summary>
    public static uint Program(GL gl, string vertex, string fragment)
    {
        var vs = Compile(gl, ShaderType.VertexShader, vertex);
        var fs = Compile(gl, ShaderType.FragmentShader, fragment);
        var p = gl.CreateProgram();
        gl.AttachShader(p, vs);
        gl.AttachShader(p, fs);
        gl.LinkProgram(p);
        gl.GetProgram(p, ProgramPropertyARB.LinkStatus, out var ok);
        gl.DeleteShader(vs);
        gl.DeleteShader(fs);
        if (ok == 0) throw new InvalidOperationException("shader link: " + gl.GetProgramInfoLog(p));
        return p;
    }

    private static uint Compile(GL gl, ShaderType type, string source)
    {
        var s = gl.CreateShader(type);
        gl.ShaderSource(s, source);
        gl.CompileShader(s);
        gl.GetShader(s, ShaderParameterName.CompileStatus, out var ok);
        if (ok == 0) throw new InvalidOperationException($"{type}: " + gl.GetShaderInfoLog(s));
        return s;
    }
}
