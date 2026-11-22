using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Gear (docs/flows.md): the instruments set up on this computer. The list on the left (plugged in or not); on the
/// right the focused gear: its name, the input it is on, its gain, what it is and how it is tuned, its tone outside
/// songs, its calibration for note detection. Gears for devices made for this appear by themselves; others are added here.
/// </summary>
internal sealed class GearScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly string[] Instruments = ["Guitar", "Bass"];

    private readonly TextBuffer _name = new(48);
    private int _selected;
    private uint _listId;
    private float _peak;

    // The focused gear as it shows.
    private Gear? _gearSeen;
    private IReadOnlyList<DeviceInfo>? _devicesSeen;
    private IReadOnlyList<Seat>? _seatsSeen;
    private int _toneVersion = -1;
    private string _focused = "\0", _tuningLabel = "", _toneLabel = "", _calibration = "", _state = "";
    private string[] _inputIds = [], _inputNames = [], _channels = [], _states = [];
    private bool _shares;

    private AppHost App => shell.App;
    private string T(string key) => shell.T(key);

    public void Draw(Ui.Ui ui, bool active)
    {
        var settings = App.Settings;
        var gears = settings.Machine.Gears;
        var seats = settings.Seats;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, gears.Count - 1));
        var gear = gears.Count > 0 ? gears[_selected] : null;
        if (!ReferenceEquals(gear, _gearSeen) || !ReferenceEquals(App.Engine.Devices, _devicesSeen) || !ReferenceEquals(seats, _seatsSeen)
            || _toneVersion != App.Tones.Library.Version) Describe(gear, gears, seats);

        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.36f, 320, 460));
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(T("gear.title"), TextStyle.Title);
        ui.Label(T("gear.help"), TextStyle.Small, dim: true);
        _listId = ui.Id("gears");
        var activated = -1;
        var below = theme.RowHeight + theme.Gap;
        if (gears.Count == 0)
        {
            ui.Label(T("gear.none"), dim: true);
            ui.Space(Math.Max(0, ui.Remaining - below));
            ui.FocusByDefault();
        }
        else
        {
            ui.FocusByDefault();
            var range = ui.BeginList("gears", gears.Count, ref _selected, Math.Max(theme.RowHeight * 2, ui.Remaining - below));
            for (var i = range.First; i < range.End; i++)
            {
                if (ui.ListRow(i, out var row)) activated = i;
                ui.TextIn(new RectF(row.X, row.Y, row.W * 0.5f, row.H), gears[i].Name, theme.Text);
                if (i < _states.Length) ui.TextIn(new RectF(row.X + row.W * 0.5f, row.Y, row.W * 0.5f, row.H), _states[i], theme.TextDim, TextStyle.Small, Align.Right);
            }
            ui.EndList();
        }
        if (ui.Button(T("gear.add")))
        {
            settings.AddGear("", 0);
            _selected = settings.Machine.Gears.Count - 1;
        }
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext();

        ui.BeginPanel(new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        if (gear is not null)
        {
            ui.Label(gear.Name, TextStyle.Heading);
            ui.Label(_state, TextStyle.Small, dim: true);
            ui.BeginScroll("gear", ui.Remaining);
            DrawGear(ui, gear, seats);
            ui.EndScroll();
        }
        var inPanel = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inPanel && gears.Count > 0) ui.Focus = _listId;
        else shell.Screens.Pop();
    }

    private static Seat? SeatOf(IReadOnlyList<Seat> seats, Gear gear)
    {
        foreach (var seat in seats) if (seat.Gear.Id == gear.Id) return seat;
        return null;
    }

    private void Describe(Gear? gear, IReadOnlyList<Gear> gears, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var devices = App.Engine.Devices;
        _gearSeen = gear;
        _devicesSeen = devices;
        _seatsSeen = seats;
        _toneVersion = App.Tones.Library.Version;
        _states = [.. gears.Select(g => State(g, seats, devices))];
        if (gear is null) return;
        if (gear.Id != _focused)
        {
            _focused = gear.Id;
            _name.Set(gear.Name);
            _peak = 0;
        }
        _state = State(gear, seats, devices);
        List<string> ids = [""], names = [T("settings.notset")];
        foreach (var d in devices)
        {
            if (d.Direction != DeviceDirection.Input) continue;
            ids.Add(d.Id);
            names.Add(d.Description);
        }
        if (gear.Device.Length > 0 && !ids.Contains(gear.Device))
        {
            ids.Add(gear.Device);
            names.Add($"{gear.Device} {T("settings.missing")}");
        }
        (_inputIds, _inputNames) = ([.. ids], [.. names]);
        _channels = App.Engine.FindDevice(gear.Device, DeviceDirection.Input)?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var tuning = settings.Machine.TuningOf(gear);
        _tuningLabel = $"{T("tuner.tuning")}: {tuning.Name} ({tuning.Describe(tuning.PrefersFlats, signs: true)})##tuning";
        _toneLabel = $"{T("gear.tone")}: {(gear.Tone.Length == 0 ? $"{T("gear.tone.default")} ({settings.Machine.DefaultTone})" : App.Tones.ToneOf(gear))}##tone";
        _calibration = gear.Calibration is { } c
            ? $"{c.Measured:yyyy-MM-dd} · {c.TuningOffsetCents:+0;-0} cents · {T("setup.guitar.noise")} {20 * Math.Log10(Math.Max(1e-9, c.NoiseRms)):0} dBFS · {c.Plucks.Count} {T("settings.guitars.plucks")}"
            : T("gear.calibration.none");
        _shares = gear.Device.Length > 0 && gears.Any(g => g.Id != gear.Id && g.Device == gear.Device && g.Channel == gear.Channel);
    }

    private string State(Gear gear, IReadOnlyList<Seat> seats, IReadOnlyList<DeviceInfo> devices)
    {
        if (SeatOf(seats, gear) is { } seat) return $"{T("gear.state.in")} · {seat.Profile.Name}";
        if (gear.Device.Length == 0) return T("gear.state.noinput");
        if (gear.Standby) return T("gear.state.standby");
        return T(devices.Any(d => d.Direction == DeviceDirection.Input && d.Id == gear.Device) ? "gear.state.waiting" : "gear.state.out");
    }

    private void DrawGear(Ui.Ui ui, Gear gear, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var seat = SeatOf(seats, gear);
        if (ui.TextField(T("gear.name"), _name) && _name.ToString().Trim() is { Length: > 0 } name) settings.Set(gear with { Name = name });

        var device = Math.Max(0, Array.IndexOf(_inputIds, gear.Device));
        if (ui.Choice(T("settings.input"), ref device, _inputNames)) settings.Set(gear with { Device = _inputIds[device], Channel = 0 });
        if (_channels.Length > 1)
        {
            var channel = Math.Clamp(gear.Channel, 0, _channels.Length - 1);
            if (ui.Choice(T("settings.channel"), ref channel, _channels)) settings.Set(gear with { Channel = channel });
        }
        if (_shares)
        {
            var inUse = !gear.Standby;
            if (ui.Toggle(T("gear.inuse"), ref inUse))
            {
                if (inUse) settings.Use(gear); else settings.Set(gear with { Standby = true });
            }
        }
        if (seat is not null)
        {
            // The level as the engine sees it, -60 to 0 dBFS.
            ref readonly var status = ref App.Engine.Status;
            _peak = Math.Max(App.Engine.IsRunning && seat.Index < status.InputCount ? status.Inputs[seat.Index].Peak : 0, _peak * 0.92f);
            ui.Meter(T("settings.level"), _peak <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_peak) + 60) / 60, 0, 1), warn: 0.8f, bad: 0.97f);
        }
        var gain = gear.GainDb;
        if (ui.Slider(T("settings.gain"), ref gain, -24, 36, 0.5f, "0.0", " dB")) settings.Set(gear with { GainDb = gain });

        var instrument = (int)gear.Instrument;
        if (ui.Choice(T("gear.instrument"), ref instrument, Instruments))
            settings.Set(gear with { Instrument = (Instrument)instrument, TuningId = Gear.StandardTuning((Instrument)instrument).Id, Tuned = null });
        if (ui.Button(_tuningLabel)) OpenTunings(gear);
        if (ui.Button(_toneLabel)) OpenTones(gear);

        ui.Space(8);
        ui.Label(T("gear.calibration"), TextStyle.Heading);
        ui.Label(_calibration, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(seat is null);
        if (ui.Button(T("settings.guitars.calibrate")) && seat is not null) shell.Screens.Push(new SetupScreen(shell, SetupScreen.Step.Guitar, seat.Index));
        ui.EndDisabled();
        ui.BeginDisabled(gear.Calibration is null);
        if (ui.Button(T("gear.calibration.forget"))) settings.Set(gear with { Calibration = null });
        ui.EndDisabled();
        ui.EndRow();

        ui.Space(8);
        if (ui.Button(T("gear.delete")))
        {
            settings.RemoveGear(gear.Id);
            ui.Focus = _listId;
        }
    }

    private void OpenTunings(Gear gear)
    {
        var settings = App.Settings;
        var tunings = settings.Machine.Tunings.Where(t => t.Instrument == gear.Instrument).ToList();
        var current = settings.Machine.TuningOf(gear);
        PickItem[] items = [.. tunings.Select(t => new PickItem(t.Name, $"{(t.IsCustom ? T("tuner.custom") : t.Instrument.ToString())} · {t.Describe(t.PrefersFlats, signs: true)}"))];
        var id = gear.Id;
        shell.Screens.Push(new PickerScreen(shell, T("tuner.tuning"), items, (i, _) =>
        {
            if (i >= 0 && settings.Machine.FindGear(id) is { } g) settings.Set(g with { TuningId = tunings[i].Id });
        }, selected: Math.Max(0, tunings.FindIndex(t => t.Id == current.Id))));
    }

    private void OpenTones(Gear gear)
    {
        var settings = App.Settings;
        var tones = App.Tones.Library.All;
        PickItem[] items = [new($"{T("gear.tone.default")} ({settings.Machine.DefaultTone})"), .. tones.Select(t => new PickItem(t.Name))];
        var id = gear.Id;
        var selected = gear.Tone.Length == 0 ? 0 : 1 + Math.Max(0, tones.ToList().FindIndex(t => string.Equals(t.Name, gear.Tone, StringComparison.OrdinalIgnoreCase)));
        shell.Screens.Push(new PickerScreen(shell, T("gear.tone"), items, (i, _) =>
        {
            if (i >= 0 && settings.Machine.FindGear(id) is { } g) settings.Set(g with { Tone = i == 0 ? "" : tones[i - 1].Name });
        }, selected: selected));
    }
}
