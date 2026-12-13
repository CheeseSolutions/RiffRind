using System.Runtime.InteropServices;

namespace RiffRind.Audio.PluginFormats;

/// <summary>What happened to an editor window since the last poll.</summary>
public readonly record struct WindowEvents(bool Closed, bool Resized, int Width, int Height);

/// <summary>
/// A top-level window that hosts a plugin editor: X11 on Linux (through XWayland on Wayland desktops, which is what
/// CLAP and VST3 editors support there), Win32 on Windows. Main thread only.
/// </summary>
public abstract class PluginWindow : IDisposable
{
    private static string? _api;
    private static bool _probed;

    /// <summary>The CLAP window API this system offers ("x11", "win32"), or null.</summary>
    public static string? Api
    {
        get
        {
            if (_probed) return _api;
            _probed = true;
            if (OperatingSystem.IsWindows()) _api = "win32";
            else if (OperatingSystem.IsLinux() && X11Window.Available) _api = "x11";
            return _api;
        }
    }

    public static PluginWindow? Create(string title, int width, int height, bool resizable, out string? error)
    {
        error = null;
        try
        {
            if (Api == "x11") return new X11Window(title, width, height, resizable);
            if (Api == "win32") return new Win32Window(title, width, height, resizable);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            error = e.Message;
            return null;
        }
        error = "plugin editors aren't supported on this system yet";
        return null;
    }

    /// <summary>The native handle a plugin embeds into (X11 window id, HWND).</summary>
    public abstract nint Handle { get; }
    public abstract void Show();
    public abstract void Raise();
    public abstract void Resize(int width, int height);
    public abstract WindowEvents Poll();
    public abstract void Dispose();
}

internal sealed unsafe partial class X11Window : PluginWindow
{
    private const string Lib = "libX11.so.6";
    private static nint _display;
    private static nint _deleteAtom;
    private readonly nint _window;
    private readonly bool _resizable;
    private int _width, _height;
    private bool _closed;

    public static bool Available
    {
        get
        {
            if (_display != 0) return true;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return false;
            try
            {
                _display = XOpenDisplay(null);
                if (_display == 0) return false;
                fixed (byte* name = "WM_DELETE_WINDOW\0"u8) _deleteAtom = XInternAtom(_display, name, 0);
                return true;
            }
            catch (DllNotFoundException) { return false; }
        }
    }

    public X11Window(string title, int width, int height, bool resizable)
    {
        if (!Available) throw new InvalidOperationException("no X11 display (plugin editors need X11 or XWayland)");
        _resizable = resizable;
        _width = width;
        _height = height;
        var root = XDefaultRootWindow(_display);
        _window = XCreateSimpleWindow(_display, root, 0, 0, (uint)width, (uint)height, 0, 0, 0);
        if (_window == 0) throw new InvalidOperationException("XCreateSimpleWindow failed");
        var titleBytes = System.Text.Encoding.UTF8.GetBytes(title + "\0");
        fixed (byte* t = titleBytes) _ = XStoreName(_display, _window, t);
        var atom = _deleteAtom;
        _ = XSetWMProtocols(_display, _window, &atom, 1);
        _ = XSelectInput(_display, _window, StructureNotifyMask);
        SetSizeHints(width, height);
        _ = XFlush(_display);
    }

    public override nint Handle => _window;

    private void SetSizeHints(int width, int height)
    {
        if (_resizable) return;
        // XSizeHints: long flags; int x, y, width, height, min_width, min_height, max_width, max_height, ...
        var hints = stackalloc long[10];
        new Span<long>(hints, 10).Clear();
        hints[0] = PMinSize | PMaxSize;
        var ints = (int*)(hints + 1);
        ints[4] = width; ints[5] = height; // min
        ints[6] = width; ints[7] = height; // max
        XSetWMNormalHints(_display, _window, hints);
    }

    public override void Show()
    {
        _ = XMapRaised(_display, _window);
        _ = XFlush(_display);
    }

    public override void Raise()
    {
        _ = XRaiseWindow(_display, _window);
        _ = XFlush(_display);
    }

    public override void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width == _width && height == _height) return;
        _width = width;
        _height = height;
        SetSizeHints(width, height);
        _ = XResizeWindow(_display, _window, (uint)width, (uint)height);
        _ = XFlush(_display);
    }

    /// <summary>Test hook: resizes the X window without updating our idea of its size (as a user drag would).</summary>
    internal void ResizeBehindOurBack(int width, int height)
    {
        _ = XResizeWindow(_display, _window, (uint)width, (uint)height);
        _ = XFlush(_display);
    }

    public override WindowEvents Poll()
    {
        var resized = false;
        var e = stackalloc long[24]; // XEvent
        while (XPending(_display) > 0)
        {
            _ = XNextEvent(_display, e);
            var type = *(int*)e;
            var window = e[4]; // XAnyEvent.window
            if (type == ClientMessage && window == _window && e[7] == _deleteAtom)
            {
                _closed = true;   // data.l[0]
            }
            else if (type == ConfigureNotify && e[5] == _window)                                     // XConfigureEvent.window
            {
                var w = ((int*)e)[14];
                var h = ((int*)e)[15];
                if (w != _width || h != _height) { _width = w; _height = h; resized = true; }
            }
        }
        return new WindowEvents(_closed, resized, _width, _height);
    }

    public override void Dispose()
    {
        _ = XDestroyWindow(_display, _window);
        _ = XFlush(_display);
    }

    private const long StructureNotifyMask = 1 << 17, PMinSize = 1 << 4, PMaxSize = 1 << 5;
    private const int ConfigureNotify = 22, ClientMessage = 33;

    [LibraryImport(Lib)] private static partial nint XOpenDisplay(byte* name);
    [LibraryImport(Lib)] private static partial nint XInternAtom(nint display, byte* name, int onlyIfExists);
    [LibraryImport(Lib)] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(Lib)] private static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColor, nuint background);
    [LibraryImport(Lib)] private static partial int XStoreName(nint display, nint window, byte* name);
    [LibraryImport(Lib)] private static partial int XSetWMProtocols(nint display, nint window, nint* atoms, int count);
    [LibraryImport(Lib)] private static partial int XSelectInput(nint display, nint window, long mask);
    [LibraryImport(Lib)] private static partial void XSetWMNormalHints(nint display, nint window, long* hints);
    [LibraryImport(Lib)] private static partial int XMapRaised(nint display, nint window);
    [LibraryImport(Lib)] private static partial int XRaiseWindow(nint display, nint window);
    [LibraryImport(Lib)] private static partial int XResizeWindow(nint display, nint window, uint width, uint height);
    [LibraryImport(Lib)] private static partial int XPending(nint display);
    [LibraryImport(Lib)] private static partial int XNextEvent(nint display, long* e);
    [LibraryImport(Lib)] private static partial int XDestroyWindow(nint display, nint window);
    [LibraryImport(Lib)] private static partial int XFlush(nint display);
}

