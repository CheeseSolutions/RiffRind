using Fretbuzz.Audio.Hosting;

namespace Fretbuzz.Hosting.Tests;

/// <summary>Real editor windows: only with FRETBUZZ_GUI_TESTS=1 (a window flashes on screen).</summary>
public sealed class PluginWindowTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("FRETBUZZ_GUI_TESTS") == "1";

    [Fact]
    public void A_window_opens_resizes_and_reports_its_size()
    {
        if (!Enabled || PluginWindow.Api is null) return;
        using var window = PluginWindow.Create("Fretbuzz window test", 320, 200, resizable: true, out var error);
        Assert.Null(error);
        Assert.NotEqual(0, window!.Handle);
        window.Show();
        // A resize we didn't ask for (the user dragging the border) must come back through ConfigureNotify.
        ((X11Window)window).ResizeBehindOurBack(400, 300);
        var resized = false;
        WindowEvents e = default;
        var deadline = Environment.TickCount64 + 2000;
        while (Environment.TickCount64 < deadline && !(e.Width == 400 && e.Height == 300))
        {
            e = window.Poll();
            resized |= e.Resized;
            Thread.Sleep(20);
        }
        Assert.True(resized);
        Assert.Equal((400, 300), (e.Width, e.Height));
        Assert.False(e.Closed);
    }
}
