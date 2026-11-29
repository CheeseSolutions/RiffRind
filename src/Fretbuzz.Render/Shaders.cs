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

/// <summary>
/// The light and the fog every lit batch shares (<see cref="BoxBatch"/>, <see cref="CapsuleBatch"/>, <see cref="BodyBatch"/>):
/// the uniforms and GLSL functions of a fragment shader, and setting them. Each batch keeps its own amounts.
/// </summary>
internal readonly struct Lighting
{
    /// <summary>
    /// Goes right after <c>#version</c> in a fragment shader: <c>Diffuse(n, ambient, slope)</c> (a directional light),
    /// <c>Fog(depth)</c> (0 near, 1 at the fog's end) and <c>Faded(fog)</c> (the opacity left in the fog).
    /// </summary>
    public const string Glsl = """
        uniform vec3 uLight; uniform vec2 uFog; uniform vec3 uFogColor;
        float Diffuse(vec3 n, float ambient, float slope) { return ambient + slope * max(dot(n, uLight), 0.0); }
        float Fog(float depth) { return clamp((depth - uFog.x) / max(uFog.y - uFog.x, 0.001), 0.0, 1.0); }
        float Faded(float fog) { return 1.0 - fog * 0.6; }

        """;

    private readonly int _light, _fog, _fogColor;

    public Lighting(GL gl, uint program)
    {
        _light = gl.GetUniformLocation(program, "uLight");
        _fog = gl.GetUniformLocation(program, "uFog");
        _fogColor = gl.GetUniformLocation(program, "uFogColor");
    }

    public void Set(GL gl, System.Numerics.Vector3 light, float fogStart, float fogEnd, System.Numerics.Vector3 fogColor)
    {
        gl.Uniform3(_light, light.X, light.Y, light.Z);
        gl.Uniform2(_fog, fogStart, fogEnd);
        gl.Uniform3(_fogColor, fogColor.X, fogColor.Y, fogColor.Z);
    }
}
