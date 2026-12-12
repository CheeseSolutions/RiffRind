using RiffRind.AppCore;
using RiffRind.App.Screens;

namespace RiffRind.App.Panels;

/// <summary>Pickers more than one screen opens.</summary>
internal static class Pickers
{
    /// <summary>
    /// What a device dropdown offers: "Not set" (id ""), the devices that are <paramref name="present"/>, and the
    /// <paramref name="selected"/> one marked as missing when it isn't among them (unplugged: it stays chosen).
    /// </summary>
    public static (string[] Ids, string[] Names) Devices(ShellContext shell, IEnumerable<(string Id, string Name)> present, string selected)
    {
        List<string> ids = [""], names = [shell.T("settings.notset")];
        foreach (var (id, name) in present)
        {
            ids.Add(id);
            names.Add(name);
        }
        if (selected.Length > 0 && !ids.Contains(selected))
        {
            ids.Add(selected);
            names.Add(shell.T("settings.missing", ("name", selected)));
        }
        return ([.. ids], [.. names]);
    }

    /// <summary>The audio devices of a direction, as <see cref="Devices"/> takes them.</summary>
    public static IEnumerable<(string Id, string Name)> Audio(IReadOnlyList<RiffRind.Audio.Engine.DeviceInfo> devices, RiffRind.Audio.Engine.DeviceDirection direction) =>
        devices.Where(d => d.Direction == direction).Select(d => (d.Id, d.Description));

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
