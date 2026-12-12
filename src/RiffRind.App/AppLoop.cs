using System.Diagnostics;
using System.Numerics;
using RiffRind.Render;

namespace RiffRind.App;

/// <summary>
/// The frame loop: events, one frame, present, until the window closes. The switches for development are
/// <see cref="StartOptions"/>'s: scripted keys (<see cref="ScriptedKey"/>) are pressed one every 100 ms from 0.5 s on,
/// to bring a screen into a state for a screenshot.
/// </summary>
internal static class AppLoop
{
    /// <param name="clear">The colour a frame starts with (asked every frame: a theme can change).</param>
    /// <param name="idle">Runs instead of <paramref name="frame"/> while the window is minimized.</param>
    /// <param name="frame">Draws one frame; the argument is the time since the last one, in seconds.</param>
    /// <param name="quit">Asked after every frame: true ends the loop (the window's close button does too).</param>
    /// <param name="capture">Asked after every frame: a file to save this frame to (PPM), or null.</param>
    public static void Run(StartOptions options, GameWindow window, IWindowEvents events, Func<Vector3> clear, Action idle, Action<double> frame, Func<bool>? quit = null, Func<string?>? capture = null)
    {
        var frameStats = options.FrameStats;
        RiffRind.Render.GpuTime.Measure = frameStats;
        var screenshot = options.Screenshot;
        var keys = ScriptedKey.Parse(options.Keys);
        var pressed = 0;
        var clock = Stopwatch.StartNew();
        double last = 0, nextFrame = 0, drawMax = 0, drawSum = 0, frameMax = 0;
        var frames = 0;
        while (window.Pump(events))
        {
            var now = clock.Elapsed.TotalMilliseconds;
            var dt = now - last;
            last = now;
            if (pressed < keys.Length && now >= 500 + pressed * 100)
            {
                keys[pressed++].Press(events);
            }
            if (!window.BeginFrame(clear()))
            {
                idle();
                Thread.Sleep(16);
                continue;
            }
            frame(dt / 1000);
            var draw = clock.Elapsed.TotalMilliseconds - now;
            if (capture?.Invoke() is { } still) window.Screenshot(still);
            if (screenshot is not null && now > Math.Max(2500, 800 + keys.Length * 100))
            {
                window.Screenshot(screenshot);
                break;
            }
            window.Swap();
            if (quit?.Invoke() == true) break;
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
                // (The graphics card's own time for the views' pictures: the draw time above is only the calls'.)
                var (targets, gpuAverage, gpuMax) = RiffRind.Render.GpuTime.Take();
                Console.WriteLine($"frames: draw avg {drawSum / 120:0.00} ms max {drawMax:0.00} ms, frame max {frameMax:0.0} ms; views on the graphics card: avg {gpuAverage:0.00} ms max {gpuMax:0.00} ms ({targets / 120.0:0.0} a frame)");
                drawMax = drawSum = frameMax = 0;
            }
        }
    }
}
