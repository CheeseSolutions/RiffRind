using RiffRind.Analysis.Detection;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// Profiles (docs/flows.md): the humans playing. The list on the left; on the right the focused profile: its name,
/// how it sees charts, how strictly it is judged, how it drives the menus. One profile always stays.
/// </summary>
internal sealed class ProfilesScreen(ShellContext shell) : IScreen
{
    private readonly string[] _keyboardViewNames = Keyboard.KeyboardLookScreen.ModeNames(shell);
    private readonly string[] _viewNames = [shell.T("view.mode.highway"), shell.T("view.mode.tab"), shell.T("view.mode.technical"), shell.T("view.mode.both")];
    private readonly string[] _theoryNames = [shell.T("profiles.theory.off"), shell.T("profiles.theory.names"), shell.T("profiles.theory.degrees")];
    private readonly string[] _strictnessNames = [shell.T("strictness.lenient"), shell.T("strictness.normal"), shell.T("strictness.strict")];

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
        ui.PageHeader(shell.T("profiles.title"));
        var (list, detail) = ui.Split(0.34f, 300, 440);
        ui.BeginPanel(list);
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
        var can = ListTool.Add | (_selected > 0 ? ListTool.Up : 0) | (_selected < profiles.Count - 1 ? ListTool.Down : 0) | (profiles.Count > 1 ? ListTool.Delete : 0);
        switch (ui.ListTools(ListTool.Add | ListTool.Up | ListTool.Down | ListTool.Delete, can, _listId))
        {
            case ListTool.Add:
                settings.AddProfile();
                _selected = settings.Profiles.Count - 1;
                break;
            case ListTool.Up:
                if (settings.MoveProfile(profile.Id, _selected - 1)) _selected--;
                break;
            case ListTool.Down:
                if (settings.MoveProfile(profile.Id, _selected + 1)) _selected++;
                break;
            case ListTool.Delete:
                var id = profile.Id;
                shell.Confirm(shell.T("profiles.delete.ask", ("name", profile.Name)), shell.T("profiles.delete.lost"), shell.T("profiles.delete"), () => shell.App.DeleteProfile(id));
                break;
        }
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext();

        ui.BeginPanel(detail, frame: true);
        ui.BeginFocusGroup();
        ui.Label(profile.Name, TextStyle.Heading);
        ui.BeginScroll("profile", ui.Remaining);
        DrawProfile(ui, settings, profile);
        ui.EndScroll();
        var inPanel = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(NavHints.Form);
        if (!active || !ui.Back()) return;
        if (inPanel) ui.Focus = _listId;
        else shell.Screens.Pop();
    }

    private void DrawProfile(Gui ui, SettingsStore settings, Profile p)
    {
        ui.BeginGroup(shell.T("profiles.group"));
        if (ui.TextField(shell.T("profiles.name"), _name) && _name.ToString().Trim() is { Length: > 0 } name) settings.Set(p with { Name = name });
        var guitar = p.Guitar.Navigation;
        if (ui.Toggle(shell.T("settings.guitarnav"), ref guitar)) settings.Set(p with { Guitar = p.Guitar with { Navigation = guitar } });
        ui.EndGroup();

        ui.BeginGroup(shell.T("profiles.group.view"));
        var view = p.View.Guitar;
        void Set(GuitarViewSettings next) => settings.Set(p with { View = p.View with { Guitar = next } });
        var mode = (int)view.Mode;
        if (ui.Choice(shell.T("profiles.guitarview"), ref mode, _viewNames)) Set(view with { Mode = (ViewMode)mode });
        var tabSpeed = view.TabSpeed;
        if (ui.Slider(shell.T("settings.tabspeed"), ref tabSpeed, 80, 600, 10, "0")) Set(view with { TabSpeed = tabSpeed });
        var fingers = view.ShowFingers;
        if (ui.Toggle(shell.T("profiles.fingers"), ref fingers)) Set(view with { ShowFingers = fingers });
        var keysMode = (int)p.View.Keyboard.Mode;
        if (ui.Choice(shell.T("profiles.keyboardview"), ref keysMode, _keyboardViewNames))
            settings.Set(p with { View = p.View.WithKeyboard(k => k with { Mode = (KeyboardViewMode)keysMode }) });
        var theory = (int)p.View.Theory;
        if (ui.Choice(shell.T("profiles.theory"), ref theory, _theoryNames)) settings.Set(p with { View = p.View with { Theory = (TheoryLabels)theory } });
        // The highway's own settings, with a preview: handedness, facing, hands, strings; and the neck of the gear played.
        var colorBlind = p.Guitar.ColorBlindStrings;
        if (ui.Toggle(shell.T("settings.colorblind"), ref colorBlind)) settings.Set(p with { Guitar = p.Guitar with { ColorBlindStrings = colorBlind } });
        // (Each instrument's page finds the profile's own gear of its kind; it opens on the one the profile is seated with.)
        if (ui.LinkRow(shell.T("profiles.look")))
        {
            var kind = Music.InstrumentKind.Guitar;
            foreach (var seat in settings.Roster.Seats)
                if (seat.Profile.Id == p.Id) { kind = seat.Gear.Instrument.Kind; break; }
            shell.Screens.Push(Panels.InstrumentUi.LookScreen(kind, shell, p.Id, null));
        }
        ui.EndGroup();

        ui.BeginGroup(shell.T("profiles.group.judging"));
        var detection = p.Detection;
        if (ui.Toggle(shell.T("settings.detection"), ref detection)) settings.Set(p with { Detection = detection });
        ui.BeginDisabled(!detection);
        var strictness = (int)p.Strictness;
        if (ui.Choice(shell.T("settings.strictness"), ref strictness, _strictnessNames)) settings.Set(p with { Strictness = (Strictness)strictness });
        ui.EndDisabled();
        ui.EndGroup();
    }
}
