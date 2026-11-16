using System.Numerics;
using ImGuiNET;
using Silk.NET.OpenGL;

namespace S5.Rendering;

/// <summary>A minimal Dear ImGui backend shared by both hosts: input from <see cref="IInputSink"/>, OpenGL 3.3 renderer.</summary>
internal sealed unsafe class ImGuiLayer : IInputSink, IDisposable
{
    private readonly GL _gl;
    private readonly uint _program, _vao, _vbo, _ebo, _font;
    private readonly int _uProj;
    private readonly byte[] _utf8 = new byte[1024];

    public ImGuiLayer(GL gl)
    {
        _gl = gl;
        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
        io.NativePtr->IniFilename = null;
        io.Fonts.AddFontDefault();
        io.Fonts.GetTexDataAsRGBA32(out IntPtr pixels, out var w, out var h, out _);
        _font = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _font);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)w, (uint)h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)pixels);
        io.Fonts.SetTexID((IntPtr)_font);
        io.Fonts.ClearTexData();

        _program = Gfx.Program(gl, """
            #version 330 core
            layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor;
            uniform mat4 uProj; out vec2 vUv; out vec4 vColor;
            void main() { vUv = aUv; vColor = aColor; gl_Position = uProj * vec4(aPos, 0, 1); }
            """, """
            #version 330 core
            in vec2 vUv; in vec4 vColor; uniform sampler2D uTex; out vec4 color;
            void main() { color = vColor * texture(uTex, vUv); }
            """);
        _uProj = gl.GetUniformLocation(_program, "uProj");
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        var stride = (uint)sizeof(ImDrawVert);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, (void*)0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, (void*)8);
        gl.EnableVertexAttribArray(2);
        gl.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, stride, (void*)16);
        gl.BindVertexArray(0);
    }

    public void NewFrame((int W, int H) window, (int W, int H) framebuffer, float dt)
    {
        var io = ImGui.GetIO();
        io.DisplaySize = new Vector2(window.W, window.H);
        io.DisplayFramebufferScale = window.W > 0 ? new Vector2((float)framebuffer.W / window.W, (float)framebuffer.H / window.H) : Vector2.One;
        io.DeltaTime = dt > 0 ? dt : 1 / 60f;
        ImGui.NewFrame();
    }

    /// <summary>Text without allocating: UTF-8 into a reused buffer.</summary>
    public void Text(ReadOnlySpan<char> text)
    {
        var n = System.Text.Encoding.UTF8.GetBytes(text, _utf8);
        fixed (byte* p = _utf8) ImGuiNative.igTextUnformatted(p, p + n);
    }

    public void Render(int fbW, int fbH)
    {
        ImGui.Render();
        var data = ImGui.GetDrawData();
        if (data.CmdListsCount == 0) return;
        _gl.Enable(EnableCap.Blend);
        _gl.BlendEquation(BlendEquationModeEXT.FuncAdd);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.UseProgram(_program);
        var pos = data.DisplayPos;
        var size = data.DisplaySize;
        var proj = Matrix4x4.CreateOrthographicOffCenter(pos.X, pos.X + size.X, pos.Y + size.Y, pos.Y, -1, 1);
        _gl.UniformMatrix4(_uProj, 1, false, (float*)&proj);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindVertexArray(_vao);
        var scale = data.FramebufferScale;
        for (var n = 0; n < data.CmdListsCount; n++)
        {
            var list = data.CmdLists[n];
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(list.VtxBuffer.Size * sizeof(ImDrawVert)), (void*)list.VtxBuffer.Data, BufferUsageARB.StreamDraw);
            _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
            _gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(list.IdxBuffer.Size * sizeof(ushort)), (void*)list.IdxBuffer.Data, BufferUsageARB.StreamDraw);
            for (var c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = list.CmdBuffer[c];
                var clip = (cmd.ClipRect - new Vector4(pos, pos.X, pos.Y)) * new Vector4(scale, scale.X, scale.Y);
                if (clip.Z <= clip.X || clip.W <= clip.Y) continue;
                _gl.Scissor((int)clip.X, (int)(fbH - clip.W), (uint)(clip.Z - clip.X), (uint)(clip.W - clip.Y));
                _gl.BindTexture(TextureTarget.Texture2D, (uint)cmd.TextureId);
                _gl.DrawElementsBaseVertex(PrimitiveType.Triangles, cmd.ElemCount, DrawElementsType.UnsignedShort,
                    (void*)(cmd.IdxOffset * sizeof(ushort)), (int)cmd.VtxOffset);
            }
        }
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.ScissorTest);
    }

    public void MouseMove(float x, float y) => ImGui.GetIO().AddMousePosEvent(x, y);
    public void MouseButton(int button, bool down) { if (button < 3) ImGui.GetIO().AddMouseButtonEvent(button, down); }
    public void Wheel(float x, float y) => ImGui.GetIO().AddMouseWheelEvent(x, y);
    public void Text(uint codepoint) => ImGui.GetIO().AddInputCharacter(codepoint);
    public void TextUtf8(byte* utf8) => ImGuiNative.ImGuiIO_AddInputCharactersUTF8(ImGui.GetIO().NativePtr, utf8);

    public void KeyEvent(Key key, bool down)
    {
        var k = key switch
        {
            Key.Tab => ImGuiKey.Tab, Key.Left => ImGuiKey.LeftArrow, Key.Right => ImGuiKey.RightArrow, Key.Up => ImGuiKey.UpArrow,
            Key.Down => ImGuiKey.DownArrow, Key.Home => ImGuiKey.Home, Key.End => ImGuiKey.End, Key.Delete => ImGuiKey.Delete,
            Key.Backspace => ImGuiKey.Backspace, Key.Enter => ImGuiKey.Enter, Key.Escape => ImGuiKey.Escape, Key.Space => ImGuiKey.Space,
            Key.A => ImGuiKey.A, Key.C => ImGuiKey.C, Key.V => ImGuiKey.V, Key.X => ImGuiKey.X, Key.Z => ImGuiKey.Z,
            Key.Ctrl => ImGuiKey.ModCtrl, Key.Shift => ImGuiKey.ModShift, Key.Alt => ImGuiKey.ModAlt, Key.F11 => ImGuiKey.F11,
            _ => ImGuiKey.None,
        };
        if (k != ImGuiKey.None) ImGui.GetIO().AddKeyEvent(k, down);
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_font);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
        ImGui.DestroyContext();
    }
}
