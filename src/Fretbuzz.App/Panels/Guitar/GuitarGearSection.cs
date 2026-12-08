using Fretbuzz.App.Screens;
using Fretbuzz.App.Screens.Guitar;
using Fretbuzz.AppCore;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Panels.Guitar;

/// <summary>A guitar's or bass's own setup on the Gear screen: its tuning, its neck on the highway, its calibration for note detection.</summary>
internal sealed class GuitarGearSection(ShellContext shell) : IGearSection
{
    private string _tuning = "", _calibration = "";

    private string T(string key, params (string Name, object Value)[] args) => shell.T(key, args);

    public void Describe(Gear gear)
    {
        var tuning = shell.App.Settings.Machine.TuningOf(gear);
        _tuning = T("gear.tuning.value", ("name", tuning.Name), ("notes", tuning.Describe(tuning.PrefersFlats, signs: true)));
        _calibration = gear.Guitar.Calibration is { } c
            ? T("settings.guitars.calibrated", ("date", c.Measured), ("cents", c.TuningOffsetCents), ("noise", 20 * Math.Log10(Math.Max(1e-9, c.NoiseRms))), ("plucks", c.Plucks.Count))
            : T("gear.calibration.none");
    }

    public void Draw(Gui ui, Gear gear, Seat? seat)
    {
        var settings = shell.App.Settings;
        ui.BeginGroup(T("gear.group.guitar"));
        if (ui.ValueRow(T("tuner.tuning"), _tuning)) Pickers.Tuning(shell, gear.Id, sameInstrument: true);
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
