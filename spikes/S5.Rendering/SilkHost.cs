using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using SilkKey = Silk.NET.Input.Key;

namespace S5.Rendering;

/// <summary>Silk.NET windowing (GLFW 3.4 underneath), driven by our own loop.</summary>
internal sealed class SilkHost : IHost
{
    private readonly IWindow _window;
    private readonly IInputContext _input;
    private IInputSink? _sink;

    public SilkHost(int w, int h, bool vsync, int samples)
    {
        var options = WindowOptions.Default with
        {
            Size = new Vector2D<int>(w, h),
            Title = "S5 · Silk.NET (GLFW)",
            VSync = vsync,
            Samples = samples,
            PreferredDepthBufferBits = 24,
            API = Environment.GetEnvironmentVariable("S5_SILK_API") == "default" ? GraphicsAPI.Default
                : new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3)),
            ShouldSwapAutomatically = false,
        };
        _window = Window.Create(options);
        _window.Initialize();
        _input = _window.CreateInput();
        foreach (var mouse in _input.Mice)
        {
            mouse.MouseMove += (_, p) => _sink?.MouseMove(p.X, p.Y);
            mouse.MouseDown += (_, b) => _sink?.MouseButton(Button(b), true);
            mouse.MouseUp += (_, b) => _sink?.MouseButton(Button(b), false);
            mouse.Scroll += (_, s) => _sink?.Wheel(s.X, s.Y);
        }
        foreach (var keyboard in _input.Keyboards)
        {
            keyboard.KeyDown += (_, k, _) => _sink?.KeyEvent(Map(k), true);
            keyboard.KeyUp += (_, k, _) => _sink?.KeyEvent(Map(k), false);
            keyboard.KeyChar += (_, c) => _sink?.Text(c);
        }
        var kind = _window.Native?.Kind ?? 0;
        var platform = kind.HasFlag(Silk.NET.Core.Contexts.NativeWindowFlags.Wayland) ? "Wayland"
            : kind.HasFlag(Silk.NET.Core.Contexts.NativeWindowFlags.X11) ? "X11"
            : kind.HasFlag(Silk.NET.Core.Contexts.NativeWindowFlags.Win32) ? "Win32" : kind.ToString();
        Description = $"Silk.NET 2.22 / GLFW 3.4 on {platform}";
    }

    private static int Button(MouseButton b) => b switch { MouseButton.Left => 0, MouseButton.Right => 1, MouseButton.Middle => 2, _ => 3 };

    private static Key Map(SilkKey k) => k switch
    {
        SilkKey.Tab => Key.Tab, SilkKey.Left => Key.Left, SilkKey.Right => Key.Right, SilkKey.Up => Key.Up, SilkKey.Down => Key.Down,
        SilkKey.Home => Key.Home, SilkKey.End => Key.End, SilkKey.Delete => Key.Delete, SilkKey.Backspace => Key.Backspace,
        SilkKey.Enter => Key.Enter, SilkKey.Escape => Key.Escape, SilkKey.Space => Key.Space, SilkKey.A => Key.A, SilkKey.C => Key.C,
        SilkKey.V => Key.V, SilkKey.X => Key.X, SilkKey.Z => Key.Z, SilkKey.ControlLeft or SilkKey.ControlRight => Key.Ctrl,
        SilkKey.ShiftLeft or SilkKey.ShiftRight => Key.Shift, SilkKey.AltLeft or SilkKey.AltRight => Key.Alt, SilkKey.F11 => Key.F11,
        _ => Key.None,
    };

    public string Description { get; }
    public Func<string, nint> GetProcAddress => name => _window.GLContext!.GetProcAddress(name);

    public bool Pump(IInputSink input)
    {
        _sink = input;
        _window.DoEvents();
        return !_window.IsClosing;
    }

    public void Swap() => _window.SwapBuffers();
    public (int W, int H) WindowSize => (_window.Size.X, _window.Size.Y);
    public (int W, int H) FramebufferSize => (_window.FramebufferSize.X, _window.FramebufferSize.Y);
    public double RefreshHz => _window.Monitor?.VideoMode.RefreshRate is > 0 and var r ? r : 60;
    public void SetVSync(bool on) => _window.VSync = on;
    public void SetSize(int w, int h) => _window.Size = new Vector2D<int>(w, h);
    public void ToggleFullscreen() => _window.WindowState = _window.WindowState == WindowState.Fullscreen ? WindowState.Normal : WindowState.Fullscreen;

    public void Dispose()
    {
        _input.Dispose();
        _window.Reset();
        _window.Dispose();
    }
}
