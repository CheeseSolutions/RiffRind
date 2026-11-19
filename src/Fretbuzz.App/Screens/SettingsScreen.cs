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
        if (ui.Button(_shell.T("settings.setup"))) _shell.Screens.Push(new SetupScreen(_shell));
        DrawDisplay(ui);
        DrawPlaying(ui);
        ui.Space(8);
        ui.Label(_shell.T("settings.more"), TextStyle.Small, dim: true);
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
