using System.Diagnostics;
using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.App;

/// <summary>
/// The frame loop: events, one frame, present, until the window closes. Environment switches for development:
/// FRETBUZZ_VSYNC=0 turns vsync off (frames are then paced by sleeping to the display's rate),
/// FRETBUZZ_FRAME_STATS=1 prints draw and frame times every 120 frames, FRETBUZZ_SCREENSHOT=file.ppm saves one frame
/// after 2.5 s and quits.
/// </summary>
internal static class AppLoop
{
    /// <param name="clear">The colour a frame starts with.</param>
    /// <param name="idle">Runs instead of <paramref name="frame"/> while the window is minimized.</param>
    /// <param name="frame">Draws one frame; the argument is the time since the last one, in seconds.</param>
    public static void Run(GameWindow window, IWindowEvents events, Vector3 clear, Action idle, Action<double> frame)
    {
        var frameStats = Environment.GetEnvironmentVariable("FRETBUZZ_FRAME_STATS") == "1";
        var screenshot = Environment.GetEnvironmentVariable("FRETBUZZ_SCREENSHOT") is { Length: > 0 } shot ? shot : null;
        var clock = Stopwatch.StartNew();
        double last = 0, nextFrame = 0, drawMax = 0, drawSum = 0, frameMax = 0;
        var frames = 0;
        while (window.Pump(events))
        {
            var now = clock.Elapsed.TotalMilliseconds;
            var dt = now - last;
            last = now;
            if (!window.BeginFrame(clear))
            {
                idle();
                Thread.Sleep(16);
                continue;
            }
            frame(dt / 1000);
            var draw = clock.Elapsed.TotalMilliseconds - now;
            if (screenshot is not null && now > 2500)
            {
                window.Screenshot(screenshot);
                break;
            }
            window.Swap();
            if (!window.VSync)
            {
                var after = clock.Elapsed.TotalMilliseconds;
                nextFrame = Math.Max(nextFrame + 1000 / window.RefreshHz, after);
                if (nextFrame - after >= 1) Thread.Sleep(TimeSpan.FromMilliseconds(nextFrame - after));
            }
            if (!frameStats) continue;
            drawMax = Math.Max(drawMax, draw);
            drawSum += draw;
            frameMax = Math.Max(frameMax, dt);
            if (++frames % 120 == 0)
            {
                Console.WriteLine($"frames: draw avg {drawSum / 120:0.00} ms max {drawMax:0.00} ms, frame max {frameMax:0.0} ms");
                drawMax = drawSum = frameMax = 0;
            }
        }
    }
}
