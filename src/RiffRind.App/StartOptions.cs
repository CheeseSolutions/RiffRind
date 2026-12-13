using System.Globalization;
using CheeseSolutions.Theme;

namespace RiffRind.App;

/// <summary>
/// How the app was started, read in one place: the command line and the environment's switches for development and
/// tests.
/// <code>riffrind [--in-process] [--config &lt;folder&gt;] [--screen &lt;name&gt;] [--seek &lt;seconds&gt;] | --gallery | --scan-plugin &lt;file&gt;</code>
/// </summary>
internal sealed record StartOptions
{
    /// <summary>--scan-plugin &lt;file&gt;: this process is the plugin scanner's child (see <c>NativePluginCatalog</c>).</summary>
    public string? ScanPlugin { get; private init; }
    /// <summary>--gallery: every widget of the app's own UI layer on one screen (no engine needed).</summary>
    public bool Gallery { get; private init; }
    /// <summary>--in-process: the engine inside this process instead of the isolated library (development, a fallback).</summary>
    public bool InProcess { get; private init; }
    /// <summary>--config &lt;folder&gt;: another configuration folder than the user's (settings, presets, caches): a second setup, or a test.</summary>
    public string? Config { get; private init; }
    /// <summary>--screen: the screen to start on instead of the main menu (the names: <see cref="AppWindow.Run"/>).</summary>
    public string? Screen { get; private init; }
    /// <summary>--seek &lt;seconds&gt;: where the first opened song starts.</summary>
    public double? Seek { get; private init; }

    /// <summary>RIFFRIND_VSYNC=0 turns vsync off (frames are then paced by sleeping to the display's rate).</summary>
    public bool Vsync { get; private init; } = true;
    /// <summary>RIFFRIND_FRAME_STATS=1 prints draw and frame times every 120 frames.</summary>
    public bool FrameStats { get; private init; }
    /// <summary>RIFFRIND_SCREENSHOT=file.ppm saves one frame (after 2.5 s, or once the scripted keys are through) and quits.</summary>
    public string? Screenshot { get; private init; }
    /// <summary>RIFFRIND_KEYS=down,ctrl+shift+left,text:abc,enter presses those keys, one after the other (<see cref="ScriptedKey"/>).</summary>
    public string[] Keys { get; private init; } = [];
    /// <summary>RIFFRIND_STILLS=&lt;folder&gt;[;&lt;lesson id prefix&gt;]: every lesson step with a figure, one still each, then quit.</summary>
    public string? Stills { get; private init; }

    /// <summary>RIFFRIND_CANNED_UPDATE=&lt;version&gt;[;notice]: the updater finds that version, from memory (the update
    /// strip for screenshots; notice: as a copy its package manager updates). Nothing is downloaded or installed.</summary>
    public string? CannedUpdate { get; private init; }
    /// <summary>RIFFRIND_VARIANT=dark|light|high-contrast: the built-in look to start in, for screenshots of each variant.</summary>
    public PaletteVariant? Variant { get; private init; }

    /// <summary>Pictures are taken for comparison: a pointer that happens to rest over the window must not light a button up.</summary>
    public bool TakesPictures => Stills is not null || Screenshot is not null;

    public static StartOptions Read(string[] args)
    {
        string? Value(string name) => Array.IndexOf(args, name) is var index and >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        static string? Variable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
        return new StartOptions
        {
            ScanPlugin = args.Length >= 2 && args[0] == "--scan-plugin" ? args[1] : null,
            Gallery = args.Contains("--gallery"),
            InProcess = args.Contains("--in-process"),
            Config = Value("--config"),
            Screen = Value("--screen"),
            Seek = double.TryParse(Value("--seek"), CultureInfo.InvariantCulture, out var seconds) ? seconds : null,
            Vsync = Variable("RIFFRIND_VSYNC") != "0",
            FrameStats = Variable("RIFFRIND_FRAME_STATS") == "1",
            Screenshot = Variable("RIFFRIND_SCREENSHOT"),
            Keys = (Variable("RIFFRIND_KEYS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Stills = Variable("RIFFRIND_STILLS"),
            CannedUpdate = Variable("RIFFRIND_CANNED_UPDATE"),
            Variant = Variable("RIFFRIND_VARIANT")?.ToLowerInvariant() switch
            {
                "dark" => PaletteVariant.Dark,
                "light" => PaletteVariant.Light,
                "high-contrast" => PaletteVariant.HighContrast,
                _ => null,
            },
        };
    }
}
