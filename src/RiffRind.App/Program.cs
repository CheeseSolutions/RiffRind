using RiffRind.App;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.InProcess;
using RiffRind.Formats.All;
using RiffRind.Plugins.Native;

// riffrind --scan-plugin <file>: the plugin scanner's child process (see NativePluginCatalog). A plugin that crashes
// while loading takes only this process down.
var options = StartOptions.Read(args);
if (options.ScanPlugin is { } scanned)
{
    IEngine scanner = NativeEngine.TryLoad(out _) is { } nativeScanner ? nativeScanner : new InProcessEngine();
    var answer = scanner.NativeRequest(NativePluginRequest.Scan(scanned)).ToJson();
    Console.Out.Write("\n" + NativePluginCatalog.ScanMarker + answer + "\n");
    Console.Out.Flush();
    Environment.Exit(0); // no plugin teardown: a scan only needs the answer
}

// riffrind --gallery: every widget of the app's own UI layer on one screen (no engine needed).
if (options.Gallery)
{
    UiGallery.Run(options);
    return;
}

// The app itself (the options: StartOptions).
var inProcess = options.InProcess;
var paths = options.Config is { } folder ? new AppPaths(Path.GetFullPath(folder)) : AppPaths.Default;
if (options.Config is null)
    foreach (var note in AppPaths.MoveOldFolders()) Console.Error.WriteLine(note);

// The isolated NativeAOT engine is the default (ADR 0001); in-process is for development and as a fallback.
string? engineNote = null;
IEngine engine;
string? loadError = null;
if (!inProcess && NativeEngine.TryLoad(out loadError) is { } native)
{
    engine = native;
}
else
{
    engine = new InProcessEngine();
    engineNote = inProcess ? "in-process (requested)" : $"in-process fallback: {loadError}";
}

// The application without its screens, then the window with the screens.
using var app = new AppHost(engine, paths, SongSources.Formats, StandardFormats.Audio, SongSources.RocksmithFolders, engineNote);
AppWindow.Run(app, options);
