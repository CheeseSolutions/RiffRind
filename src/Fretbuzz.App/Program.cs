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
    // FRETBUZZ_VSYNC=0: no vsync (diagnosing slow window resizing; spins the CPU).
    VSync = Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") != "0",
};
using var window = Window.Create(options);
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
    if (!frameStats) return;
    var draw = frameClock.Elapsed.TotalMilliseconds - drawStart;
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
