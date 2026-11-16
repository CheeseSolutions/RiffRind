using Fretbuzz.App;
using Fretbuzz.Engine;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.OpenGL.Extensions.ImGui;
using Silk.NET.Windowing;

// fretbuzz --scan-plugin <file>: the plugin scanner's child process (see NativePluginCatalog). A plugin that crashes
// while loading takes only this process down.
if (args.Length >= 2 && args[0] == "--scan-plugin")
{
    IEngine scanner = NativeEngine.TryLoad(out _) is { } nativeScanner ? nativeScanner : new InProcessEngine();
    var answer = scanner.NativeRequest(new System.Text.Json.Nodes.JsonObject { ["op"] = "scan", ["path"] = args[1] }.ToJsonString());
    Console.Out.Write("\n" + NativePluginCatalog.ScanMarker + answer + "\n");
    Console.Out.Flush();
    Environment.Exit(0); // no plugin teardown: a scan only needs the answer
}

// fretbuzz [--in-process] [--settings <path>] [--tab audio|pedalboard|songs|tuner]
var inProcess = args.Contains("--in-process");
var settingsIndex = Array.IndexOf(args, "--settings");
var settingsPath = settingsIndex >= 0 && settingsIndex + 1 < args.Length ? args[settingsIndex + 1] : Settings.DefaultPath;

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
using var ui = new PassThroughUi(engine, settingsPath, engineNote, startTab);

var options = WindowOptions.Default with
{
    Size = new Vector2D<int>(760, 720),
    Title = "Fretbuzz",
    VSync = UseVSync(),
};
using var window = Window.Create(options);
// Without vsync, frames are paced by sleeping to the display's rate (Silk.NET's own limiter busy-waits).
var frameInterval = 0.0;
var nextFrame = 0.0;
if (!options.VSync)
{
    var hz = window.Monitor?.VideoMode.RefreshRate is > 0 and var r ? r : 60;
    frameInterval = 1000.0 / hz;
}

// Wayland: a vsynced swap blocks while the compositor resizes the window, which makes resizing crawl (seen on KDE).
// The compositor never tears, so there we pace frames by timer instead. FRETBUZZ_VSYNC=0/1 overrides.
static bool UseVSync() => Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") switch
{
    "0" => false,
    "1" => true,
    _ => !(OperatingSystem.IsLinux() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))),
};
GL? gl = null;
IInputContext? input = null;
ImGuiController? imgui = null;

window.Load += () =>
{
    gl = window.CreateOpenGL();
    input = window.CreateInput();
    imgui = new ImGuiController(gl, window, input);
    ui.Initialize();
};
window.FramebufferResize += size => gl?.Viewport(size);
// FRETBUZZ_FRAME_STATS=1: prints UI draw and frame times every 120 frames.
var frameStats = Environment.GetEnvironmentVariable("FRETBUZZ_FRAME_STATS") == "1";
var frameClock = System.Diagnostics.Stopwatch.StartNew();
double drawMax = 0, drawSum = 0, frameMax = 0;
var frames = 0;
window.Render += dt =>
{
    imgui!.Update((float)dt);
    gl!.ClearColor(0.08f, 0.08f, 0.09f, 1f);
    gl.Clear(ClearBufferMask.ColorBufferBit);
    var drawStart = frameClock.Elapsed.TotalMilliseconds;
    ui.Draw(window.FramebufferSize);
    imgui.Render();
    var draw = frameClock.Elapsed.TotalMilliseconds - drawStart;
    if (frameInterval > 0)
    {
        var now = frameClock.Elapsed.TotalMilliseconds;
        nextFrame = Math.Max(nextFrame + frameInterval, now);
        if (nextFrame - now >= 1) Thread.Sleep(TimeSpan.FromMilliseconds(nextFrame - now));
    }
    if (!frameStats) return;
    drawMax = Math.Max(drawMax, draw);
    drawSum += draw;
    frameMax = Math.Max(frameMax, dt * 1000);
    if (++frames % 120 == 0)
    {
        Console.WriteLine($"frames: draw avg {drawSum / 120:0.00} ms max {drawMax:0.00} ms, frame max {frameMax:0.0} ms");
        drawMax = drawSum = frameMax = 0;
    }
};
window.Closing += () =>
{
    imgui?.Dispose();
    input?.Dispose();
    gl?.Dispose();
};
window.Run();
