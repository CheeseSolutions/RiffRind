using System.Numerics;
using RiffRind.App.Panels;
using RiffRind.App.Panels.Guitar;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Ui;

namespace RiffRind.App.Screens.Guitar;

/// <summary>
/// The tuner (docs/flows.md): every seat side by side, each with its gear's tuning, which can be chosen or entered.
/// While it shows, the output is muted if the user wants that and plucks press no buttons.
/// </summary>
internal sealed class TunerScreen : IScreen
{

    private readonly ShellContext _shell;
    private readonly TunerPanel[] _panels = new TunerPanel[EngineAbi.MaxInputs];
    private readonly string[] _titles = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Seat>? _seatsSeen;
    private List<Tuning> _tunings = [];
    private string[] _tuningNames = [];
    private MachineSettings? _machineSeen;

    public TunerScreen(ShellContext shell)
    {
        _shell = shell;
        for (var k = 0; k < _panels.Length; k++) _panels[k] = new TunerPanel(shell, k);
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Leave()
    {
        foreach (var p in _panels) p.Dispose();
    }

    public void Draw(Gui ui, bool active)
    {
        if (active) _shell.InstrumentsBusy = true; // strings are being tuned, not pressing buttons
        var settings = App.Settings;
        var seats = settings.Roster.Seats;
        var machine = settings.Machine;
        if (!ReferenceEquals(seats, _seatsSeen) || !ReferenceEquals(machine, _machineSeen))
        {
            _seatsSeen = seats;
            _machineSeen = machine;
            _tunings = [.. machine.Tunings];
            _tuningNames = [.. _tunings.Select(t => _shell.T("gear.tuning.value", ("name", t.Name), ("notes", t.Describe(t.PrefersFlats, signs: true))))];
            foreach (var seat in seats)
            {
                var tuning = machine.TuningOf(seat.Gear);
                _titles[seat.Index] = $"{seat.Gear.Name} · {seat.Profile.Name}";
            }
            for (var k = seats.Count; k < _panels.Length; k++) _panels[k].Tuner.Active = false;
        }
        var theme = ui.Theme;
        ui.PageHeader(T("tuner.title"));
        var content = ui.Page;
        var count = Math.Max(1, seats.Count);
        var column = Math.Min(820, (content.W - 24 * (count - 1)) / count);
        var total = column * count + 24 * (count - 1);
        var left = content.X + (content.W - total) / 2;

        // For everyone, on top where it is seen at once: whether the speakers are quiet meanwhile, and the pitch of A.
        ui.BeginPanel(new RectF(left, content.Y, total, theme.RowHeight));
        if (seats.Count == 0) ui.FocusByDefault();
        ui.BeginRow([0, 0]);
        var mute = machine.TunerMutesOutput;
        if (ui.Toggle(T("tuner.mute"), ref mute))
        {
            settings.Set(machine with { TunerMutesOutput = mute });
            _panels[0].Tuner.ApplyMute();
        }
        var a4 = machine.ReferenceA;
        if (ui.Slider(T("tuner.a4"), ref a4, 430, 450, 0.1f, "0.0", " Hz")) settings.Set(settings.Machine with { ReferenceA = MathF.Round(a4, 1) });
        ui.EndRow();
        ui.EndPanel();
        var top = content.Y + theme.RowHeight + 2 * theme.Gap;
        if (seats.Count == 0)
        {
            ui.BeginPanel(new RectF(left, top, total, content.Bottom - top));
            ui.Label(T(App.Engine.IsRunning ? "seats.none" : "tuner.audio.off"), dim: true);
            ui.Label(T("seats.none.how"), TextStyle.Small, dim: true);
            ui.EndPanel();
        }
        foreach (var seat in seats)
        {
            var k = seat.Index;
            var panel = _panels[k];
            ui.PushId(k);
            ui.BeginPanel(new RectF(left + k * (column + 24), top, column, content.Bottom - top));
            ui.Label(_titles[k], TextStyle.Heading);
            if (!Instruments.Of(seat.Gear).ListenedTo)
            {
                // (Keys report their notes: there is nothing to tune.)
                panel.Tuner.Active = false;
                ui.Label(T("tuner.nothing"), dim: true);
                ui.EndPanel();
                ui.PopId();
                continue;
            }
            // On top, the tuning and what is done to tunings, right beside it: a new one, and one of the player's
            // own changed (renamed too) or deleted.
            var tuning = machine.TuningOf(seat.Gear);
            var chosen = Math.Max(0, _tunings.FindIndex(t => t.Id == tuning.Id));
            if (k == 0) ui.FocusByDefault();
            ui.BeginToolRow(3);
            if (ui.Dropdown(T("tuner.tuning"), ref chosen, _tuningNames) && settings.Machine.FindGear(seat.Gear.Id) is { } gear)
            {
                settings.Set(gear.WithTuning(_tunings[chosen]));
                panel.Tuner.LockedString = null;
            }
            if (ui.RowTool(Icon.Plus, "new", tip: T("tip.tuning.new"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: false));
            ui.BeginDisabled(!tuning.IsCustom); // (the built-in ones stay as they are: "new" starts from the chosen one)
            if (ui.RowTool(Icon.Pencil, "edit", tip: T("tip.tuning.edit"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: true));
            if (ui.RowTool(Icon.Trash2, "delete", danger: true, tip: T("tip.tuning.delete")))
            {
                var name = tuning.Name;
                _shell.Confirm(_shell.T("tuner.custom.delete.ask", ("name", name)), T("tuner.custom.delete.lost"), T("tuner.custom.delete.short"), () =>
                {
                    settings.Set(settings.Machine.WithoutCustomTuning(name));
                    panel.Tuner.LockedString = null;
                });
            }
            ui.EndDisabled();
            ui.EndToolRow();
            ui.BeginScroll("tuner", ui.Remaining);
            panel.Draw(ui);
            ui.Space(8);
            ui.BeginGroup(T("tuner.more"));
            var chromatic = panel.Tuner.Chromatic;
            if (ui.Toggle(T("tuner.chromatic"), ref chromatic)) panel.Tuner.Chromatic = chromatic;
            if (ui.LinkRow(T("intonation.open.button"))) _shell.Screens.Push(new IntonationScreen(_shell, k));
            ui.EndGroup();
            ui.EndScroll();
            ui.EndPanel();
            ui.PopId();
        }
        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }
}
