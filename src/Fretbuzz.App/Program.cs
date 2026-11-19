using Fretbuzz.App;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Engine.InProcess;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Render;
using Silk.NET.OpenGL;

// fretbuzz --scan-plugin <file>: the plugin scanner's child process (see NativePluginCatalog). A plugin that crashes
// while loading takes only this process down.
if (args.Length >= 2 && args[0] == "--scan-plugin")
{
    IEngine scanner = NativeEngine.TryLoad(out _) is { } nativeScanner ? nativeScanner : new InProcessEngine();
    var answer = scanner.NativeRequest(NativePluginRequest.Scan(args[1])).ToJson();
    Console.Out.Write("\n" + NativePluginCatalog.ScanMarker + answer + "\n");
    Console.Out.Flush();
    Environment.Exit(0); // no plugin teardown: a scan only needs the answer
}

// fretbuzz [--in-process] [--config <folder>] [--tab audio|pedalboard|songs|play|tuner] [--seek <seconds>]
// --config: another configuration folder than the user's (settings, presets, caches): a second setup, or a test.
var inProcess = args.Contains("--in-process");
var configIndex = Array.IndexOf(args, "--config");
var paths = configIndex >= 0 && configIndex + 1 < args.Length ? new AppPaths(Path.GetFullPath(args[configIndex + 1])) : AppPaths.Default;

// The isolated NativeAOT engine is the default (ADR 0001); in-process is for development and as a fallback.
string? engineNote = null;
IEngine engine;
string? loadError = null;
if (!inProcess && NativeEngine.TryLoad(out loadError) is { } native) engine = native;
else
{
    engine = new InProcessEngine();
    engineNote = inProcess ? "in-process (requested)" : $"in-process fallback: {loadError}";
}

var tabIndex = Array.IndexOf(args, "--tab");
var startTab = tabIndex >= 0 && tabIndex + 1 < args.Length ? args[tabIndex + 1] : null;
// The application without its screens, then the (developer) UI on top of it.
using var app = new AppHost(engine, paths, SongsPanel.Formats, SongsPanel.RocksmithFolders, engineNote);
using var ui = new PassThroughUi(app, startTab);

// The dev window (ADR 0010): SDL3 + OpenGL 3.3, our own loop. FRETBUZZ_VSYNC=0 turns vsync off (frames are then paced
// by sleeping to the display's rate); FRETBUZZ_FRAME_STATS=1 prints UI draw and frame times every 120 frames;
// FRETBUZZ_SCREENSHOT=file.ppm saves one frame after 2.5 s and quits.
using var window = new GameWindow("Fretbuzz", 760, 720, vsync: Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") != "0");
using var imgui = new ImGuiBackend(window.Gl);
var gl = window.Gl;
var seekIndex = Array.IndexOf(args, "--seek");
double? seek = seekIndex >= 0 && seekIndex + 1 < args.Length && double.TryParse(args[seekIndex + 1], System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : null;
var events = new KeyTimes(imgui, Monotonic.NowNs);
ui.Initialize(gl, events, seek);

var frameStats = Environment.GetEnvironmentVariable("FRETBUZZ_FRAME_STATS") == "1";
var screenshot = Environment.GetEnvironmentVariable("FRETBUZZ_SCREENSHOT") is { Length: > 0 } shot ? shot : null; // PPM after 2.5 s, then quit
var clock = System.Diagnostics.Stopwatch.StartNew();
double last = 0, nextFrame = 0, drawMax = 0, drawSum = 0, frameMax = 0;
var frames = 0;
while (window.Pump(events))
{
    var now = clock.Elapsed.TotalMilliseconds;
    var dt = now - last;
    last = now;
    var size = window.Size;
    var framebuffer = window.FramebufferSize;
    if (window.Minimized || framebuffer.W <= 0 || framebuffer.H <= 0)
    {
        ui.Idle();
        Thread.Sleep(16);
        continue;
    }
    gl.Viewport(0, 0, (uint)framebuffer.W, (uint)framebuffer.H);
    gl.ClearColor(0.08f, 0.08f, 0.09f, 1f);
    gl.Clear(ClearBufferMask.ColorBufferBit);
    imgui.NewFrame(size, framebuffer, (float)(dt / 1000));
    ui.Draw(new System.Numerics.Vector2(size.W, size.H));
    imgui.Render(framebuffer);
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
ui.ReleaseGraphics(); // before the window (and its GL context) goes away
