using Fretbuzz.App.Panels.Guitar;
using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens.Guitar;

/// <summary>
/// The tuner (docs/flows.md): every seat side by side, each with its gear's tuning, which can be chosen or entered.
/// While it shows, the output is muted if the user wants that and plucks press no buttons.
/// </summary>
internal sealed class TunerScreen : IScreen
{

    private readonly ShellContext _shell;
    private readonly TunerPanel[] _panels = new TunerPanel[EngineAbi.MaxInputs];
    private readonly string[] _labels = new string[EngineAbi.MaxInputs], _titles = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Seat>? _seatsSeen;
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
            foreach (var seat in seats)
            {
                var tuning = machine.TuningOf(seat.Gear);
                _titles[seat.Index] = $"{seat.Gear.Name} · {seat.Profile.Name}";
                _labels[seat.Index] = _shell.T("gear.tuning.value", ("name", tuning.Name), ("notes", tuning.Describe(tuning.PrefersFlats, signs: true)));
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
        var footer = theme.RowHeight + 3 * theme.Gap;

        var top = content.Y;
        if (seats.Count == 0)
        {
            ui.BeginPanel(new RectF(left, top, total, content.Bottom - top - footer));
            ui.Label(T(App.Engine.IsRunning ? "seats.none" : "tuner.audio.off"), dim: true);
            ui.Label(T("seats.none.how"), TextStyle.Small, dim: true);
            ui.EndPanel();
        }
        foreach (var seat in seats)
        {
            var k = seat.Index;
            var panel = _panels[k];
            ui.PushId(k);
            ui.BeginPanel(new RectF(left + k * (column + 24), top, column, content.Bottom - top - footer - 2 * theme.Gap));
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
            ui.BeginScroll("tuner", ui.Remaining);
            panel.Draw(ui);
            ui.Space(8);
            if (k == 0) ui.FocusByDefault();
            ui.BeginGroup(T("tuner.tuning"));
            if (ui.ValueRow(T("tuner.tuning.row"), _labels[k])) OpenTunings(seat, panel);
            var chromatic = panel.Tuner.Chromatic;
            if (ui.Toggle(T("tuner.chromatic"), ref chromatic)) panel.Tuner.Chromatic = chromatic;
            if (ui.LinkRow(T("intonation.open.button"))) _shell.Screens.Push(new IntonationScreen(_shell, k));
            ui.EndGroup();
            // Tunings of the player's own: a new one from this one; the chosen one, when it is one of theirs, changed or deleted.
            var tuning = machine.TuningOf(seat.Gear);
            ui.BeginActions();
            if (ui.Button(T("tuner.custom.new"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: false));
            if (tuning.IsCustom)
            {
                if (ui.Button(T("tuner.custom.edit"))) _shell.Screens.Push(new TuningEditScreen(_shell, seat.Gear.Id, tuning, editing: true));
                if (ui.Button(T("tuner.custom.delete"), danger: true))
                {
                    var name = tuning.Name;
                    _shell.Confirm(_shell.T("tuner.custom.delete.ask", ("name", name)), T("tuner.custom.delete.lost"), T("tuner.custom.delete.short"), () =>
                    {
                        settings.Set(settings.Machine.WithoutCustomTuning(name));
                        panel.Tuner.LockedString = null;
                    });
                }
            }
            ui.EndActions();
            ui.EndScroll();
            ui.EndPanel();
            ui.PopId();
        }

        // For everyone.
        ui.BeginPanel(new RectF(left, content.Bottom - footer + 2 * theme.Gap, total, footer));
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
        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void OpenTunings(Seat seat, TunerPanel panel) =>
        Pickers.Tuning(_shell, seat.Gear.Id, sameInstrument: false, () => panel.Tuner.LockedString = null);
}
