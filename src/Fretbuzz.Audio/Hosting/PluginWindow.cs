namespace Fretbuzz.Audio.Hosting;

/// <summary>What happened to an editor window since the last poll.</summary>
public readonly record struct WindowEvents(bool Closed, bool Resized, int Width, int Height);

/// <summary>A top-level window that hosts a plugin editor (X11 on Linux, Win32 on Windows). Main thread only.</summary>
public abstract class PluginWindow : IDisposable
{
    /// <summary>The CLAP window API this system offers ("x11", "win32"), or null.</summary>
    public static string? Api => null;

    public static PluginWindow? Create(string title, int width, int height, bool resizable, out string? error)
    {
        error = "plugin editors aren't supported on this system yet";
        return null;
    }

    public abstract nint Handle { get; }
    public abstract void Show();
    public abstract void Raise();
    public abstract void Resize(int width, int height);
    public abstract WindowEvents Poll();
    public abstract void Dispose();
}
