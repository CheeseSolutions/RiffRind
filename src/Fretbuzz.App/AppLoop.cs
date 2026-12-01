using System.Diagnostics;
using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.App;

/// <summary>
/// The frame loop: events, one frame, present, until the window closes. Environment switches for development:
/// FRETBUZZ_VSYNC=0 turns vsync off (frames are then paced by sleeping to the display's rate),
/// FRETBUZZ_FRAME_STATS=1 prints draw and frame times every 120 frames, FRETBUZZ_SCREENSHOT=file.ppm saves one frame
/// after 2.5 s (or once the scripted keys are through) and quits, FRETBUZZ_KEYS=down,down,enter presses those keys (names of <see cref="Key"/>) one every
/// 100 ms from 0.5 s on, to bring a screen into a state for a screenshot.
/// </summary>
internal static class AppLoop
{
    /// <param name="clear">The colour a frame starts with.</param>
    /// <param name="idle">Runs instead of <paramref name="frame"/> while the window is minimized.</param>
    /// <param name="frame">Draws one frame; the argument is the time since the last one, in seconds.</param>
    /// <param name="quit">Asked after every frame: true ends the loop (the window's close button does too).</param>
    /// <param name="capture">Asked after every frame: a file to save this frame to (PPM), or null.</param>
    public static void Run(GameWindow window, IWindowEvents events, Vector3 clear, Action idle, Action<double> frame, Func<bool>? quit = null, Func<string?>? capture = null)
    {
        var frameStats = Environment.GetEnvironmentVariable("FRETBUZZ_FRAME_STATS") == "1";
        var screenshot = Environment.GetEnvironmentVariable("FRETBUZZ_SCREENSHOT") is { Length: > 0 } shot ? shot : null;
        // (hold:<Scan> presses a key by its place and keeps it down: a note key held for a screenshot.)
        (Key Key, Scan Scan, bool Hold)[] keys = [.. (Environment.GetEnvironmentVariable("FRETBUZZ_KEYS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.StartsWith("hold:", StringComparison.OrdinalIgnoreCase)
                ? (Enum.TryParse<Key>(name[5..], true, out var k) ? k : default, Enum.Parse<Scan>(name[5..], ignoreCase: true), true)
                : (Enum.Parse<Key>(name, ignoreCase: true), Scan.None, false))];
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
                var (key, scan, hold) = keys[pressed++];
                events.Handle(new InputEvent { Kind = InputKind.KeyDown, Key = key, Scan = scan });
                if (!hold) events.Handle(new InputEvent { Kind = InputKind.KeyUp, Key = key, Scan = scan });
            }
            if (!window.BeginFrame(clear))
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
                Console.WriteLine($"frames: draw avg {drawSum / 120:0.00} ms max {drawMax:0.00} ms, frame max {frameMax:0.0} ms");
                drawMax = drawSum = frameMax = 0;
            }
        }
    }
}
