using Fretbuzz.App.Screens.Guitar;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The first screen, the hub (docs/flows.md): Play, Learn, Studio, Tuner, Profiles, Gear,
/// Settings, Quit on the left; on the right who sits where (<see cref="SeatsPanel"/>).
/// </summary>
internal sealed class MainMenuScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select")];

    private readonly SeatsPanel _seats = new(shell);
    private string _status = "";
    private (EngineState, bool, int, int, string?) _statusOf = ((EngineState)(-1), false, 0, 0, null);

    public void Draw(Gui ui, bool active)
    {
        var content = ui.Page;
        var left = Math.Min(520, content.W * 0.5f);
        ui.BeginPanel(new RectF(content.X + Math.Max(0, content.W * 0.06f), content.Y + content.H * 0.06f, left, content.H * 0.94f));
        ui.Label("Fretbuzz", TextStyle.Title);
        DrawStatus(ui);
        ui.Space(20);
        ui.FocusByDefault();
        if (ui.Button(shell.T("menu.play"), primary: true)) shell.Screens.Push(new SongsScreen(shell));
        if (ui.Button(shell.T("menu.learn"))) shell.Screens.Push(new LearnScreen(shell));
        if (ui.Button(shell.T("menu.studio"))) shell.Screens.Push(new StudioScreen(shell));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.Button(shell.T("menu.profiles"))) shell.Screens.Push(new ProfilesScreen(shell));
        if (ui.Button(shell.T("menu.gear"))) shell.Screens.Push(new GearScreen(shell));
        if (ui.Button(shell.T("menu.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.Button(shell.T("menu.quit"))) shell.Quit = true;
        ui.EndPanel();

        var x = content.X + Math.Max(0, content.W * 0.06f) + left + 32;
        _seats.Draw(ui, new RectF(x, content.Y + content.H * 0.06f, Math.Min(420, content.Right - x), content.H * 0.94f));
        ui.HintBar(Hints);
        if (active) ui.Back(); // nowhere to go back to
    }

    private void DrawStatus(Gui ui)
    {
        var engine = shell.App.Engine;
        ref readonly var s = ref engine.Status;
        var now = (s.State, engine.Started, (int)s.SampleRate, s.Frames, engine.Error);
        if (now != _statusOf)
        {
            _statusOf = now;
            _status = engine.IsRunning ? $"{shell.T("menu.audio.on")} · {s.SampleRate / 1000:0.#} kHz · {s.Frames} frames"
                : engine.Error is { } error ? $"{shell.T("menu.audio.failed")}: {error}"
                : shell.T("menu.audio.off");
        }
        var rect = ui.Reserve(ui.Theme.SmallSize * 1.6f);
        ui.TextIn(rect, _status, engine.IsRunning ? ui.Theme.Good : engine.Error is not null ? ui.Theme.Bad : ui.Theme.Warn, TextStyle.Small);
    }
}
