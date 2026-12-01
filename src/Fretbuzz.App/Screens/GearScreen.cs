using Fretbuzz.App.Screens.Guitar;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Gear (docs/flows.md): the instruments set up on this computer. The list on the left (plugged in or not); on the
/// right the focused gear: its name, the input it is on, its gain, what it is, its tone outside songs, and what its
/// kind of instrument sets up (<see cref="InstrumentUi.GearSection"/>; a guitar: tuning, neck, calibration). Gears
/// for devices made for this appear by themselves; others are added here.
/// </summary>
internal sealed class GearScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly TextBuffer _name = new(48);
    private readonly string[] _instruments = shell.InstrumentNames;
    private int _selected;
    private uint _listId;
    private float _peak;

    // The focused gear as it shows.
    private Gear? _gearSeen;
    private IReadOnlyList<DeviceInfo>? _devicesSeen;
    private IReadOnlyList<Seat>? _seatsSeen;
    private int _toneVersion = -1;
    private string _focused = "\0", _toneLabel = "", _state = "";
    // The focused gear's own setup, drawn by its kind of instrument.
    private IGearSection? _section;
    private InstrumentKind? _sectionOf;
    private string[] _inputIds = [], _inputNames = [], _channels = [], _states = [];
    private bool _shares;

    private AppHost App => shell.App;
    private string T(string key) => shell.T(key);

    public void Draw(Gui ui, bool active)
    {
        var settings = App.Settings;
        var gears = settings.Machine.Gears;
        var seats = settings.Seats;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, gears.Count - 1));
        var gear = gears.Count > 0 ? gears[_selected] : null;
        if (!ReferenceEquals(gear, _gearSeen) || !ReferenceEquals(App.Engine.Devices, _devicesSeen) || !ReferenceEquals(seats, _seatsSeen)
            || _toneVersion != App.Tones.Library.Version) Describe(gear, gears, seats);

        var theme = ui.Theme;
        var content = ui.Page;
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
        if (gear.Audio.Device.Length > 0 && !ids.Contains(gear.Audio.Device))
        {
            ids.Add(gear.Audio.Device);
            names.Add($"{gear.Audio.Device} {T("settings.missing")}");
        }
        (_inputIds, _inputNames) = ([.. ids], [.. names]);
        _channels = App.Engine.FindDevice(gear.Audio.Device, DeviceDirection.Input)?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (_sectionOf != gear.Instrument.Kind) (_section, _sectionOf) = (InstrumentUi.GearSection(gear.Instrument.Kind, shell), gear.Instrument.Kind);
        _section!.Describe(gear);
        _toneLabel = $"{T("gear.tone")}: {(gear.Tone.Length == 0 ? $"{T("gear.tone.default")} ({settings.Machine.DefaultTone})" : App.Tones.ToneOf(gear))}##tone";
        _shares = Shares(gear);
    }

    private bool Shares(Gear gear) => gear.HasConnection && App.Settings.Machine.Gears.Any(g => g.Id != gear.Id && g.SharesInputWith(gear));

    /// <summary>Whether the gear plays: one of several on an input, or one that can't be unplugged to leave.</summary>
    private void DrawInUse(Gui ui, Gear gear)
    {
        var inUse = !gear.Standby;
        if (!ui.Toggle(T("gear.inuse"), ref inUse)) return;
        if (inUse) App.Settings.Use(gear); else App.Settings.SetAside(gear);
    }

    private string State(Gear gear, IReadOnlyList<Seat> seats, IReadOnlyList<DeviceInfo> devices)
    {
        if (SeatOf(seats, gear) is { } seat) return $"{T("gear.state.in")} · {seat.Profile.Name}";
        if (!gear.HasConnection) return T("gear.state.noinput");
        if (gear.Standby) return T(Shares(gear) ? "gear.state.standby" : "gear.state.aside");
        var there = gear.ReportsNotes ? App.Notes.Devices.Any(d => d.Id == gear.Keys.Device) : devices.Any(d => d.Direction == DeviceDirection.Input && d.Id == gear.Audio.Device);
        return T(there ? "gear.state.waiting" : "gear.state.out");
    }

    private void DrawGear(Gui ui, Gear gear, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var seat = SeatOf(seats, gear);
        if (ui.TextField(T("gear.name"), _name) && _name.ToString().Trim() is { Length: > 0 } name) settings.Set(gear with { Name = name });

        if (Instruments.Of(gear).ListenedTo) DrawAudioInput(ui, gear, seat);
        else DrawInUse(ui, gear); // it can't be unplugged to leave

        var instrument = gear.Instrument.Index;
        if (ui.Choice(T("gear.instrument"), ref instrument, _instruments))
            settings.Set(gear.WithInstrument(Instrument.All[instrument]));
        if (ui.Button(_toneLabel)) OpenTones(gear);
        _section?.Draw(ui, gear, seat);

        ui.Space(8);
        if (ui.Button(T("gear.delete")))
        {
            settings.RemoveGear(gear.Id);
            ui.Focus = _listId;
        }
    }

    /// <summary>The audio input an instrument that is listened to is plugged into: device, channel, level and gain.</summary>
    private void DrawAudioInput(Gui ui, Gear gear, Seat? seat)
    {
        var settings = App.Settings;
        var device = Math.Max(0, Array.IndexOf(_inputIds, gear.Audio.Device));
        if (ui.Choice(T("settings.input"), ref device, _inputNames)) settings.Set(gear.OnInput(_inputIds[device], 0));
        if (_channels.Length > 1)
        {
            var channel = Math.Clamp(gear.Audio.Channel, 0, _channels.Length - 1);
            if (ui.Choice(T("settings.channel"), ref channel, _channels)) settings.Set(gear.OnInput(gear.Audio.Device, channel));
        }
        if (_shares) DrawInUse(ui, gear);
        if (seat is not null)
        {
            // The level as the engine sees it, -60 to 0 dBFS.
            ref readonly var status = ref App.Engine.Status;
            _peak = Math.Max(App.Engine.IsRunning && seat.Input < status.InputCount ? status.Inputs[seat.Input].Peak : 0, _peak * 0.92f);
            ui.Meter(T("settings.level"), Gui.MeterOf(_peak), warn: 0.8f, bad: 0.97f);
        }
        var gain = gear.Audio.GainDb;
        if (ui.Slider(T("settings.gain"), ref gain, -24, 36, 0.5f, "0.0", " dB")) settings.Set(gear.WithGain(gain));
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
