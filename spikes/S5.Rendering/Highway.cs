using System.Numerics;
using Silk.NET.OpenGL;

namespace S5.Rendering;

/// <summary>
/// A scrolling 3D note highway: fret lanes, strings, note gems and sustain tails, all instanced boxes in one draw call.
/// The visible instances are rebuilt and uploaded every frame (as the real view will), into preallocated buffers.
/// </summary>
internal sealed unsafe class Highway : IDisposable
{
    private const int Floats = 10; // center xyz, half size xyz, rgba
    public const float FretWidth = 1f;
    public const int Frets = 24;
    public const float Speed = 7f;      // world units per second
    public const float Ahead = 4.5f;    // seconds of notes in view

    private readonly GL _gl;
    private readonly uint _program, _vao, _cube, _instances;
    private readonly int _uViewProj, _uLight;
    private readonly float[] _data;
    private readonly int _max;
    private int _count;

    public readonly int Strings;
    public readonly Note[] Notes;
    public Vector3 Eye;
    public float CameraX;
    public Matrix4x4 ViewProj;
    public int Visible;

    public struct Note { public float Time, Sustain; public byte String, Fret; }

    private static readonly Vector4[] Palette =
    [
        new(0.90f, 0.25f, 0.30f, 1), new(0.95f, 0.75f, 0.20f, 1), new(0.25f, 0.55f, 0.95f, 1),
        new(0.95f, 0.50f, 0.15f, 1), new(0.30f, 0.80f, 0.40f, 1), new(0.70f, 0.35f, 0.90f, 1),
        new(0.20f, 0.85f, 0.85f, 1), new(0.85f, 0.85f, 0.85f, 1),
    ];

