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
/// What a lit batch is drawn in: the camera (its matrix and where it stands), the light's direction, and the fog
/// (where it starts and ends in depth, and the backdrop's colour things fade into). <paramref name="Viewport"/>: the
/// picture's size in pixels; <paramref name="Vanish"/>: where the lane runs out in it (0..1 from the bottom left),
/// which the backdrop is lightest around (<see cref="Backdrop"/>).
/// </summary>
public readonly record struct Scene(System.Numerics.Matrix4x4 ViewProj, System.Numerics.Vector3 Eye, System.Numerics.Vector3 Light,
    float FogStart, float FogEnd, System.Numerics.Vector3 FogColor, System.Numerics.Vector2 Viewport, System.Numerics.Vector2 Vanish);

/// <summary>
/// The light, the fog and the backdrop every lit batch shares (<see cref="BoxBatch"/>, <see cref="CapsuleBatch"/>,
/// <see cref="BodyBatch"/>, <see cref="Backdrop"/>): the uniforms and GLSL functions of a fragment shader, and setting
/// them. One light from above, the sky's and the floor's own light on what it doesn't reach, a highlight on what is
/// glossy; colours are lit as light (squared and rooted back: a cheap gamma), so a colour handed in is the colour seen
/// in full light.
/// </summary>
internal readonly struct Lighting
{
    /// <summary>
    /// Goes right after <c>#version</c> in a fragment shader.
    /// <c>Lit(colour, n, world, gloss)</c>: a surface's colour in the scene's light (gloss 0: matt, 1: a mirror's highlight);
    /// <c>Diffuse(n, ambient, slope)</c>: the plain directional light of the ghost hands;
    /// <c>Rim(n, world, power)</c>: how much a surface turns away from the camera (its outline);
    /// <c>Fog(depth)</c> (0 near, 1 at the fog's end), <c>Fogged(colour, fog)</c> (faded into the backdrop behind this
    /// pixel) and <c>Faded(fog)</c> (the opacity left in the fog);
    /// <c>BackdropAt(uv)</c>: the picture's backdrop (uv: 0..1 from the bottom left).
    /// </summary>
    public const string Glsl = """
        uniform vec3 uLight; uniform vec3 uEye; uniform vec2 uFog; uniform vec3 uFogColor;
        uniform vec4 uView; // the picture's width and height in pixels, where the lane runs out (0..1)
        float Diffuse(vec3 n, float ambient, float slope) { return ambient + slope * max(dot(n, uLight), 0.0); }
        float Rim(vec3 n, vec3 world, float power) { return pow(1.0 - max(dot(n, normalize(uEye - world)), 0.0), power); }
        vec3 Lit(vec3 albedo, vec3 n, vec3 world, float gloss) {
            vec3 v = normalize(uEye - world);
            float nl = max(dot(n, uLight), 0.0);
            // What the light doesn't reach: the sky's cool light from above, the floor's warm one from below.
            vec3 ambient = mix(vec3(0.24, 0.22, 0.21), vec3(0.40, 0.42, 0.46), 0.5 + 0.5 * n.y);
            vec3 lin = albedo * albedo * (ambient + 0.5 * nl);
            if (gloss > 0.0) {
                float shine = mix(10.0, 260.0, gloss * gloss);
                float highlight = pow(max(dot(n, normalize(uLight + v)), 0.0), shine) * (0.12 + 1.5 * gloss * gloss);
                // (Glancing surfaces mirror the sky a little.)
                float glance = pow(1.0 - max(dot(n, v), 0.0), 5.0);
                float sky = smoothstep(-0.1, 0.8, reflect(-v, n).y);
                lin += highlight + gloss * (0.02 + 0.3 * glance) * sky * 0.35;
            }
            return sqrt(lin);
        }
        vec3 BackdropAt(vec2 uv) {
            // Lightest in a band where the lane runs out, darker above and below it, and toward the corners.
            vec2 d = uv - uView.zw;
            float band = 1.0 - smoothstep(0.0, 0.55, abs(d.y));
            float glow = exp(-d.y * d.y / 0.012) * exp(-d.x * d.x / 0.18);
            vec2 q = uv - 0.5;
            float corner = 1.0 - 0.55 * dot(q, q);
            return (uFogColor * (0.72 + 0.5 * band) + vec3(0.030, 0.034, 0.052) * glow) * corner;
        }
        float Fog(float depth) { float f = clamp((depth - uFog.x) / max(uFog.y - uFog.x, 0.001), 0.0, 1.0); return f * f * (3.0 - 2.0 * f); }
        vec3 Fogged(vec3 color, float fog) { return fog <= 0.0 ? color : mix(color, BackdropAt(gl_FragCoord.xy / uView.xy), fog); }
        float Faded(float fog) { return 1.0 - fog * 0.6; }

        """;

    private readonly int _light, _eye, _fog, _fogColor, _view;

    public Lighting(GL gl, uint program)
    {
        _light = gl.GetUniformLocation(program, "uLight");
        _eye = gl.GetUniformLocation(program, "uEye");
        _fog = gl.GetUniformLocation(program, "uFog");
        _fogColor = gl.GetUniformLocation(program, "uFogColor");
        _view = gl.GetUniformLocation(program, "uView");
    }

    public void Set(GL gl, in Scene scene)
    {
        gl.Uniform3(_light, scene.Light.X, scene.Light.Y, scene.Light.Z);
        gl.Uniform3(_eye, scene.Eye.X, scene.Eye.Y, scene.Eye.Z);
        gl.Uniform2(_fog, scene.FogStart, scene.FogEnd);
        gl.Uniform3(_fogColor, scene.FogColor.X, scene.FogColor.Y, scene.FogColor.Z);
        gl.Uniform4(_view, MathF.Max(1, scene.Viewport.X), MathF.Max(1, scene.Viewport.Y), scene.Vanish.X, scene.Vanish.Y);
    }
}
