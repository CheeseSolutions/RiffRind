using SDL;
using Silk.NET.OpenGL;
using static SDL.SDL3;

namespace Fretbuzz.Render;

/// <summary>Receives the window's events (ImGui, later the game's own input).</summary>
public interface IWindowEvents
{
    void Handle(in SDL_Event e);
}

/// <summary>
/// An SDL3 window with an OpenGL 3.3 core context (ADR 0010). The caller owns the loop:
/// <see cref="Pump"/>, draw, <see cref="Swap"/>. Main thread only.
/// </summary>
public sealed unsafe class GameWindow : IDisposable
{
    private readonly SDL_Window* _window;
    private readonly SDL_GLContextState* _context;
    private bool _vsync;

    public GL Gl { get; }
    public string Driver { get; }

    /// <param name="samples">MSAA samples for the default framebuffer (0: none).</param>
    public GameWindow(string title, int width, int height, bool vsync = true, int samples = 0)
    {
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
            SDL_WindowFlags.SDL_WINDOW_OPENGL | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        if (_window is null) throw new InvalidOperationException($"SDL_CreateWindow: {SDL_GetError()}");
        _context = SDL_GL_CreateContext(_window);
        if (_context is null) throw new InvalidOperationException($"SDL_GL_CreateContext: {SDL_GetError()}");
        SDL_GL_MakeCurrent(_window, _context);
        VSync = vsync;
        SDL_StartTextInput(_window);
        Gl = GL.GetApi(name => SDL_GL_GetProcAddress(name));
        Driver = SDL_GetCurrentVideoDriver() ?? "";
    }

    public bool CloseRequested { get; private set; }

    /// <summary>Handles all pending events; false once the window should close.</summary>
    public bool Pump(IWindowEvents? handler)
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_QUIT or SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED) CloseRequested = true;
            handler?.Handle(e);
        }
        return !CloseRequested;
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
        fixed (byte* p = pixels) Gl.ReadPixels(0, 0, (uint)w, (uint)h, PixelFormat.Rgb, PixelType.UnsignedByte, p);
        using var file = File.Create(path);
        file.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {w} {h} 255\n"));
        for (var y = h - 1; y >= 0; y--) file.Write(pixels, y * w * 3, w * 3);
    }

    public void SetTitle(string title) => SDL_SetWindowTitle(_window, title);

    public void Dispose()
    {
        SDL_GL_DestroyContext(_context);
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }
}
