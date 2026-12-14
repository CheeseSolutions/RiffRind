using RiffRind.App.Panels;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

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

    private const string AppName = "RiffRind";
    /// <summary>The large entries' type size, how far they stand in from the window's edge, and the players' column.</summary>
    private const float EntrySize = 46, SeatsWidth = 400, LinkGap = 30;

    public void Draw(Gui ui, bool active)
    {
        DrawStatus(ui, ui.Banner(AppName));
        var content = ui.Page;
        if (UpdateStrip.Shows(shell.Updates))
        {
            var strip = UpdateStrip.Height(ui);
            UpdateStrip.Draw(ui, shell, shell.Updates, content with { H = strip });
            content = content with { Y = content.Y + strip + ui.Theme.Gap, H = Math.Max(0, content.H - strip - ui.Theme.Gap) };
        }
        var seats = Math.Min(SeatsWidth, content.W * 0.4f);
        // (The entries' rows start left of their words, which stand under the banner's name.)
        var left = ui.MenuMargin - Gui.MenuTextInset;
        var menu = content with { X = left, W = content.Right - seats - ui.Theme.ColumnGap * 2 - left };
        // What the app is for, large; where it is set up, small, along the bottom.
        ui.BeginPanel(menu);
        ui.FocusByDefault();
        if (ui.MenuItem(shell.T("menu.play"), shell.T("menu.play.about"), EntrySize)) shell.Screens.Push(new SongsScreen(shell));
        if (ui.MenuItem(shell.T("menu.learn"), shell.T("menu.learn.about"), EntrySize)) shell.Screens.Push(new LearnScreen(shell));
        if (ui.MenuItem(shell.T("menu.studio"), shell.T("menu.studio.about"), EntrySize)) shell.Screens.Push(new StudioScreen(shell));
        if (ui.MenuItem(shell.T("menu.tuner"), shell.T("menu.tuner.about"), EntrySize)) shell.Screens.Push(new TunerScreen(shell));
        ui.Space(Math.Max(0, ui.Remaining - ui.Theme.RowHeight - ui.Theme.Gap));
        float Link(string key) => MathF.Ceiling(ui.TextWidth(shell.T(key), TextStyle.Heading)) + LinkGap;
        ui.BeginRow([Gui.MenuTextInset - ui.Theme.Gap, Link("menu.profiles"), Link("menu.gear"), Link("menu.settings"), Link("menu.quit")]);
        ui.Reserve();
        if (ui.LinkButton(shell.T("menu.profiles"))) shell.Screens.Push(new ProfilesScreen(shell));
        if (ui.LinkButton(shell.T("menu.gear"))) shell.Screens.Push(new GearScreen(shell));
        if (ui.LinkButton(shell.T("menu.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.LinkButton(shell.T("menu.quit"))) shell.Quit = true;
        ui.EndRow();
        ui.EndPanel();

        _seats.Draw(ui, new RectF(content.Right - seats, content.Y, seats, content.H));
        ui.HintBar(Hints);
        if (active) ui.Back(); // nowhere to go back to
    }

    /// <summary>The audio's state on the banner: a light and the sentence.</summary>
    private void DrawStatus(Gui ui, RectF banner)
    {
        var engine = shell.App.Engine;
        ref readonly var s = ref engine.Status;
        var now = (s.State, engine.Started, (int)s.SampleRate, s.Frames, engine.Error);
        if (now != _statusOf)
        {
            _statusOf = now;
            _status = engine.IsRunning ? shell.T("menu.audio.on", ("ms", s.Frames * 1000.0 / Math.Max(1, s.SampleRate)))
                : engine.Error is { } error ? $"{shell.T("menu.audio.failed")}: {error}"
                : shell.T("menu.audio.off");
        }
        var theme = ui.Theme;
        var width = Math.Min(banner.W - 26, ui.TextWidth(_status, TextStyle.Small) + 2);
        var text = new RectF(banner.Right - width, banner.Y, width, banner.H);
        ui.TextIn(text, _status, theme.PanelText, TextStyle.Small);
        // (Dark on the cream panel: the light's colour is read against its rim.)
        var light = engine.IsRunning ? theme.Good : engine.Error is not null ? theme.Bad : theme.Warn;
        ui.Dot(text.X - 16, text.CenterY, 14, theme.PanelText);
        ui.Dot(text.X - 16, text.CenterY, 10, Theme.Darker(light, 0.25f));
    }
}
