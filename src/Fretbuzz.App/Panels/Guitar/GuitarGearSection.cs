using Fretbuzz.App.Screens;
using Fretbuzz.App.Screens.Guitar;
using Fretbuzz.AppCore;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Panels.Guitar;

/// <summary>A guitar's or bass's own setup on the Gear screen: its tuning, its neck on the highway, its calibration for note detection.</summary>
internal sealed class GuitarGearSection(ShellContext shell) : IGearSection
{
    private string _tuningLabel = "", _calibration = "";

    private string T(string key, params (string Name, object Value)[] args) => shell.T(key, args);

    public void Describe(Gear gear)
    {
        var tuning = shell.App.Settings.Machine.TuningOf(gear);
        _tuningLabel = $"{T("tuner.tuning")}: {tuning.Name} ({tuning.Describe(tuning.PrefersFlats, signs: true)})##tuning";
        _calibration = gear.Guitar.Calibration is { } c
            ? T("settings.guitars.calibrated", ("date", c.Measured), ("cents", c.TuningOffsetCents), ("noise", 20 * Math.Log10(Math.Max(1e-9, c.NoiseRms))), ("plucks", c.Plucks.Count))
            : T("gear.calibration.none");
    }

    public void Draw(Gui ui, Gear gear, Seat? seat)
    {
        var settings = shell.App.Settings;
        if (ui.Button(_tuningLabel)) Pickers.Tuning(shell, gear.Id, sameInstrument: true);
        // Its neck on the highway, with a preview in the view of whoever plays it.
        if (ui.Button(T("gear.neck")))
            shell.Screens.Push(new LookScreen(shell, seat?.Profile.Id ?? (gear.Profile.Length > 0 ? gear.Profile : settings.Profiles[0].Id), gear.Id));

        ui.Space(8);
        ui.Label(T("gear.calibration"), TextStyle.Heading);
        ui.Label(_calibration, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(seat is null);
        if (ui.Button(T("settings.guitars.calibrate")) && seat is not null) shell.Screens.Push(new SetupScreen(shell, SetupScreen.Step.Instrument, seat.Index));
        ui.EndDisabled();
        ui.BeginDisabled(gear.Guitar.Calibration is null);
        if (ui.Button(T("gear.calibration.forget"))) settings.Set(gear.WithCalibration(null));
        ui.EndDisabled();
        ui.EndRow();
    }
}
