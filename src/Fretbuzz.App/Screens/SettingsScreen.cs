using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Settings (docs/flows.md): what belongs to this computer rather than to a gear or a profile. The sound output and
/// its latency, the display, playing, recording, plugins. Audio changes are applied shortly after they are made
/// (the engine restarts by itself).
/// </summary>
internal sealed class SettingsScreen : IScreen
{
    private static readonly float[] Scales = [0.75f, 1, 1.25f, 1.5f, 1.75f, 2];
    private static readonly string[] ScaleNames = [.. Scales.Select(s => $"{s * 100:0} %")];

    private readonly ShellContext _shell;
    private readonly AudioSection _audio;
    private readonly TextBuffer _folder;
    private readonly string[] _modes;
    private IReadOnlyList<string>? _themesOf;
    private string[] _themeNames = [];
    private string _plugins = "", _folderSeen = "\0", _goesTo = "";
    private (bool, int, int, int, int) _pluginsOf = (false, -1, -1, -1, -1);

    public SettingsScreen(ShellContext shell)
    {
        _shell = shell;
        _audio = new AudioSection(shell);
        _folder = new TextBuffer(shell.App.Settings.Machine.RecordFolder, 512);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
    }

    private AppHost App => _shell.App;
    private MachineSettings M => _audio.Shown;
    private MachineSettings Stored => App.Settings.Machine;
    private void Now(MachineSettings next) => _audio.Now(next);
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    public void Leave() => _audio.Flush();

    /// <summary>The page's sections, one shown at a time.</summary>
    private static readonly (Icon Icon, string Name)[] Sections =
    [
        (Icon.Volume2, "settings.audio"), (Icon.Monitor, "settings.display"), (Icon.Play, "settings.playing"), (Icon.CircleDot, "record.title"),
        (Icon.Folder, "settings.library"),
    ];
    private int _section;

