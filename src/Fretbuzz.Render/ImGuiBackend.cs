using System.Numerics;
using System.Runtime.InteropServices;
using ImGuiNET;
using SDL;
using Silk.NET.OpenGL;
using static SDL.SDL3;

namespace Fretbuzz.Render;

/// <summary>
/// Dear ImGui on SDL3 + OpenGL 3.3: input from the window's events, mouse cursors, clipboard, and a renderer that
/// only uploads ImGui's own buffers (no managed allocation per frame).
/// </summary>
public sealed unsafe class ImGuiBackend : IWindowEvents, IDisposable
{
    private readonly GL _gl;
    private readonly uint _program, _vao, _vbo, _ebo, _font;
    private readonly int _uProj;
    private readonly byte[] _utf8 = new byte[2048];
    private readonly SDL_Cursor*[] _cursors = new SDL_Cursor*[(int)ImGuiMouseCursor.COUNT];
    private ImGuiMouseCursor _cursor = ImGuiMouseCursor.Arrow;
    private static nint _clipboard;

    public ImGuiBackend(Renderer renderer)
    {
        var gl = _gl = renderer.Gl;
        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.HasMouseCursors;
        io.NativePtr->IniFilename = null;
        var platform = ImGui.GetPlatformIO();
        platform.Platform_GetClipboardTextFn = (nint)(delegate* unmanaged<nint, byte*>)&GetClipboard;
        platform.Platform_SetClipboardTextFn = (nint)(delegate* unmanaged<nint, byte*, void>)&SetClipboard;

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

        _program = Shaders.Program(gl, """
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

        _cursors[(int)ImGuiMouseCursor.Arrow] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT);
        _cursors[(int)ImGuiMouseCursor.TextInput] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT);
        _cursors[(int)ImGuiMouseCursor.ResizeAll] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE);
        _cursors[(int)ImGuiMouseCursor.ResizeNS] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE);
        _cursors[(int)ImGuiMouseCursor.ResizeEW] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE);
        _cursors[(int)ImGuiMouseCursor.ResizeNESW] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE);
        _cursors[(int)ImGuiMouseCursor.ResizeNWSE] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE);
        _cursors[(int)ImGuiMouseCursor.Hand] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER);
        _cursors[(int)ImGuiMouseCursor.NotAllowed] = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED);
    }

    [UnmanagedCallersOnly]
    private static byte* GetClipboard(nint context)
    {
        // ImGui copies the text right away; keep one native copy alive until the next call.
        if (_clipboard != 0) SDL_free((void*)_clipboard);
        _clipboard = (nint)Unsafe_SDL_GetClipboardText();
        return (byte*)_clipboard;
    }

    [UnmanagedCallersOnly]
    private static void SetClipboard(nint context, byte* text) => SDL_SetClipboardText(text);

    /// <summary>Starts an ImGui frame for a window of <paramref name="size"/> logical units.</summary>
    public void NewFrame((int W, int H) size, (int W, int H) framebuffer, float dt)
    {
        var io = ImGui.GetIO();
        io.DisplaySize = new Vector2(size.W, size.H);
        io.DisplayFramebufferScale = size.W > 0 ? new Vector2((float)framebuffer.W / size.W, (float)framebuffer.H / size.H) : Vector2.One;
        io.DeltaTime = dt > 0 ? dt : 1 / 60f;
        ImGui.NewFrame();
    }

    /// <summary>Text without allocating (UTF-8 into a reused buffer).</summary>
    public void Text(ReadOnlySpan<char> text)
    {
        var n = System.Text.Encoding.UTF8.GetBytes(text[..Math.Min(text.Length, _utf8.Length / 3)], _utf8);
        fixed (byte* p = _utf8) ImGuiNative.igTextUnformatted(p, p + n);
    }

    public void Render((int W, int H) framebuffer)
    {
        ImGui.Render();
        UpdateCursor();
        var data = ImGui.GetDrawData();
        if (data.CmdListsCount == 0) return;
        _gl.Enable(EnableCap.Blend);
        _gl.BlendEquation(BlendEquationModeEXT.FuncAdd);
        _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.Viewport(0, 0, (uint)framebuffer.W, (uint)framebuffer.H);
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
                if (cmd.UserCallback != 0) continue;
                var clip = (cmd.ClipRect - new Vector4(pos, pos.X, pos.Y)) * new Vector4(scale, scale.X, scale.Y);
                if (clip.Z <= clip.X || clip.W <= clip.Y) continue;
                _gl.Scissor((int)clip.X, (int)(framebuffer.H - clip.W), (uint)(clip.Z - clip.X), (uint)(clip.W - clip.Y));
                _gl.BindTexture(TextureTarget.Texture2D, (uint)cmd.TextureId);
                _gl.DrawElementsBaseVertex(PrimitiveType.Triangles, cmd.ElemCount, DrawElementsType.UnsignedShort,
                    (void*)(cmd.IdxOffset * sizeof(ushort)), (int)cmd.VtxOffset);
            }
        }
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.ScissorTest);
    }

    private void UpdateCursor()
    {
        var cursor = ImGui.GetMouseCursor();
        if (cursor == _cursor) return;
        _cursor = cursor;
        if (cursor == ImGuiMouseCursor.None) { SDL_HideCursor(); return; }
        SDL_ShowCursor();
        var c = (int)cursor >= 0 && (int)cursor < _cursors.Length && _cursors[(int)cursor] is not null ? _cursors[(int)cursor] : _cursors[0];
        SDL_SetCursor(c);
    }

    /// <summary>Shows <paramref name="texture"/> (e.g. a <see cref="RenderTarget"/>) as an ImGui image of <paramref name="size"/>.</summary>
    public static void Image(TextureHandle texture, Vector2 size) =>
        ImGui.Image((nint)texture.Id, size, new Vector2(0, 1), new Vector2(1, 0)); // textures are bottom row first

    public void Handle(in InputEvent e)
    {
        var io = ImGui.GetIO();
        switch (e.Kind)
        {
            case InputKind.PointerMove:
                io.AddMousePosEvent(e.X, e.Y);
                break;
            case InputKind.PointerDown:
            case InputKind.PointerUp:
                io.AddMouseButtonEvent((int)e.Button, e.Kind == InputKind.PointerDown);
                break;
            case InputKind.Wheel:
                io.AddMouseWheelEvent(-e.X, e.Y);
                break;
            case InputKind.PointerLeave:
                io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
                break;
            case InputKind.FocusGained:
            case InputKind.FocusLost:
                io.AddFocusEvent(e.Kind == InputKind.FocusGained);
                break;
            case InputKind.Text:
                io.AddInputCharacter((uint)e.Char.Value);
                break;
            case InputKind.KeyDown:
            case InputKind.KeyUp:
                io.AddKeyEvent(ImGuiKey.ModCtrl, (e.Mods & KeyMods.Ctrl) != 0);
                io.AddKeyEvent(ImGuiKey.ModShift, (e.Mods & KeyMods.Shift) != 0);
                io.AddKeyEvent(ImGuiKey.ModAlt, (e.Mods & KeyMods.Alt) != 0);
                io.AddKeyEvent(ImGuiKey.ModSuper, (e.Mods & KeyMods.Super) != 0);
                var key = Map(e.Key);
                if (key != ImGuiKey.None) io.AddKeyEvent(key, e.Kind == InputKind.KeyDown);
                break;
        }
    }

    private static ImGuiKey Map(Key k)
    {
        if (k >= Key.A && k <= Key.Z) return ImGuiKey.A + (k - Key.A);
        if (k >= Key.D0 && k <= Key.D9) return ImGuiKey._0 + (k - Key.D0);
        if (k >= Key.F1 && k <= Key.F12) return ImGuiKey.F1 + (k - Key.F1);
        return k switch
        {
            Key.Tab => ImGuiKey.Tab, Key.Left => ImGuiKey.LeftArrow, Key.Right => ImGuiKey.RightArrow, Key.Up => ImGuiKey.UpArrow,
            Key.Down => ImGuiKey.DownArrow, Key.PageUp => ImGuiKey.PageUp, Key.PageDown => ImGuiKey.PageDown, Key.Home => ImGuiKey.Home,
            Key.End => ImGuiKey.End, Key.Insert => ImGuiKey.Insert, Key.Delete => ImGuiKey.Delete, Key.Backspace => ImGuiKey.Backspace,
            Key.Space => ImGuiKey.Space, Key.Enter => ImGuiKey.Enter, Key.KeypadEnter => ImGuiKey.KeypadEnter, Key.Escape => ImGuiKey.Escape,
            Key.LeftCtrl => ImGuiKey.LeftCtrl, Key.RightCtrl => ImGuiKey.RightCtrl, Key.LeftShift => ImGuiKey.LeftShift,
            Key.RightShift => ImGuiKey.RightShift, Key.LeftAlt => ImGuiKey.LeftAlt, Key.RightAlt => ImGuiKey.RightAlt,
            Key.LeftSuper => ImGuiKey.LeftSuper, Key.RightSuper => ImGuiKey.RightSuper, Key.Minus => ImGuiKey.Minus, Key.Equals => ImGuiKey.Equal,
            Key.Period => ImGuiKey.Period, Key.Comma => ImGuiKey.Comma, Key.Slash => ImGuiKey.Slash, Key.Semicolon => ImGuiKey.Semicolon,
            _ => ImGuiKey.None,
        };
    }

    public void Dispose()
    {
        foreach (var c in _cursors) if (c is not null) SDL_DestroyCursor(c);
        _gl.DeleteTexture(_font);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
        ImGui.DestroyContext();
    }
}
