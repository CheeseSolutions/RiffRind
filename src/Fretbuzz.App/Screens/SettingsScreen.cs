using Fretbuzz.Analysis.Detection;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The settings a player needs to get going: audio devices and levels, display, how songs are shown. Everything
/// applies at once, except what restarts the audio (devices, buffer), which waits until the choice has stood for a
/// moment, so stepping through a list doesn't restart the engine at every step.
/// </summary>
internal sealed class SettingsScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly float[] Scales = [0.75f, 1, 1.25f, 1.5f, 1.75f, 2];
    private static readonly string[] ScaleNames = [.. Scales.Select(s => $"{s * 100:0} %")];
    private static readonly string[] ViewNames = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    private static readonly string[] StrictnessNames = ["Lenient", "Normal", "Strict"];

    private readonly ShellContext _shell;
    private readonly AudioSection _audio;
    private List<GuitarProfile>? _guitarsSeen;
    private string _activeSeen = "\0", _guitarInfo = "", _plugins = "";
    private string[] _guitarNames = [];
    private (bool, int, int, int, int) _pluginsOf = (false, -1, -1, -1, -1);
    private string[] _players = [];

    public SettingsScreen(ShellContext shell)
    {
        _shell = shell;
        _audio = new AudioSection(shell);
    }

    private AppHost App => _shell.App;
    private MachineSettings M => _audio.Shown;
    private MachineSettings Stored => App.Settings.Machine;
    private void Now(MachineSettings next) => _audio.Now(next);
    private PlayerProfile P => App.Settings.Player;

    public void Leave() => _audio.Flush();

    public void Draw(Ui.Ui ui, bool active)
    {
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_shell.T("settings.title"), TextStyle.Title);
        ui.BeginScroll("settings", ui.Remaining);
        ui.Label(_shell.T("settings.audio"), TextStyle.Heading);
        ui.FocusByDefault();
        _audio.Draw(ui);
        if (ui.Button(_shell.T("settings.latency"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Latency));
        if (ui.Button(_shell.T("settings.setup"))) _shell.Screens.Push(new SetupScreen(_shell));
        DrawPlayers(ui);
        DrawDisplay(ui);
        DrawPlaying(ui);
        DrawGuitars(ui);
        DrawLibrary(ui);
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void DrawDisplay(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.display"), TextStyle.Heading);
        var m = M;
        var scale = 0;
        for (var i = 1; i < Scales.Length; i++) if (Math.Abs(Scales[i] - m.UiScale) < Math.Abs(Scales[scale] - m.UiScale)) scale = i;
        if (ui.Choice(_shell.T("settings.scale"), ref scale, ScaleNames)) Now(Stored with { UiScale = Scales[scale] });
        var fullscreen = m.Fullscreen;
        if (ui.Toggle(_shell.T("settings.fullscreen"), ref fullscreen)) Now(Stored with { Fullscreen = fullscreen });
        var guitar = P.GuitarNavigation;
        if (ui.Toggle(_shell.T("settings.guitarnav"), ref guitar)) App.Settings.Set(P with { GuitarNavigation = guitar });
        var colorBlind = P.ColorBlindStrings;
        if (ui.Toggle(_shell.T("settings.colorblind"), ref colorBlind)) App.Settings.Set(P with { ColorBlindStrings = colorBlind });
    }

    /// <summary>The guitars calibrated for note detection: which one is played, calibrate another, delete.</summary>
    private void DrawGuitars(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.guitars"), TextStyle.Heading);
        var p = P;
        if (!ReferenceEquals(p.Guitars, _guitarsSeen) || p.ActiveGuitar != _activeSeen)
        {
            _guitarsSeen = p.Guitars;
            _activeSeen = p.ActiveGuitar;
            _guitarNames = [.. p.Guitars.Select(g => g.Name)];
            _guitarInfo = p.Guitar is { } g
                ? $"{g.Measured:yyyy-MM-dd} · {g.TuningOffsetCents:+0;-0} cents · {_shell.T("setup.guitar.noise")} {20 * Math.Log10(Math.Max(1e-9, g.NoiseRms)):0} dBFS · {g.Plucks.Count} {_shell.T("settings.guitars.plucks")}"
                : _shell.T("settings.guitars.none");
        }
        var active = p.Guitar;
        if (active is not null)
        {
            var index = Math.Max(0, Array.IndexOf(_guitarNames, active.Name));
            if (ui.Choice(_shell.T("settings.guitars.active"), ref index, _guitarNames)) App.Settings.Set(p with { ActiveGuitar = _guitarNames[index] });
        }
        ui.Label(_guitarInfo, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        if (ui.Button(_shell.T("settings.guitars.calibrate"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Guitar));
        ui.BeginDisabled(active is null);
        if (ui.Button(_shell.T("settings.guitars.delete")) && active is not null)
            App.Settings.Set(p with { Guitars = [.. p.Guitars.Where(g => g.Name != active.Name)], ActiveGuitar = "" });
        ui.EndDisabled();
        ui.EndRow();
    }

    /// <summary>Where songs and plugins come from.</summary>
    private void DrawLibrary(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.library"), TextStyle.Heading);
        if (ui.Button(_shell.T("settings.songfolders"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Songs));
        var catalog = App.NativePlugins;
        var (done, total) = catalog.Progress;
        var errors = catalog.Scanning ? 0 : catalog.Errors.Count;
        var now = (catalog.Scanning, done, total, catalog.Scanning ? 0 : catalog.Plugins.Count, errors);
        if (now != _pluginsOf)
        {
            _pluginsOf = now;
            _plugins = catalog.Scanning ? $"{_shell.T("settings.plugins.scanning")} {done} / {total}"
                : $"{now.Item4} {_shell.T("settings.plugins.found")}" + (errors > 0 ? $" · {errors} {_shell.T("settings.plugins.failed")}" : "");
        }
        ui.Label(_plugins, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(catalog.Scanning);
        if (ui.Button(_shell.T("settings.plugins.rescan"))) catalog.Rescan(full: true);
        ui.EndDisabled();
        if (ui.Button(_shell.T("settings.plugins.folder")) && Shell.OpenFolder(App.Plugins.Folder) is { } error) ui.Toast(error, ToastKind.Error);
        ui.EndRow();
        if (ui.Button(_shell.T("settings.details"))) _shell.Screens.Push(new DetailsScreen(_shell));
        ui.Space(8);
    }

    /// <summary>
    /// One player per guitar input (up to <see cref="EngineAbi.MaxInputs"/>), each with an own profile and tone. The
    /// rows of this screen that belong to a player (input, gain, playing, guitars) are the chosen player's.
    /// </summary>
    private void DrawPlayers(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.players"), TextStyle.Heading);
        ui.Label(_shell.T("settings.players.help"), TextStyle.Small, dim: true);
        var count = Stored.Inputs.Count;
        var active = App.Settings.ActivePlayer;
        if (_players.Length != count) _players = [.. Enumerable.Range(1, count).Select(k => $"{_shell.T("settings.player")} {k}")];
        if (count > 1)
        {
            var player = active;
            if (ui.Choice(_shell.T("settings.player.active"), ref player, _players)) Players(m => m with { ActivePlayer = player });
        }
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(count >= EngineAbi.MaxInputs);
        if (ui.Button(_shell.T("settings.players.add"))) Players(m => m with { Inputs = [.. m.Inputs, new InputDevice()], ActivePlayer = m.Inputs.Count });
        ui.EndDisabled();
        ui.BeginDisabled(count <= 1);
        if (ui.Button(_shell.T("settings.players.remove")) && count > 1)
        {
            Players(m => m with { Inputs = [.. m.Inputs.Take(m.Inputs.Count - 1)], ActivePlayer = Math.Min(active, m.Inputs.Count - 2) });
            App.Engine.ApplyLevels();
        }
        ui.EndDisabled();
        ui.EndRow();
    }

    /// <summary>A change of who plays: what the audio rows still hold back is applied first, so it isn't lost or moved to another player.</summary>
    private void Players(Func<MachineSettings, MachineSettings> change)
    {
        _audio.Flush();
        App.Settings.Set(change(Stored));
    }

    private void DrawPlaying(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.playing"), TextStyle.Heading);
        var view = P.View;
        void Set(ViewSettings next) => App.Settings.Set(P with { View = next });
        var mode = (int)view.Mode;
        if (ui.Choice(_shell.T("settings.view"), ref mode, ViewNames)) Set(view with { Mode = (ViewMode)mode });
        var speed = view.NoteSpeed;
        if (ui.Slider(_shell.T("settings.notespeed"), ref speed, 4, 20, 0.5f, "0.0")) Set(view with { NoteSpeed = speed });
        var tabSpeed = view.TabSpeed;
        if (ui.Slider(_shell.T("settings.tabspeed"), ref tabSpeed, 80, 600, 10, "0")) Set(view with { TabSpeed = tabSpeed });
        var left = view.LeftHanded;
        if (ui.Toggle(_shell.T("settings.lefthanded"), ref left)) Set(view with { LeftHanded = left });
        var lowTop = view.LowStringOnTop;
        if (ui.Toggle(_shell.T("settings.lowtop"), ref lowTop)) Set(view with { LowStringOnTop = lowTop });
        var numbers = view.ShowFretNumbersOnNotes;
        if (ui.Toggle(_shell.T("settings.fretnumbers"), ref numbers)) Set(view with { ShowFretNumbersOnNotes = numbers });
        var detection = P.Detection;
        if (ui.Toggle(_shell.T("settings.detection"), ref detection)) App.Settings.Set(P with { Detection = detection });
        ui.BeginDisabled(!detection);
        var strictness = (int)P.Strictness;
        if (ui.Choice(_shell.T("settings.strictness"), ref strictness, StrictnessNames)) App.Settings.Set(P with { Strictness = (Strictness)strictness });
        ui.EndDisabled();
    }

}
