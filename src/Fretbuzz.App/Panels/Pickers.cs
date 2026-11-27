using Fretbuzz.AppCore;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels;

/// <summary>Pickers more than one screen opens.</summary>
internal static class Pickers
{
    /// <summary>
    /// Picks the tuning of gear <paramref name="gearId"/> (<see cref="Gear.WithTuning"/>: a preset brings its
    /// instrument). <paramref name="sameInstrument"/>: only the gear's own instrument's tunings (where the instrument
    /// is chosen next to it). <paramref name="picked"/> runs after a tuning was chosen.
    /// </summary>
    public static void Tuning(ShellContext shell, string gearId, bool sameInstrument, Action? picked = null)
    {
        var settings = shell.App.Settings;
        if (settings.Machine.FindGear(gearId) is not { } gear) return;
        var tunings = settings.Machine.Tunings.Where(t => !sameInstrument || t.Instrument == gear.Instrument).ToList();
        var current = settings.Machine.TuningOf(gear);
        PickItem[] items = [.. tunings.Select(t => new PickItem(t.Name,
            $"{(t.IsCustom ? shell.T("tuner.custom") : shell.Name(t.Instrument))} · {t.Describe(t.PrefersFlats, signs: true)}"))];
        shell.Screens.Push(new PickerScreen(shell, shell.T("tuner.tuning"), items, (i, _) =>
        {
            if (i < 0 || settings.Machine.FindGear(gearId) is not { } g) return;
            settings.Set(g.WithTuning(tunings[i]));
            picked?.Invoke();
        }, selected: Math.Max(0, tunings.FindIndex(t => t.Id == current.Id))));
    }
}
