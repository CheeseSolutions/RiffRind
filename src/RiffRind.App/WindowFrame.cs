using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App;

/// <summary>The app's window as the frame the UI draws: not while fullscreen, nor for the lesson stills (they are compared).</summary>
internal sealed class WindowFrame(GameWindow window, bool stills) : IWindowFrame
{
    public bool Drawn => window.Framed && !stills && !window.Fullscreen;
    public bool Maximized => window.Maximized;
    public FrameRegions Regions => window.Regions;
    public void Minimize() => window.Minimize();
    public void ToggleMaximize() => window.ToggleMaximize();
    public void Close() => window.RequestClose();
}
