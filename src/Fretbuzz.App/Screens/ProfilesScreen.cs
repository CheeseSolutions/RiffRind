using Fretbuzz.App.Screens.Guitar;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Profiles (docs/flows.md): the humans playing. The list on the left; on the right the focused profile: its name,
/// how it sees charts, how strictly it is judged, how it drives the menus. One profile always stays.
/// </summary>
internal sealed class ProfilesScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly string[] ViewNames = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    private static readonly string[] TheoryNames = ["Off", "Chord names and keys", "Names, keys and degrees (I IV V)"];
    private static readonly string[] StrictnessNames = ["Lenient", "Normal", "Strict"];

    private readonly TextBuffer _name = new(48);
    private int _selected;
    private string _focused = "\0";
    private uint _listId;

    public void Draw(Gui ui, bool active)
    {
        var settings = shell.App.Settings;
        var profiles = settings.Profiles;
        _selected = Math.Clamp(_selected, 0, profiles.Count - 1);
        var profile = profiles[_selected];
        if (profile.Id != _focused)
        {
            _focused = profile.Id;
            _name.Set(profile.Name);
        }

        var theme = ui.Theme;
        var content = ui.Page;
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.34f, 300, 440));
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(shell.T("profiles.title"), TextStyle.Title);
        ui.Label(shell.T("profiles.help"), TextStyle.Small, dim: true);
        _listId = ui.Id("profiles");
        var activated = -1;
        ui.FocusByDefault();
        var range = ui.BeginList("profiles", profiles.Count, ref _selected, Math.Max(theme.RowHeight * 2, ui.Remaining - theme.RowHeight - theme.Gap));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) activated = i;
            ui.TextIn(new RectF(row.X, row.Y, row.W - 140, row.H), profiles[i].Name, theme.Text);
            // Where it sits now.
            foreach (var seat in settings.Roster.Seats)
                if (seat.Profile.Id == profiles[i].Id) ui.TextIn(new RectF(row.Right - 140, row.Y, 140, row.H), seat.Gear.Name, theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        if (ui.Button(shell.T("profiles.add")))
        {
            settings.AddProfile();
            _selected = settings.Profiles.Count - 1;
        }
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext();

        ui.BeginPanel(new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        ui.Label(profile.Name, TextStyle.Heading);
        ui.BeginScroll("profile", ui.Remaining);
        DrawProfile(ui, settings, profile);
        ui.EndScroll();
        var inPanel = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inPanel) ui.Focus = _listId;
        else shell.Screens.Pop();
    }

    private void DrawProfile(Gui ui, SettingsStore settings, Profile p)
    {
        if (ui.TextField(shell.T("profiles.name"), _name) && _name.ToString().Trim() is { Length: > 0 } name) settings.Set(p with { Name = name });

        var view = p.View.Guitar;
        void Set(GuitarViewSettings next) => settings.Set(p with { View = p.View with { Guitar = next } });
        var mode = (int)view.Mode;
        if (ui.Choice(shell.T("settings.view"), ref mode, ViewNames)) Set(view with { Mode = (ViewMode)mode });
        var tabSpeed = view.TabSpeed;
        if (ui.Slider(shell.T("settings.tabspeed"), ref tabSpeed, 80, 600, 10, "0")) Set(view with { TabSpeed = tabSpeed });
        var fingers = view.ShowFingers;
        if (ui.Toggle(shell.T("profiles.fingers"), ref fingers)) Set(view with { ShowFingers = fingers });
        var theory = (int)p.View.Theory;
        if (ui.Choice(shell.T("profiles.theory"), ref theory, TheoryNames)) settings.Set(p with { View = p.View with { Theory = (TheoryLabels)theory } });
        // The highway's own settings, with a preview: handedness, facing, hands, strings; and the neck of the gear played.
        if (ui.Button(shell.T("profiles.look")))
        {
            // (The gear in the profile's seat, else one that is the profile's.)
            string? gear = null;
            foreach (var g in settings.Machine.Gears)
                if (gear is null && g.Profile == p.Id) gear = g.Id;
            foreach (var seat in settings.Roster.Seats)
                if (seat.Profile.Id == p.Id) gear = seat.Gear.Id;
            shell.Screens.Push(new LookScreen(shell, p.Id, gear));
        }
        // The keyboard's: ghost hands, finger numbers, what is written on the keys.
        if (ui.Button(shell.T("profiles.keyslook"))) shell.Screens.Push(Panels.InstrumentUi.LookScreen(Music.InstrumentKind.Keyboard, shell, p.Id, null));
        var colorBlind = p.Guitar.ColorBlindStrings;
        if (ui.Toggle(shell.T("settings.colorblind"), ref colorBlind)) settings.Set(p with { Guitar = p.Guitar with { ColorBlindStrings = colorBlind } });

        var detection = p.Detection;
        if (ui.Toggle(shell.T("settings.detection"), ref detection)) settings.Set(p with { Detection = detection });
        ui.BeginDisabled(!detection);
        var strictness = (int)p.Strictness;
        if (ui.Choice(shell.T("settings.strictness"), ref strictness, StrictnessNames)) settings.Set(p with { Strictness = (Strictness)strictness });
        ui.EndDisabled();
        var guitar = p.Guitar.Navigation;
        if (ui.Toggle(shell.T("settings.guitarnav"), ref guitar)) settings.Set(p with { Guitar = p.Guitar with { Navigation = guitar } });

        ui.Space(8);
        ui.BeginDisabled(settings.Profiles.Count <= 1);
        if (ui.Button(shell.T("profiles.delete")) && settings.RemoveProfile(p.Id)) ui.Focus = _listId;
        ui.EndDisabled();
    }
}
