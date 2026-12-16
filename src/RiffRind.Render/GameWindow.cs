using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using Silk.NET.OpenGL;
using static SDL.SDL3;

namespace RiffRind.Render;

/// <summary>
/// An SDL3 window with an OpenGL 3.3 core context (ADR 0010). The caller owns the loop:
/// <see cref="Pump"/>, draw, <see cref="Swap"/>. Main thread only.
/// </summary>
public sealed unsafe class GameWindow : IDisposable
{
    private readonly SDL_Window* _window;
    private readonly SDL_GLContextState* _context;
    private bool _vsync;

    /// <summary>The graphics context of this window.</summary>
    public Renderer Renderer { get; }
    public string Driver { get; }
    private GL Gl => Renderer.Gl;

    /// <summary>The clock <see cref="InputEvent.TimeNs"/> counts on (nanoseconds since the window library started).</summary>
    public static long TicksNs => (long)SDL_GetTicksNS();

    /// <summary>The text on the system clipboard (empty if there is none).</summary>
    public static string ClipboardText
    {
        get => SDL_GetClipboardText() ?? "";
        set => SDL_SetClipboardText(value);
    }

    /// <param name="samples">MSAA samples for the default framebuffer (0: none).</param>
    /// <param name="hidden">Never shown: a graphics context for drawing into <see cref="RenderTarget"/>s (tools).</param>
    /// <param name="app">The app's name, version and id (io.github.CheeseSolutions.RiffRind): the Wayland app id and
    /// the X11 WM_CLASS, which match the desktop file, so the desktop shows the app's icon and name.</param>
    /// <param name="framed">Borderless: the app draws its own frame (the window's buttons in its header); dragging
    /// <see cref="Regions"/> moves the window and its edges resize it.</param>
    public GameWindow(string title, int width, int height, bool vsync = true, int samples = 0, bool hidden = false,
        (string Name, string Version, string Id)? app = null, bool framed = false)
    {
        if (app is { } meta) SDL_SetAppMetadata(meta.Name, meta.Version, meta.Id);
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException($"SDL_Init: {SDL_GetError()}");
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, (int)SDL_GLProfile.SDL_GL_CONTEXT_PROFILE_CORE);
        if (OperatingSystem.IsMacOS()) SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_FLAGS, (int)SDL_GLContextFlag.SDL_GL_CONTEXT_FORWARD_COMPATIBLE_FLAG);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DEPTH_SIZE, 24);
        if (samples > 1)
        {
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_MULTISAMPLEBUFFERS, 1);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_MULTISAMPLESAMPLES, samples);
        }
        _window = SDL_CreateWindow(title, width, height,
            SDL_WindowFlags.SDL_WINDOW_OPENGL | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY
            | (hidden ? SDL_WindowFlags.SDL_WINDOW_HIDDEN : 0) | (framed ? SDL_WindowFlags.SDL_WINDOW_BORDERLESS : 0));
        if (_window is null) throw new InvalidOperationException($"SDL_CreateWindow: {SDL_GetError()}");
        if (framed)
        {
            Framed = true;
            _self = GCHandle.Alloc(this);
            // (Without a hit test the window could be neither moved nor resized: it is only logged.)
            if (!SDL_SetWindowHitTest(_window, &HitTest, GCHandle.ToIntPtr(_self))) Console.Error.WriteLine($"SDL_SetWindowHitTest: {SDL_GetError()}");
        }
        _context = SDL_GL_CreateContext(_window);
        if (_context is null) throw new InvalidOperationException($"SDL_GL_CreateContext: {SDL_GetError()}");
        SDL_GL_MakeCurrent(_window, _context);
        VSync = vsync;
        Renderer = new Renderer(GL.GetApi(name => SDL_GL_GetProcAddress(name)));
        Driver = SDL_GetCurrentVideoDriver() ?? "";
    }

    public bool CloseRequested { get; private set; }

    /// <summary>Borderless, with the app's own frame (see the constructor).</summary>
    public bool Framed { get; }
    /// <summary>Where dragging moves a framed window, in window units; the UI fills it every frame.</summary>
    public FrameRegions Regions { get; } = new();
    /// <summary>How far in from a framed window's edge a press resizes it, in window units.</summary>
    public const int ResizeEdge = 6;
    private GCHandle _self;

    public bool Maximized => (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0;
    /// <summary>The smallest size the window can be dragged to, in the desktop's units.</summary>
    private unsafe SDL_Cursor* _textCursor, _arrowCursor;
    private bool _textCursorShown;

    /// <summary>The pointer as the text cursor (an I-beam) or as the arrow.</summary>
    public unsafe bool TextCursor
    {
        set
        {
            if (value == _textCursorShown) return;
            _textCursorShown = value;
            if (_textCursor is null) _textCursor = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT);
            if (_arrowCursor is null) _arrowCursor = SDL_CreateSystemCursor(SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT);
            var cursor = value ? _textCursor : _arrowCursor;
            if (cursor is not null) SDL_SetCursor(cursor);
        }
    }

    public (int W, int H) MinimumSize { set => SDL_SetWindowMinimumSize(_window, value.W, value.H); }

    /// <summary>
    /// The window's icon from an RGBA picture, for where the desktop takes it from the window (X11, Windows, a run
    /// from the build folder); Wayland takes it from the desktop file and ignores this.
    /// </summary>
    public unsafe Picture Icon
    {
        set
        {
            if (value.Channels != 4) return;
            fixed (byte* pixels = value.Pixels)
            {
                var surface = SDL_CreateSurfaceFrom(value.Width, value.Height, BitConverter.IsLittleEndian ? SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888 : SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888, (nint)pixels, value.Width * 4);
                if (surface is null) return;
                SDL_SetWindowIcon(_window, surface);
                SDL_DestroySurface(surface);
            }
        }
    }
    public void Minimize() => SDL_MinimizeWindow(_window);
    public void ToggleMaximize()
    {
        if (Maximized) SDL_RestoreWindow(_window);
        else SDL_MaximizeWindow(_window);
    }
    private const ulong DoubleClickNs = 400_000_000;
    /// <summary>How long the compositor may hold the pointer for a click (not a move) on the handle.</summary>
    private const ulong ClickHoldNs = 700_000_000;
    private bool _toggleMaximize;
    /// <summary>When the pointer last left the window, when the hit test was last asked and where, when a click on the handle ended.</summary>
    private ulong _pointerLeftAt, _lastTestAt, _handleClickedAt;
    private int _lastTestX, _lastTestY;

    /// <summary>
    /// A double-click on <see cref="Regions"/> maximizes (or restores) the window. A press there starts the
    /// compositor's move, and the compositor keeps both press and release: the app sees neither. What it does see is
    /// the pointer leave as the move starts and come back as it ends, the hit test then asked again at the very spot
    /// it was last asked (it didn't move): that was a click on the handle. For a moment after it the spot is no
    /// handle, so a second press there reaches the app, and that is the double-click (<see cref="WatchPress"/>).
    /// Windows does it itself: the band is its caption.
    /// </summary>
    private bool ClickedHandleJustNow(int x, int y)
    {
        var now = SDL_GetTicksNS();
        var back = _pointerLeftAt > _lastTestAt && now - _pointerLeftAt < ClickHoldNs && x == _lastTestX && y == _lastTestY;
        (_lastTestAt, _lastTestX, _lastTestY) = (now, x, y);
        if (back) _handleClickedAt = now;
        return _handleClickedAt != 0 && now - _handleClickedAt < DoubleClickNs;
    }

    /// <summary>The second press of a double-click on the handle (see <see cref="ClickedHandleJustNow"/>).</summary>
    private void WatchPress(in SDL_MouseButtonEvent b)
    {
        var now = SDL_GetTicksNS();
        var second = _handleClickedAt != 0 && now - _handleClickedAt < DoubleClickNs && Regions.Drags(b.x, b.y);
        if (!second) return;
        _handleClickedAt = 0;
        _toggleMaximize = true;
    }

    /// <summary>As if the window's close button was pressed: <see cref="Pump"/> returns false from now on.</summary>
    public void RequestClose() => CloseRequested = true;

    /// <summary>
    /// Asked by SDL as the pointer is pressed (on the main thread, while events are pumped): the edges resize a framed
    /// window that is neither maximized nor fullscreen, <see cref="Regions"/> moves it, the rest is the app's.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static SDL_HitTestResult HitTest(SDL_Window* window, SDL_Point* point, IntPtr data)
    {
        if (GCHandle.FromIntPtr(data).Target is not GameWindow self) return SDL_HitTestResult.SDL_HITTEST_NORMAL;
        var flags = SDL_GetWindowFlags(window);
        var (x, y) = (point->x, point->y);
        if ((flags & (SDL_WindowFlags.SDL_WINDOW_FULLSCREEN | SDL_WindowFlags.SDL_WINDOW_MAXIMIZED)) == 0)
        {
            int w, h;
            SDL_GetWindowSize(window, &w, &h);
            var (left, right, top, bottom) = (x < ResizeEdge, x >= w - ResizeEdge, y < ResizeEdge, y >= h - ResizeEdge);
            if (top && left) return SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPLEFT;
            if (top && right) return SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPRIGHT;
            if (bottom && left) return SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMLEFT;
            if (bottom && right) return SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMRIGHT;
            if (top) return SDL_HitTestResult.SDL_HITTEST_RESIZE_TOP;
            if (bottom) return SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOM;
            if (left) return SDL_HitTestResult.SDL_HITTEST_RESIZE_LEFT;
            if (right) return SDL_HitTestResult.SDL_HITTEST_RESIZE_RIGHT;
        }
        if ((flags & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) == 0 && self.Regions.Drags(x, y))
            return !OperatingSystem.IsWindows() && self.ClickedHandleJustNow(x, y) ? SDL_HitTestResult.SDL_HITTEST_NORMAL : SDL_HitTestResult.SDL_HITTEST_DRAGGABLE;
        return SDL_HitTestResult.SDL_HITTEST_NORMAL;
    }

    /// <summary>Handles all pending events; false once the window should close.</summary>
    public bool Pump(IWindowEvents? handler)
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_QUIT or SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED) CloseRequested = true;
            if (Framed && type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == SDL_BUTTON_LEFT) WatchPress(e.button);
            if (Framed && type == SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE) _pointerLeftAt = SDL_GetTicksNS();
            if (handler is not null) Translate(e, handler);
        }
        if (_toggleMaximize)
        {
            _toggleMaximize = false;
            ToggleMaximize();
        }
        return !CloseRequested;
    }

    private static void Translate(in SDL_Event e, IWindowEvents handler)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                handler.Handle(new InputEvent { Kind = InputKind.PointerMove, X = e.motion.x, Y = e.motion.y, TimeNs = (long)e.motion.timestamp });
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                PointerButton? button = e.button.button switch
                {
                    1 => PointerButton.Left,
                    3 => PointerButton.Right,
                    2 => PointerButton.Middle,
                    4 => PointerButton.X1,
                    5 => PointerButton.X2,
                    _ => null,
                };
                if (button is { } b)
                {
                    handler.Handle(new InputEvent
                    {
                        Kind = e.button.down ? InputKind.PointerDown : InputKind.PointerUp,
                        Button = b,
                        X = e.button.x,
                        Y = e.button.y,
                        TimeNs = (long)e.button.timestamp,
                    });
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                handler.Handle(new InputEvent { Kind = InputKind.Wheel, X = e.wheel.x, Y = e.wheel.y, TimeNs = (long)e.wheel.timestamp });
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                handler.Handle(new InputEvent { Kind = InputKind.PointerLeave });
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                handler.Handle(new InputEvent { Kind = InputKind.FocusGained });
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                handler.Handle(new InputEvent { Kind = InputKind.FocusLost });
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                // UTF-8, zero-terminated; one event per character.
                var text = System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(e.text.text);
                while (text.Length > 0 && System.Text.Rune.DecodeFromUtf8(text, out var rune, out var used) == System.Buffers.OperationStatus.Done)
                {
                    handler.Handle(new InputEvent { Kind = InputKind.Text, Char = rune, TimeNs = (long)e.text.timestamp });
                    text = text[used..];
                }
                break;
            case SDL_EventType.SDL_EVENT_DROP_FILE:
                if (System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)e.drop.data) is { Length: > 0 } dropped)
                    handler.Handle(new InputEvent { Kind = InputKind.Drop, Text = dropped, TimeNs = (long)e.drop.timestamp });
                break;
            case SDL_EventType.SDL_EVENT_TEXT_EDITING:
                handler.Handle(new InputEvent { Kind = InputKind.Composition, Text = e.edit.GetText() ?? "", TimeNs = (long)e.edit.timestamp });
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN:
            case SDL_EventType.SDL_EVENT_KEY_UP:
                var mod = e.key.mod;
                var mods = ((mod & SDL_Keymod.SDL_KMOD_CTRL) != 0 ? KeyMods.Ctrl : 0) | ((mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0 ? KeyMods.Shift : 0)
                    | ((mod & SDL_Keymod.SDL_KMOD_ALT) != 0 ? KeyMods.Alt : 0) | ((mod & SDL_Keymod.SDL_KMOD_GUI) != 0 ? KeyMods.Super : 0);
                handler.Handle(new InputEvent
                {
                    Kind = e.key.down ? InputKind.KeyDown : InputKind.KeyUp,
                    Key = Map(e.key.key),
                    Scan = Map(e.key.scancode),
                    Mods = mods,
                    Repeat = e.key.repeat,
                    TimeNs = (long)e.key.timestamp,
                });
                break;
        }
    }

    /// <summary>
    /// Whether typed characters are asked for (<see cref="InputKind.Text"/>). On only while text is typed: an input
    /// method that is listening may keep key presses to itself (a held letter offering its accents), and keys used
    /// by their place (notes on the letter rows) then never arrive as held.
    /// </summary>
    public bool TextInput
    {
        get => _textInput;
        set
        {
            if (_textInput == value) return;
            _textInput = value;
            if (value) SDL_StartTextInput(_window); else SDL_StopTextInput(_window);
        }
    }
    private bool _textInput;

    /// <summary>Where text is typed, in the window's logical units: an input method puts its window beside it.</summary>
    public void SetTextArea(float x, float y, float width, float height)
    {
        var area = (X: (int)x, Y: (int)y, W: Math.Max(1, (int)width), H: Math.Max(1, (int)height));
        if (area == _textArea) return;
        _textArea = area;
        var rect = new SDL_Rect { x = area.X, y = area.Y, w = area.W, h = area.H };
        SDL_SetTextInputArea(_window, &rect, 0);
    }
    private (int X, int Y, int W, int H) _textArea;

    /// <summary>SDL's scancodes are USB usage ids: letters from 4, digits 1..9, 0 from 30, punctuation as listed.</summary>
    private static Scan Map(SDL_Scancode s) => (int)s switch
    {
        >= 4 and <= 29 => Scan.A + ((int)s - 4),
        >= 30 and <= 39 => Scan.D1 + ((int)s - 30),
        45 => Scan.Minus,
        46 => Scan.Equals,
        47 => Scan.LeftBracket,
        48 => Scan.RightBracket,
        49 => Scan.Backslash,
        51 => Scan.Semicolon,
        52 => Scan.Apostrophe,
        53 => Scan.Grave,
        54 => Scan.Comma,
        55 => Scan.Period,
        56 => Scan.Slash,
        _ => Scan.None,
    };

    private static Key Map(SDL_Keycode k)
    {
        if (k >= SDL_Keycode.SDLK_A && k <= SDL_Keycode.SDLK_Z) return Key.A + (int)(k - SDL_Keycode.SDLK_A);
        if (k >= SDL_Keycode.SDLK_0 && k <= SDL_Keycode.SDLK_9) return Key.D0 + (int)(k - SDL_Keycode.SDLK_0);
        if (k >= SDL_Keycode.SDLK_F1 && k <= SDL_Keycode.SDLK_F12) return Key.F1 + (int)(k - SDL_Keycode.SDLK_F1);
        return k switch
        {
            SDL_Keycode.SDLK_TAB => Key.Tab,
            SDL_Keycode.SDLK_LEFT => Key.Left,
            SDL_Keycode.SDLK_RIGHT => Key.Right,
            SDL_Keycode.SDLK_UP => Key.Up,
            SDL_Keycode.SDLK_DOWN => Key.Down,
            SDL_Keycode.SDLK_PAGEUP => Key.PageUp,
            SDL_Keycode.SDLK_PAGEDOWN => Key.PageDown,
            SDL_Keycode.SDLK_HOME => Key.Home,
            SDL_Keycode.SDLK_END => Key.End,
            SDL_Keycode.SDLK_INSERT => Key.Insert,
            SDL_Keycode.SDLK_DELETE => Key.Delete,
            SDL_Keycode.SDLK_BACKSPACE => Key.Backspace,
            SDL_Keycode.SDLK_SPACE => Key.Space,
            SDL_Keycode.SDLK_RETURN => Key.Enter,
            SDL_Keycode.SDLK_KP_ENTER => Key.KeypadEnter,
            SDL_Keycode.SDLK_ESCAPE => Key.Escape,
            SDL_Keycode.SDLK_LCTRL => Key.LeftCtrl,
            SDL_Keycode.SDLK_RCTRL => Key.RightCtrl,
            SDL_Keycode.SDLK_LSHIFT => Key.LeftShift,
            SDL_Keycode.SDLK_RSHIFT => Key.RightShift,
            SDL_Keycode.SDLK_LALT => Key.LeftAlt,
            SDL_Keycode.SDLK_RALT => Key.RightAlt,
            SDL_Keycode.SDLK_LGUI => Key.LeftSuper,
            SDL_Keycode.SDLK_RGUI => Key.RightSuper,
            SDL_Keycode.SDLK_MINUS => Key.Minus,
            SDL_Keycode.SDLK_EQUALS => Key.Equals,
            SDL_Keycode.SDLK_PERIOD => Key.Period,
            SDL_Keycode.SDLK_COMMA => Key.Comma,
            SDL_Keycode.SDLK_SLASH => Key.Slash,
            SDL_Keycode.SDLK_SEMICOLON => Key.Semicolon,
            _ => Key.None,
        };
    }

    /// <summary>
    /// Starts a frame on the window: the whole framebuffer, cleared to <paramref name="clear"/>. False while there
    /// is nothing to draw on (minimized).
    /// </summary>
    public bool BeginFrame(System.Numerics.Vector3 clear)
    {
        var (w, h) = FramebufferSize;
        if (Minimized || w <= 0 || h <= 0) return false;
        Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        Gl.Viewport(0, 0, (uint)w, (uint)h);
        Gl.ClearColor(clear.X, clear.Y, clear.Z, 1f);
        Gl.Clear(ClearBufferMask.ColorBufferBit);
        return true;
    }

    public void Swap() => SDL_GL_SwapWindow(_window);

    /// <summary>Window size in logical units (what input coordinates use).</summary>
    public (int W, int H) Size
    {
        get { int w, h; SDL_GetWindowSize(_window, &w, &h); return (w, h); }
    }

    public (int W, int H) FramebufferSize
    {
        get { int w, h; SDL_GetWindowSizeInPixels(_window, &w, &h); return (w, h); }
    }

    public bool Minimized => (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0;

    public double RefreshHz
    {
        get
        {
            var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(_window));
            return mode is not null && mode->refresh_rate > 0 ? mode->refresh_rate : 60;
        }
    }

    public bool VSync
    {
        get => _vsync;
        set { _vsync = value; SDL_GL_SetSwapInterval(value ? 1 : 0); }
    }

    /// <summary>The desktop's light or dark preference: true for dark, false for light, null when it says neither.</summary>
    public static bool? SystemPrefersDark => SDL_GetSystemTheme() switch
    {
        SDL_SystemTheme.SDL_SYSTEM_THEME_DARK => true,
        SDL_SystemTheme.SDL_SYSTEM_THEME_LIGHT => false,
        _ => null,
    };

    public bool Fullscreen
    {
        get => (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0;
        set => SDL_SetWindowFullscreen(_window, value);
    }

    /// <summary>Writes the current back buffer as a binary PPM (tests and docs; call before <see cref="Swap"/>).</summary>
    public void Screenshot(string path)
    {
        var (w, h) = FramebufferSize;
        var pixels = new byte[w * h * 3];
        Gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        Gl.ReadPixels<byte>(0, 0, (uint)w, (uint)h, PixelFormat.Rgb, PixelType.UnsignedByte, pixels);
        using var file = File.Create(path);
        file.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {w} {h} 255\n"));
        for (var y = h - 1; y >= 0; y--) file.Write(pixels, y * w * 3, w * 3);
    }

    public void SetTitle(string title) => SDL_SetWindowTitle(_window, title);

    public void Dispose()
    {
        SDL_GL_DestroyContext(_context);
        SDL_DestroyWindow(_window);
        if (_self.IsAllocated) _self.Free();
        SDL_Quit();
    }
}