internal sealed unsafe partial class Win32Window : PluginWindow
{
    private static ushort _class;
    private static readonly Dictionary<nint, Win32Window> Windows = [];
    private readonly nint _hwnd;
    private int _width, _height;
    private bool _closed, _resized;

    public Win32Window(string title, int width, int height, bool resizable)
    {
        var instance = GetModuleHandleW(null);
        fixed (char* name = "RiffRindPluginWindow")
        {
            if (_class == 0)
            {
                var wc = new WndClassEx
                {
                    Size = (uint)sizeof(WndClassEx),
                    WndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc,
                    Instance = instance,
                    Cursor = LoadCursorW(0, 32512 /* IDC_ARROW */),
                    ClassName = name,
                };
                _class = RegisterClassExW(&wc);
                if (_class == 0) throw new InvalidOperationException("RegisterClassEx failed");
            }
            var style = resizable ? 0x00CF0000u /* WS_OVERLAPPEDWINDOW */ : 0x00CA0000u /* caption, sysmenu, minimize */;
            var rect = new Rect { Right = width, Bottom = height };
            _ = AdjustWindowRectEx(&rect, style, 0, 0);
            fixed (char* t = title)
            {
                _hwnd = CreateWindowExW(0, name, t, style, unchecked((int)0x80000000) /* CW_USEDEFAULT */, 0,
                    rect.Right - rect.Left, rect.Bottom - rect.Top, 0, 0, instance, 0);
            }
        }
        if (_hwnd == 0) throw new InvalidOperationException("CreateWindowEx failed");
        _width = width;
        _height = height;
        Windows[_hwnd] = this;
    }

    public override nint Handle => _hwnd;
    public override void Show() => _ = ShowWindow(_hwnd, 5 /* SW_SHOW */);
    public override void Raise() => _ = SetForegroundWindow(_hwnd);

    public override void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        var rect = new Rect { Right = width, Bottom = height };
        _ = AdjustWindowRectEx(&rect, (uint)GetWindowLongW(_hwnd, -16 /* GWL_STYLE */), 0, 0);
        _ = SetWindowPos(_hwnd, 0, 0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top, 0x0002 | 0x0004 | 0x0010 /* no move, z-order, activate */);
        _width = width;
        _height = height;
    }

    public override WindowEvents Poll()
    {
        Msg msg;
        while (PeekMessageW(&msg, _hwnd, 0, 0, 1 /* PM_REMOVE */) != 0)
        {
            _ = TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
        var e = new WindowEvents(_closed, _resized, _width, _height);
        _resized = false;
        return e;
    }

    public override void Dispose()
    {
        Windows.Remove(_hwnd);
        _ = DestroyWindow(_hwnd);
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint w, nint l)
    {
        if (Windows.TryGetValue(hwnd, out var window))
        {
            if (msg == 0x0010) { window._closed = true; return 0; } // WM_CLOSE: the host closes it
            if (msg == 0x0005)                                       // WM_SIZE
            {
                int width = (int)(l & 0xFFFF), height = (int)((l >> 16) & 0xFFFF);
                if (width > 0 && (width != window._width || height != window._height))
                {
                    window._width = width;
                    window._height = height;
                    window._resized = true;
                }
            }
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint Size, Style;
        public nint WndProc;
        public int ClsExtra, WndExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName, ClassName;
        public nint IconSmall;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public int X, Y; }

    [LibraryImport("kernel32.dll")] private static partial nint GetModuleHandleW(char* name);
    [LibraryImport("user32.dll")] private static partial ushort RegisterClassExW(WndClassEx* wc);
    [LibraryImport("user32.dll")] private static partial nint LoadCursorW(nint instance, nint name);
    [LibraryImport("user32.dll")] private static partial nint CreateWindowExW(uint exStyle, char* cls, char* title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32.dll")] private static partial int AdjustWindowRectEx(Rect* rect, uint style, int menu, uint exStyle);
    [LibraryImport("user32.dll")] private static partial int ShowWindow(nint hwnd, int cmd);
    [LibraryImport("user32.dll")] private static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int GetWindowLongW(nint hwnd, int index);
    [LibraryImport("user32.dll")] private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("user32.dll")] private static partial int PeekMessageW(Msg* msg, nint hwnd, uint min, uint max, uint remove);
    [LibraryImport("user32.dll")] private static partial int TranslateMessage(Msg* msg);
    [LibraryImport("user32.dll")] private static partial nint DispatchMessageW(Msg* msg);
    [LibraryImport("user32.dll")] private static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
}
