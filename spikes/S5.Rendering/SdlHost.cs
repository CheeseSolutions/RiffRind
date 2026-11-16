using static SDL.SDL3;
using SDL;

namespace S5.Rendering;

/// <summary>SDL3 (ppy.SDL3-CS bindings) with an OpenGL context.</summary>
internal sealed unsafe class SdlHost : IHost
{
    private readonly SDL_Window* _window;
    private readonly SDL_GLContextState* _context;

    public SdlHost(int w, int h, bool vsync, int samples, string? driver)
    {
        if (driver is not null) SDL_SetHint(SDL_HINT_VIDEO_DRIVER, driver);
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException($"SDL_Init: {SDL_GetError()}");
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, (int)SDL_GLProfile.SDL_GL_CONTEXT_PROFILE_CORE);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DEPTH_SIZE, 24);
        if (samples > 1)
        {
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_MULTISAMPLEBUFFERS, 1);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_MULTISAMPLESAMPLES, samples);
        }
        _window = SDL_CreateWindow("S5 · SDL3", w, h,
            SDL_WindowFlags.SDL_WINDOW_OPENGL | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        if (_window is null) throw new InvalidOperationException($"SDL_CreateWindow: {SDL_GetError()}");
        _context = SDL_GL_CreateContext(_window);
        if (_context is null) throw new InvalidOperationException($"SDL_GL_CreateContext: {SDL_GetError()}");
        SDL_GL_MakeCurrent(_window, _context);
        SetVSync(vsync);
        SDL_StartTextInput(_window);
        var v = SDL_GetVersion();
        Description = $"SDL {v / 1000000}.{v / 1000 % 1000}.{v % 1000} (ppy.SDL3-CS) on {SDL_GetCurrentVideoDriver()}";
    }

    public string Description { get; }
    public Func<string, nint> GetProcAddress => name => SDL_GL_GetProcAddress(name);

    public bool Pump(IInputSink input)
    {
        SDL_Event e;
        var alive = true;
        while (SDL_PollEvent(&e))
        {
            switch ((SDL_EventType)e.type)
            {
                case SDL_EventType.SDL_EVENT_QUIT:
                case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                    alive = false;
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                    input.MouseMove(e.motion.x, e.motion.y);
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                    input.MouseButton(e.button.button switch { 1 => 0, 3 => 1, 2 => 2, _ => 3 }, e.button.down);
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                    input.Wheel(e.wheel.x, e.wheel.y);
                    break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN:
                case SDL_EventType.SDL_EVENT_KEY_UP:
                    input.KeyEvent(Map(e.key.key), e.key.down);
                    break;
                case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                    input.TextUtf8(e.text.text);
                    break;
            }
        }
        return alive;
    }

    private static Key Map(SDL_Keycode k) => k switch
    {
        SDL_Keycode.SDLK_TAB => Key.Tab, SDL_Keycode.SDLK_LEFT => Key.Left, SDL_Keycode.SDLK_RIGHT => Key.Right,
        SDL_Keycode.SDLK_UP => Key.Up, SDL_Keycode.SDLK_DOWN => Key.Down, SDL_Keycode.SDLK_HOME => Key.Home, SDL_Keycode.SDLK_END => Key.End,
        SDL_Keycode.SDLK_DELETE => Key.Delete, SDL_Keycode.SDLK_BACKSPACE => Key.Backspace, SDL_Keycode.SDLK_RETURN => Key.Enter,
        SDL_Keycode.SDLK_ESCAPE => Key.Escape, SDL_Keycode.SDLK_SPACE => Key.Space, SDL_Keycode.SDLK_A => Key.A, SDL_Keycode.SDLK_C => Key.C,
        SDL_Keycode.SDLK_V => Key.V, SDL_Keycode.SDLK_X => Key.X, SDL_Keycode.SDLK_Z => Key.Z,
        SDL_Keycode.SDLK_LCTRL or SDL_Keycode.SDLK_RCTRL => Key.Ctrl, SDL_Keycode.SDLK_LSHIFT or SDL_Keycode.SDLK_RSHIFT => Key.Shift,
        SDL_Keycode.SDLK_LALT or SDL_Keycode.SDLK_RALT => Key.Alt, SDL_Keycode.SDLK_F11 => Key.F11,
        _ => Key.None,
    };

    public void Swap() => SDL_GL_SwapWindow(_window);

    public (int W, int H) WindowSize
    {
        get { int w, h; SDL_GetWindowSize(_window, &w, &h); return (w, h); }
    }

    public (int W, int H) FramebufferSize
    {
        get { int w, h; SDL_GetWindowSizeInPixels(_window, &w, &h); return (w, h); }
    }

    public double RefreshHz
    {
        get
        {
            var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(_window));
            return mode is not null && mode->refresh_rate > 0 ? mode->refresh_rate : 60;
        }
    }

    public void SetVSync(bool on) => SDL_GL_SetSwapInterval(on ? 1 : 0);
    public void SetSize(int w, int h) => SDL_SetWindowSize(_window, w, h);
    public void ToggleFullscreen() => SDL_SetWindowFullscreen(_window, (SDL_GetWindowFlags(_window) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) == 0);

    public void Dispose()
    {
        SDL_GL_DestroyContext(_context);
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }
}
