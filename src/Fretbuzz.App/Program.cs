using Fretbuzz.Formats.All;
using Fretbuzz.App;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Audio.Engine.InProcess;
using Fretbuzz.Plugins.Native;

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

// fretbuzz [--in-process] [--config <folder>] [--screen songs|settings|details|tuner|setup|latency|guitar|folders|songdetails|sync|play|practice|studio|profiles|gear|look] [--seek <seconds>]
// --config: another configuration folder than the user's (settings, presets, caches): a second setup, or a test.
// --screen: the screen to start on instead of the main menu (play: the last song). --seek: where that song starts.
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

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
double? seek = double.TryParse(Option("--seek"), System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? seconds : null;

// The application without its screens, then the window with the screens.
using var app = new AppHost(engine, paths, SongSources.Formats, StandardFormats.Audio, SongSources.RocksmithFolders, engineNote);
AppWindow.Run(app, Option("--screen"), seek);