    public void Draw(Gui ui, bool active)
    {
        ui.PageHeader(T("settings.title"), Icon.Settings);
        var (sections, body) = ui.Split(0.2f, 200, 250);
        ui.BeginPanel(sections);
        for (var k = 0; k < Sections.Length; k++)
        {
            if (k == _section) ui.FocusByDefault();
            if (ui.NavItem(Sections[k].Icon, T(Sections[k].Name), k == _section)) _section = k;
        }
        ui.EndPanel();
        ui.BeginPanel(body, frame: true);
        ui.BeginScroll("settings", ui.Remaining);
        ui.PushId(_section); // (each section scrolls and focuses on its own)
        switch (_section)
        {
            case 0:
                ui.Label(T("settings.audio"), TextStyle.Heading);
                _audio.Draw(ui);
                if (ui.Button(T("settings.latency"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Latency));
                break;
            case 1: DrawDisplay(ui); break;
            case 2: DrawPlaying(ui); break;
            case 3: DrawRecording(ui); break;
            default: DrawLibrary(ui); break;
        }
        ui.PopId();
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void DrawDisplay(Gui ui)
    {
        ui.Label(T("settings.display"), TextStyle.Heading);
        var m = M;
        var scale = 0;
        for (var i = 1; i < Scales.Length; i++) if (Math.Abs(Scales[i] - m.UiScale) < Math.Abs(Scales[scale] - m.UiScale)) scale = i;
        if (ui.Choice(T("settings.scale"), ref scale, ScaleNames)) Now(Stored with { UiScale = Scales[scale] });
        DrawTheme(ui, m);
        var fullscreen = m.Fullscreen;
        if (ui.Toggle(T("settings.fullscreen"), ref fullscreen)) Now(Stored with { Fullscreen = fullscreen });
    }

    /// <summary>The look: the built-in theme or a file of the themes folder, changed as it is chosen.</summary>
    private void DrawTheme(Gui ui, MachineSettings m)
    {
        var themes = _shell.Themes;
        if (!ReferenceEquals(_themesOf, themes.Names))
        {
            _themesOf = themes.Names;
            _themeNames = [T("settings.theme.builtin"), .. themes.Names];
        }
        var theme = m.Theme == ThemeLibrary.BuiltIn ? 0 : Math.Max(0, Array.IndexOf(_themeNames, m.Theme, 1)); // a file that went away shows as the built-in one
        if (ui.Choice(T("settings.theme"), ref theme, _themeNames)) Now(Stored with { Theme = theme == 0 ? ThemeLibrary.BuiltIn : themes.Names[theme - 1] });
        if (themes.Problems.Count > 0)
            ui.Label(T("settings.theme.problems", ("count", themes.Problems.Count), ("first", themes.Problems[0])), TextStyle.Small, dim: true);
        if (ui.Button(T("settings.theme.export")))
        {
            if (themes.Export(ui.Theme, T("settings.theme.mine")) is { } name)
            {
                Now(Stored with { Theme = name });
                ui.Toast(T("settings.theme.exported", ("file", themes.FileOf(name))), ToastKind.Good, 8);
            }
            else ui.Toast(T("settings.theme.unwritable", ("folder", themes.Folder)), ToastKind.Error, 8);
        }
    }

    private void DrawPlaying(Gui ui)
    {
        ui.Label(T("settings.playing"), TextStyle.Heading);
        var tuner = M.TunerBeforeSongs;
        if (ui.Toggle(T("settings.tunerbefore"), ref tuner)) Now(Stored with { TunerBeforeSongs = tuner });
        ui.Label(T("settings.playing.help"), TextStyle.Small, dim: true);
    }

    private void DrawRecording(Gui ui)
    {
        ui.Label(T("record.title"), TextStyle.Heading);
        var m = M;
        ui.BeginDisabled(App.Recording.IsRecording);
        var mode = (int)m.RecordMode;
        if (ui.Choice(T("record.mode"), ref mode, _modes)) Now(Stored with { RecordMode = (RecordMode)mode });
        if (ui.TextField(T("record.folder"), _folder))
        {
            if (AppPaths.FromTyped(_folder.ToString()) is { } typed) Now(Stored with { RecordFolder = typed });
        }
        ui.EndDisabled();
        if (m.RecordingFolder != _folderSeen)
        {
            _folderSeen = m.RecordingFolder;
            _goesTo = T("record.goes", ("folder", _folderSeen));
        }
        ui.Label(_goesTo, TextStyle.Small, dim: true);
    }

    private void DrawLibrary(Gui ui)
    {
        ui.Label(T("settings.library"), TextStyle.Heading);
        if (ui.Button(T("settings.songfolders"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Songs));
        var catalog = App.NativePlugins;
        var (done, total) = catalog.Progress;
        var errors = catalog.Scanning ? 0 : catalog.Errors.Count;
        var now = (catalog.Scanning, done, total, catalog.Scanning ? 0 : catalog.Plugins.Count, errors);
        if (now != _pluginsOf)
        {
            _pluginsOf = now;
            _plugins = catalog.Scanning ? T("settings.plugins.scanning", ("done", done), ("total", total))
                : T("settings.plugins.found", ("n", now.Item4)) + (errors > 0 ? " · " + T("settings.plugins.failed", ("n", errors)) : "");
        }
        ui.Label(_plugins, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(catalog.Scanning);
        if (ui.Button(T("settings.plugins.rescan"))) catalog.Rescan(full: true);
        ui.EndDisabled();
        if (ui.Button(T("settings.plugins.folder")) && FileManager.OpenFolder(App.Plugins.Folder) is { } error) ui.Toast(error, ToastKind.Error);
        ui.EndRow();
        if (ui.Button(T("settings.setup"))) _shell.Screens.Push(new SetupScreen(_shell));
        if (ui.Button(T("settings.details"))) _shell.Screens.Push(new DetailsScreen(_shell));
        ui.Space(8);
    }
}
