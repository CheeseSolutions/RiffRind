using RiffRind.App.Screens;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Ui;

namespace RiffRind.App.Panels.Guitar;

/// <summary>A guitar's or bass's own setup on the Gear screen: its tuning, its neck on the highway, its calibration for note detection.</summary>
internal sealed class GuitarGearSection(ShellContext shell) : IGearSection
{
    private string _calibration = "";
    private List<Music.Guitar.Tuning> _tunings = [];
    private string[] _tuningNames = [];
    private int _tuning;

    private string T(string key, params (string Name, object Value)[] args) => shell.T(key, args);

    public void Describe(Gear gear)
    {
        var tuning = shell.App.Settings.Machine.TuningOf(gear);
        // (The instrument is chosen above: its own tunings.)
        _tunings = [.. shell.App.Settings.Machine.Tunings.Where(t => t.Instrument == gear.Instrument)];
        _tuningNames = [.. _tunings.Select(t => T("gear.tuning.value", ("name", t.Name), ("notes", t.Describe(t.PrefersFlats, signs: true))))];
        _tuning = Math.Max(0, _tunings.FindIndex(t => t.Id == tuning.Id));
        _calibration = gear.Guitar.Calibration is { } c
            ? T("settings.guitars.calibrated", ("date", c.Measured), ("cents", c.TuningOffsetCents), ("noise", 20 * Math.Log10(Math.Max(1e-9, c.NoiseRms))), ("plucks", c.Plucks.Count))
            : T("gear.calibration.none");
    }

    public void Draw(Gui ui, Gear gear, Seat? seat)
    {
        var settings = shell.App.Settings;
        ui.BeginGroup(T("gear.group.guitar"));
        var tuning = _tuning;
        if (ui.Dropdown(T("tuner.tuning"), ref tuning, _tuningNames) && tuning < _tunings.Count) settings.Set(gear.WithTuning(_tunings[tuning]));
        // Its neck on the highway, with a preview in the view of whoever plays it.
        if (ui.LinkRow(T("gear.neck")))
            shell.Screens.Push(new LookScreen(shell, seat?.Profile.Id ?? (gear.Profile.Length > 0 ? gear.Profile : settings.Profiles[0].Id), gear.Id));
        ui.EndGroup();

        ui.BeginGroup(T("gear.calibration"));
        ui.BeginDisabled(seat is null);
        if (ui.ActionRow(T("gear.calibration.row"), T("settings.guitars.calibrate.short")) && seat is not null) shell.Screens.Push(new SetupScreen(shell, SetupScreen.Step.Instrument, seat.Index));
        ui.EndDisabled();
        ui.Note(seat is null ? T("gear.calibration.noseat") : _calibration);
        if (gear.Guitar.Calibration is not null && ui.ActionRow(T("gear.calibration.forget.row"), T("gear.calibration.forget.short"), danger: true))
        {
            var id = gear.Id;
            shell.Confirm(shell.T("gear.calibration.forget.ask", ("name", gear.Name)), T("gear.calibration.forget.lost"), T("gear.calibration.forget.short"),
                () => { if (settings.Machine.FindGear(id) is { } g) settings.Set(g.WithCalibration(null)); });
        }
        ui.EndGroup();
    }
}