    public Highway(GL gl, int strings, int noteCount, int maxInstances = 20000)
    {
        _gl = gl;
        Strings = strings;
        _max = maxInstances;
        _data = new float[maxInstances * Floats];
        Notes = new Note[noteCount];
        var rng = new Random(7);
        var t = 2f;
        var fret = 5;
        for (var i = 0; i < noteCount; i++)
        {
            // Phrases of runs and chords around a moving hand position.
            if (rng.Next(16) == 0) fret = Math.Clamp(fret + rng.Next(-5, 6), 1, Frets - 4);
            var chord = rng.Next(5) == 0;
            var n = chord ? Math.Min(3, noteCount - i) : 1;
            for (var k = 0; k < n; k++)
                Notes[i + k] = new Note { Time = t, Sustain = rng.Next(6) == 0 ? 0.3f + rng.NextSingle() : 0, String = (byte)((rng.Next(strings) + k) % strings), Fret = (byte)(fret + rng.Next(4)) };
            i += n - 1;
            t += 0.08f + rng.NextSingle() * 0.25f;
        }

        _program = Gfx.Program(gl, """
            #version 330 core
            layout(location = 0) in vec3 aPos;
            layout(location = 1) in vec3 aNormal;
            layout(location = 2) in vec3 iCenter;
            layout(location = 3) in vec3 iHalf;
            layout(location = 4) in vec4 iColor;
            uniform mat4 uViewProj;
            out vec3 vNormal; out vec4 vColor; out float vDepth;
            void main() {
                vec3 world = iCenter + aPos * iHalf;
                gl_Position = uViewProj * vec4(world, 1.0);
                vNormal = aNormal; vColor = iColor; vDepth = -world.z;
            }
            """, """
            #version 330 core
            in vec3 vNormal; in vec4 vColor; in float vDepth;
            uniform vec3 uLight;
            out vec4 color;
            void main() {
                float l = 0.45 + 0.55 * max(dot(normalize(vNormal), uLight), 0.0);
                float fog = clamp((vDepth - 18.0) / 16.0, 0.0, 1.0);
                color = vec4(mix(vColor.rgb * l, vec3(0.05, 0.05, 0.07), fog), vColor.a);
            }
            """);
        _uViewProj = gl.GetUniformLocation(_program, "uViewProj");
        _uLight = gl.GetUniformLocation(_program, "uLight");

        // Unit cube (-1..1), 6 faces with normals.
        var cube = new List<float>();
        void Face(Vector3 n, Vector3 u, Vector3 v)
        {
            Vector3[] c = [n - u - v, n + u - v, n + u + v, n - u - v, n + u + v, n - u + v];
            foreach (var p in c) cube.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z]);
        }
        Face(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ); Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        Face(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX); Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY); Face(-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _cube = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _cube);
        var cubeData = cube.ToArray();
        fixed (float* p = cubeData) gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(cubeData.Length * 4), p, BufferUsageARB.StaticDraw);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 24, (void*)0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 24, (void*)12);

        _instances = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_data.Length * 4), null, BufferUsageARB.StreamDraw);
        for (uint a = 2; a <= 4; a++) gl.EnableVertexAttribArray(a);
        gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, Floats * 4, (void*)0);
        gl.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, Floats * 4, (void*)12);
        gl.VertexAttribPointer(4, 4, VertexAttribPointerType.Float, false, Floats * 4, (void*)24);
        gl.VertexAttribDivisor(2, 1);
        gl.VertexAttribDivisor(3, 1);
        gl.VertexAttribDivisor(4, 1);
        gl.BindVertexArray(0);
    }

    public static float FretX(int fret) => (fret - 0.5f) * FretWidth;
    public float StringY(int s) => 0.12f + s * 0.16f;
    public static Vector4 Color(int s) => Palette[s % Palette.Length];

    private void Box(Vector3 c, Vector3 half, Vector4 color)
    {
        if (_count >= _max) return;
        var d = _data.AsSpan(_count++ * Floats, Floats);
        d[0] = c.X; d[1] = c.Y; d[2] = c.Z; d[3] = half.X; d[4] = half.Y; d[5] = half.Z;
        d[6] = color.X; d[7] = color.Y; d[8] = color.Z; d[9] = color.W;
    }

    /// <summary>Builds this frame's instances: lanes, strings, then every note within view.</summary>
    public void Update(double now, float aspect, float dt)
    {
        _count = 0;
        // The camera follows the hand position of the next notes.
        var first = FirstFrom((float)now);
        float target = 0, n = 0;
        for (var i = first; i < Notes.Length && Notes[i].Time < now + 1.5; i++) { target += FretX(Notes[i].Fret); n++; }
        if (n > 0) CameraX += (target / n - CameraX) * Math.Min(1, dt * 2.5f);
        Eye = new Vector3(CameraX, 4.2f, 6.5f);
        var view = Matrix4x4.CreateLookAt(Eye, new Vector3(CameraX, 0, -9f), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI * 50 / 180, aspect, 0.1f, 80f);
        ViewProj = view * proj;

        var far = -Speed * Ahead;
        var mid = (far + 0.5f) / 2;
        var depth = (0.5f - far) / 2;
        // Floor and alternating fret lanes.
        Box(new Vector3(FretX(Frets / 2) + 0.5f, -0.06f, mid), new Vector3(Frets * FretWidth / 2 + 0.3f, 0.04f, depth), new Vector4(0.10f, 0.10f, 0.13f, 1));
        for (var f = 1; f <= Frets; f++)
        {
            if (f % 2 == 0) Box(new Vector3(FretX(f), -0.015f, mid), new Vector3(FretWidth / 2, 0.005f, depth), new Vector4(0.14f, 0.14f, 0.18f, 1));
            Box(new Vector3(f * FretWidth, 0, mid), new Vector3(0.012f, 0.012f, depth), new Vector4(0.35f, 0.35f, 0.42f, 1));
        }
        // Strings at the now line.
        for (var s = 0; s < Strings; s++)
            Box(new Vector3(FretX(Frets / 2) + 0.5f, StringY(s), 0), new Vector3(Frets * FretWidth / 2, 0.012f + 0.004f * (Strings - s) / Strings, 0.012f), Color(s));

        Visible = 0;
        for (var i = first; i < Notes.Length; i++)
        {
            ref readonly var note = ref Notes[i];
            if (note.Time > now + Ahead) break;
            var z = -(float)(note.Time - now) * Speed;
            var x = FretX(note.Fret);
            var y = StringY(note.String);
            var c = Color(note.String);
            if (note.Sustain > 0)
            {
                var end = MathF.Max(far, -(float)(note.Time + note.Sustain - now) * Speed);
                var start = MathF.Min(z, 0);
                if (end < start) Box(new Vector3(x, y, (start + end) / 2), new Vector3(0.08f, 0.03f, (start - end) / 2), c * new Vector4(0.7f, 0.7f, 0.7f, 1));
            }
            if (note.Time >= now - 0.05)
            {
                Box(new Vector3(x, y, z), new Vector3(0.38f, 0.07f, 0.09f), c);
                Visible++;
            }
        }
    }

    private int _cursor;

    /// <summary>The first note that can still be on screen (sustains included), moving forward with time.</summary>
    public int FirstFrom(float now)
    {
        while (_cursor < Notes.Length && Notes[_cursor].Time + Notes[_cursor].Sustain < now - 0.1f) _cursor++;
        while (_cursor > 0 && Notes[_cursor - 1].Time + 2 > now) _cursor--;
        return _cursor;
    }

    public void Draw()
    {
        _gl.Enable(EnableCap.DepthTest);
        _gl.UseProgram(_program);
        var vp = ViewProj;
        _gl.UniformMatrix4(_uViewProj, 1, false, (float*)&vp);
        var light = Vector3.Normalize(new Vector3(0.3f, 1f, 0.6f));
        _gl.Uniform3(_uLight, light.X, light.Y, light.Z);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        fixed (float* p = _data) _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, (nuint)(_count * Floats * 4), p);
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, 36, (uint)_count);
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.DepthTest);
    }

    public int Instances => _count;

    /// <summary>World position to framebuffer pixels (y down); false when behind the camera.</summary>
    public bool Project(Vector3 world, int fbW, int fbH, out Vector2 screen)
    {
        var clip = Vector4.Transform(new Vector4(world, 1), ViewProj);
        screen = default;
        if (clip.W <= 0.01f) return false;
        screen = new Vector2((clip.X / clip.W * 0.5f + 0.5f) * fbW, (1 - (clip.Y / clip.W * 0.5f + 0.5f)) * fbH);
        return true;
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_cube);
        _gl.DeleteBuffer(_instances);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
