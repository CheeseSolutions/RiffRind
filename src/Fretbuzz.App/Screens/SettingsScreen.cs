using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Settings (docs/flows.md): what belongs to this computer rather than to a gear or a profile. The sound output and
/// its latency, the display, playing, recording, plugins. Audio changes are applied shortly after they are made
/// (the engine restarts by itself).
/// </summary>
internal sealed class SettingsScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly float[] Scales = [0.75f, 1, 1.25f, 1.5f, 1.75f, 2];
    private static readonly string[] ScaleNames = [.. Scales.Select(s => $"{s * 100:0} %")];

    private readonly ShellContext _shell;
    private readonly AudioSection _audio;
    private readonly TextBuffer _folder;
    private readonly string[] _modes;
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
    private string T(string key) => _shell.T(key);

    public void Leave() => _audio.Flush();

    public void Draw(Ui.Ui ui, bool active)
    {
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(T("settings.title"), TextStyle.Title);
        ui.BeginScroll("settings", ui.Remaining);
        ui.Label(T("settings.audio"), TextStyle.Heading);
        ui.FocusByDefault();
        _audio.Draw(ui);
        if (ui.Button(T("settings.latency"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Latency));
        DrawDisplay(ui);
        DrawPlaying(ui);
        DrawRecording(ui);
        DrawLibrary(ui);
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void DrawDisplay(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(T("settings.display"), TextStyle.Heading);
        var m = M;
        var scale = 0;
        for (var i = 1; i < Scales.Length; i++) if (Math.Abs(Scales[i] - m.UiScale) < Math.Abs(Scales[scale] - m.UiScale)) scale = i;
        if (ui.Choice(T("settings.scale"), ref scale, ScaleNames)) Now(Stored with { UiScale = Scales[scale] });
        var fullscreen = m.Fullscreen;
        if (ui.Toggle(T("settings.fullscreen"), ref fullscreen)) Now(Stored with { Fullscreen = fullscreen });
    }

    private void DrawPlaying(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(T("settings.playing"), TextStyle.Heading);
        var tuner = M.TunerBeforeSongs;
        if (ui.Toggle(T("settings.tunerbefore"), ref tuner)) Now(Stored with { TunerBeforeSongs = tuner });
        ui.Label(T("settings.playing.help"), TextStyle.Small, dim: true);
    }

    private void DrawRecording(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(T("record.title"), TextStyle.Heading);
        var m = M;
        ui.BeginDisabled(App.Recording.IsRecording);
        var mode = (int)m.RecordMode;
        if (ui.Choice(T("record.mode"), ref mode, _modes)) Now(Stored with { RecordMode = (RecordMode)mode });
        if (ui.TextField(T("record.folder"), _folder))
        {
            var typed = PickerScreen.TypedPath(_folder.ToString());
            try { Now(Stored with { RecordFolder = typed.Length == 0 ? "" : Path.GetFullPath(typed) }); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        ui.EndDisabled();
        if (m.RecordingFolder != _folderSeen)
        {
            _folderSeen = m.RecordingFolder;
            _goesTo = $"{T("record.goes")} {_folderSeen}";
        }
        ui.Label(_goesTo, TextStyle.Small, dim: true);
    }

    private void DrawLibrary(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(T("settings.library"), TextStyle.Heading);
        if (ui.Button(T("settings.songfolders"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Songs));
        var catalog = App.NativePlugins;
        var (done, total) = catalog.Progress;
        var errors = catalog.Scanning ? 0 : catalog.Errors.Count;
        var now = (catalog.Scanning, done, total, catalog.Scanning ? 0 : catalog.Plugins.Count, errors);
        if (now != _pluginsOf)
        {
            _pluginsOf = now;
            _plugins = catalog.Scanning ? $"{T("settings.plugins.scanning")} {done} / {total}"
                : $"{now.Item4} {T("settings.plugins.found")}" + (errors > 0 ? $" · {errors} {T("settings.plugins.failed")}" : "");
        }
        ui.Label(_plugins, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(catalog.Scanning);
        if (ui.Button(T("settings.plugins.rescan"))) catalog.Rescan(full: true);
        ui.EndDisabled();
        if (ui.Button(T("settings.plugins.folder")) && Shell.OpenFolder(App.Plugins.Folder) is { } error) ui.Toast(error, ToastKind.Error);
        ui.EndRow();
        if (ui.Button(T("settings.setup"))) _shell.Screens.Push(new SetupScreen(_shell));
        if (ui.Button(T("settings.details"))) _shell.Screens.Push(new DetailsScreen(_shell));
        ui.Space(8);
    }
}
