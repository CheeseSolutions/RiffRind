using RiffRind.Analysis.Recording;
using RiffRind.App.Panels;
using RiffRind.AppCore;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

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
    private readonly Panels.FolderRow _folder;
    private readonly string[] _modes;
    /// <summary>In <see cref="ColorScheme"/> order.</summary>
    private readonly string[] _schemes;
    private IReadOnlyList<string>? _themesOf;
    private string[] _themeNames = [];
    private string _plugins = "";
    private (bool, int, int, int, int) _pluginsOf = (false, -1, -1, -1, -1);

    public SettingsScreen(ShellContext shell)
    {
        _shell = shell;
        _audio = new AudioSection(shell) { TestOnChange = true };
        _folder = new Panels.FolderRow(shell, shell.T("record.folder"), shell.T("record.folder.browse"));
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _schemes = [shell.T("settings.colors.system"), shell.T("settings.colors.dark"), shell.T("settings.colors.light"), shell.T("settings.colors.highcontrast")];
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
        (Icon.Folder, "settings.library"), (Icon.Download, "settings.updates"),
    ];
    private int _section;

    public void Draw(Gui ui, bool active)
    {
        ui.PageHeader(T("settings.title"));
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
                _audio.Draw(ui);
                if (ui.LinkRow(T("settings.latency"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Latency));
                break;
            case 1: DrawDisplay(ui); break;
            case 2: DrawPlaying(ui); break;
            case 3: DrawRecording(ui); break;
            case 4: DrawLibrary(ui); break;
            default: DrawUpdates(ui); break;
        }
        ui.PopId();
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void DrawDisplay(Gui ui)
    {
        ui.BeginGroup(T("settings.display"));
        var m = M;
        var scale = 0;
        for (var i = 1; i < Scales.Length; i++) if (Math.Abs(Scales[i] - m.UiScale) < Math.Abs(Scales[scale] - m.UiScale)) scale = i;
        if (ui.Choice(T("settings.scale"), ref scale, ScaleNames)) Now(Stored with { UiScale = Scales[scale] });
        var fullscreen = m.Fullscreen;
        if (ui.Toggle(T("settings.fullscreen"), ref fullscreen)) Now(Stored with { Fullscreen = fullscreen });
        var pause = m.PauseOnFocusLoss;
        if (ui.Toggle(T("settings.pauseonfocusloss"), ref pause)) Now(Stored with { PauseOnFocusLoss = pause });
        var scheme = (int)m.ColorScheme;
        if (ui.Choice(T("settings.colors"), ref scheme, _schemes)) Now(Stored with { ColorScheme = (ColorScheme)scheme });
        DrawTheme(ui, m);
        ui.EndGroup();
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
        if (ui.Dropdown(T("settings.theme"), ref theme, _themeNames)) Now(Stored with { Theme = theme == 0 ? ThemeLibrary.BuiltIn : themes.Names[theme - 1] });
        if (themes.Problems.Count > 0)
            ui.Note(T("settings.theme.problems", ("count", themes.Problems.Count), ("first", themes.Problems[0])));
        if (ui.ActionRow(T("settings.theme.own"), T("settings.theme.export.short")))
        {
            if (themes.Export(ui.Theme, T("settings.theme.mine")) is { } name)
            {
                Now(Stored with { Theme = name });
                ui.Toast(T("settings.theme.exported", ("file", themes.FileOf(name))), ToastKind.Good, 8);
            }
            else
            {
                ui.Toast(T("settings.theme.unwritable", ("folder", themes.Folder)), ToastKind.Error, 8);
            }
        }
    }

    private void DrawPlaying(Gui ui)
    {
        ui.BeginGroup(T("settings.playing"));
        var tuner = M.TunerBeforeSongs;
        if (ui.Toggle(T("settings.tunerbefore"), ref tuner)) Now(Stored with { TunerBeforeSongs = tuner });
        ui.Note(T("settings.playing.help"));
        ui.EndGroup();
    }

    private void DrawRecording(Gui ui)
    {
        ui.BeginGroup(T("record.title"));
        var m = M;
        ui.BeginDisabled(App.Recording.IsRecording);
        var mode = (int)m.RecordMode;
        if (ui.Choice(T("record.mode"), ref mode, _modes)) Now(Stored with { RecordMode = (RecordMode)mode });
        if (_folder.Draw(ui, m.RecordingFolder) is { } folder) Now(Stored with { RecordFolder = folder });
        ui.EndDisabled();
        ui.EndGroup();
    }

    /// <summary>The updater (CheeseHub updater.md): how this copy is updated, checks at start, nightlies, check now.</summary>
    private void DrawUpdates(Gui ui)
    {
        var updates = _shell.Updates;
        ui.BeginGroup(T("settings.updates"));
        ui.Note(T(updates.Mode switch
        {
            CheeseSolutions.Updater.UpdateMode.InApp => "settings.updates.inapp",
            CheeseSolutions.Updater.UpdateMode.NoticeOnly => "settings.updates.notice",
            _ => "settings.updates.none",
        }, ("name", CheeseApp.Name), ("version", updates.CurrentVersion)));
        ui.BeginDisabled(!updates.CanCheck);
        var check = updates.CheckOnStart;
        if (ui.Toggle(T("settings.updates.check", ("name", CheeseApp.Name)), ref check)) updates.CheckOnStart = check;
        if (updates.CanChooseNightlies)
        {
            var nightly = updates.NightlyBuilds;
            if (ui.Toggle(T("settings.updates.nightly"), ref nightly)) updates.NightlyBuilds = nightly;
            ui.Note(T("settings.updates.nightly.help"));
        }
        ui.BeginDisabled(updates.Checking || updates.Downloading);
        var said = updates.Checking ? T("settings.updates.checking")
            : updates.ReadyOnExit ? T("settings.updates.ready", ("name", CheeseApp.Name))
            : updates.LastNote ?? T("settings.updates.now.row");
        if (ui.ActionRow(said, T("settings.updates.now"))) updates.CheckNow();
        ui.EndDisabled();
        ui.EndDisabled();
        ui.EndGroup();
    }

    private void DrawLibrary(Gui ui)
    {
        ui.BeginGroup(T("settings.group.songs"));
        if (ui.LinkRow(T("settings.songfolders"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Songs));
        ui.EndGroup();
        ui.BeginGroup(T("settings.group.plugins"));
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
        ui.BeginDisabled(catalog.Scanning);
        if (ui.ActionRow(_plugins, T("settings.plugins.rescan.short"))) catalog.Rescan(full: true);
        ui.EndDisabled();
        if (ui.ActionRow(T("settings.plugins.folder.row"), T("settings.open")) && FileManager.OpenFolder(App.Plugins.Folder) is { } error) ui.Toast(error, ToastKind.Error);
        ui.EndGroup();
        ui.BeginGroup(T("settings.group.app"));
        if (ui.LinkRow(T("settings.setup"))) _shell.Screens.Push(new SetupScreen(_shell));
        if (ui.LinkRow(T("settings.details"))) _shell.Screens.Push(new DetailsScreen(_shell));
        ui.EndGroup();
        ui.Space(8);
    }
}
