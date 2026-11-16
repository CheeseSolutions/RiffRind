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

    public ImGuiBackend(GL gl)
    {
        _gl = gl;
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

    public void Handle(in SDL_Event e)
    {
        var io = ImGui.GetIO();
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                io.AddMousePosEvent(e.motion.x, e.motion.y);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                var button = e.button.button switch { 1 => 0, 3 => 1, 2 => 2, 4 => 3, 5 => 4, _ => -1 };
                if (button >= 0) io.AddMouseButtonEvent(button, e.button.down);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                io.AddMouseWheelEvent(-e.wheel.x, e.wheel.y);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                io.AddFocusEvent((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                ImGuiNative.ImGuiIO_AddInputCharactersUTF8(io.NativePtr, e.text.text);
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN:
            case SDL_EventType.SDL_EVENT_KEY_UP:
                var mod = e.key.mod;
                io.AddKeyEvent(ImGuiKey.ModCtrl, (mod & SDL_Keymod.SDL_KMOD_CTRL) != 0);
                io.AddKeyEvent(ImGuiKey.ModShift, (mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
                io.AddKeyEvent(ImGuiKey.ModAlt, (mod & SDL_Keymod.SDL_KMOD_ALT) != 0);
                io.AddKeyEvent(ImGuiKey.ModSuper, (mod & SDL_Keymod.SDL_KMOD_GUI) != 0);
                var key = Map(e.key.key);
                if (key != ImGuiKey.None) io.AddKeyEvent(key, e.key.down);
                break;
        }
    }

    internal static ImGuiKey Map(SDL_Keycode k)
    {
        if (k >= SDL_Keycode.SDLK_A && k <= SDL_Keycode.SDLK_Z) return ImGuiKey.A + (int)(k - SDL_Keycode.SDLK_A);
        if (k >= SDL_Keycode.SDLK_0 && k <= SDL_Keycode.SDLK_9) return ImGuiKey._0 + (int)(k - SDL_Keycode.SDLK_0);
        if (k >= SDL_Keycode.SDLK_F1 && k <= SDL_Keycode.SDLK_F12) return ImGuiKey.F1 + (int)(k - SDL_Keycode.SDLK_F1);
        return k switch
        {
            SDL_Keycode.SDLK_TAB => ImGuiKey.Tab, SDL_Keycode.SDLK_LEFT => ImGuiKey.LeftArrow, SDL_Keycode.SDLK_RIGHT => ImGuiKey.RightArrow,
            SDL_Keycode.SDLK_UP => ImGuiKey.UpArrow, SDL_Keycode.SDLK_DOWN => ImGuiKey.DownArrow, SDL_Keycode.SDLK_PAGEUP => ImGuiKey.PageUp,
            SDL_Keycode.SDLK_PAGEDOWN => ImGuiKey.PageDown, SDL_Keycode.SDLK_HOME => ImGuiKey.Home, SDL_Keycode.SDLK_END => ImGuiKey.End,
            SDL_Keycode.SDLK_INSERT => ImGuiKey.Insert, SDL_Keycode.SDLK_DELETE => ImGuiKey.Delete, SDL_Keycode.SDLK_BACKSPACE => ImGuiKey.Backspace,
            SDL_Keycode.SDLK_SPACE => ImGuiKey.Space, SDL_Keycode.SDLK_RETURN => ImGuiKey.Enter, SDL_Keycode.SDLK_KP_ENTER => ImGuiKey.KeypadEnter,
            SDL_Keycode.SDLK_ESCAPE => ImGuiKey.Escape, SDL_Keycode.SDLK_LCTRL => ImGuiKey.LeftCtrl, SDL_Keycode.SDLK_RCTRL => ImGuiKey.RightCtrl,
            SDL_Keycode.SDLK_LSHIFT => ImGuiKey.LeftShift, SDL_Keycode.SDLK_RSHIFT => ImGuiKey.RightShift, SDL_Keycode.SDLK_LALT => ImGuiKey.LeftAlt,
            SDL_Keycode.SDLK_RALT => ImGuiKey.RightAlt, SDL_Keycode.SDLK_LGUI => ImGuiKey.LeftSuper, SDL_Keycode.SDLK_RGUI => ImGuiKey.RightSuper,
            SDL_Keycode.SDLK_MINUS => ImGuiKey.Minus, SDL_Keycode.SDLK_EQUALS => ImGuiKey.Equal, SDL_Keycode.SDLK_PERIOD => ImGuiKey.Period,
            SDL_Keycode.SDLK_COMMA => ImGuiKey.Comma, SDL_Keycode.SDLK_SLASH => ImGuiKey.Slash, SDL_Keycode.SDLK_SEMICOLON => ImGuiKey.Semicolon,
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
