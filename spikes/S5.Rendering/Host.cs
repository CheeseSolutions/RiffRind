namespace S5.Rendering;

/// <summary>What the scene needs from a window backend. Both backends render with the same OpenGL 3.3 core code.</summary>
internal interface IHost : IDisposable
{
    string Description { get; }
    Func<string, nint> GetProcAddress { get; }
    /// <summary>Handles pending window and input events; false once the window should close.</summary>
    bool Pump(IInputSink input);
    void Swap();
    (int W, int H) WindowSize { get; }
    (int W, int H) FramebufferSize { get; }
    double RefreshHz { get; }
    void SetVSync(bool on);
    void SetSize(int w, int h);
    void ToggleFullscreen();
}

internal enum Key { None, Tab, Left, Right, Up, Down, Home, End, Delete, Backspace, Enter, Escape, Space, A, C, V, X, Z, Ctrl, Shift, Alt, F11 }

/// <summary>Input in window coordinates (logical pixels).</summary>
internal interface IInputSink
{
    void MouseMove(float x, float y);
    void MouseButton(int button, bool down); // 0 left, 1 right, 2 middle
    void Wheel(float x, float y);
    void KeyEvent(Key key, bool down);
    void Text(uint codepoint);
    unsafe void TextUtf8(byte* utf8);
}
