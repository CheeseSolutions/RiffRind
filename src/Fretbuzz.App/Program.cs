using Fretbuzz.App;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Engine.InProcess;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Render;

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

// fretbuzz --gallery: every widget of the app's own UI layer on one screen (no engine needed).
if (args.Contains("--gallery"))
{
    UiGallery.Run();
    return;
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

// The dev window (ADR 0010): SDL3 + OpenGL 3.3, our own loop (AppLoop).
using var window = new GameWindow("Fretbuzz", 760, 720, vsync: Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") != "0");
using var imgui = new ImGuiBackend(window.Renderer);
var seekIndex = Array.IndexOf(args, "--seek");
double? seek = seekIndex >= 0 && seekIndex + 1 < args.Length && double.TryParse(args[seekIndex + 1], System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : null;
var events = new KeyTimes(imgui, Monotonic.NowNs);
ui.Initialize(window.Renderer, events, seek);

AppLoop.Run(window, events, new System.Numerics.Vector3(0.08f, 0.08f, 0.09f), ui.Idle, dt =>
{
    var size = window.Size;
    var framebuffer = window.FramebufferSize;
    imgui.NewFrame(size, framebuffer, (float)dt);
    ui.Draw(new System.Numerics.Vector2(size.W, size.H));
    imgui.Render(framebuffer);
});
ui.ReleaseGraphics(); // before the window (and its GL context) goes away
