using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The first screen, the hub (docs/flows.md): Play, Studio, Tuner, Profiles, Gear,
/// Settings, Quit on the left; on the right who sits where (<see cref="SeatsPanel"/>).
/// </summary>
internal sealed class MainMenuScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select")];

    private readonly SeatsPanel _seats = new(shell);
    private string _status = "";
    private (EngineState, bool, int, int, string?) _statusOf = ((EngineState)(-1), false, 0, 0, null);

    public void Draw(Ui.Ui ui, bool active)
    {
        var content = ui.Content.Inset(24, 20);
        var left = Math.Min(520, content.W * 0.5f);
        ui.BeginPanel(new RectF(content.X + Math.Max(0, content.W * 0.06f), content.Y + content.H * 0.06f, left, content.H * 0.94f));
        ui.Label("Fretbuzz", TextStyle.Title);
        DrawStatus(ui);
        ui.Space(20);
        ui.FocusByDefault();
        if (ui.Button(shell.T("menu.play"), primary: true)) shell.Screens.Push(new SongsScreen(shell));
        if (ui.Button(shell.T("menu.studio"))) shell.Screens.Push(new StudioScreen(shell));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.Button(shell.T("menu.profiles"))) shell.Screens.Push(new ProfilesScreen(shell));
        if (ui.Button(shell.T("menu.gear"))) shell.Screens.Push(new GearScreen(shell));
        if (ui.Button(shell.T("menu.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.Button(shell.T("menu.quit"))) shell.Quit = true;
        ui.EndPanel();

        var x = content.X + Math.Max(0, content.W * 0.06f) + left + 32;
        _seats.Draw(ui, new RectF(x, content.Y + content.H * 0.06f, Math.Min(420, content.Right - x), content.H * 0.94f));
        ui.HintBar(Hints);
        if (active) ui.Back(); // nowhere to go back to
    }

    private void DrawStatus(Ui.Ui ui)
    {
        var engine = shell.App.Engine;
        ref readonly var s = ref engine.Status;
        var now = (s.State, engine.Started, (int)s.SampleRate, s.Frames, engine.Error);
        if (now != _statusOf)
        {
            _statusOf = now;
            _status = engine.IsRunning ? $"{shell.T("menu.audio.on")} · {s.SampleRate / 1000:0.#} kHz · {s.Frames} frames"
                : engine.Error is { } error ? $"{shell.T("menu.audio.failed")}: {error}"
                : shell.T("menu.audio.off");
        }
        var rect = ui.Reserve(ui.Theme.SmallSize * 1.6f);
        ui.TextIn(rect, _status, engine.IsRunning ? ui.Theme.Good : engine.Error is not null ? ui.Theme.Bad : ui.Theme.Warn, TextStyle.Small);
    }
}

/// <summary>
/// Who plays (docs/flows.md), from the player's side: per seat who they are (the profile), what they play (the gear
/// on that input), the tone it plays and how loud it is being played right now. Each choice is a dropdown. Changing
/// the profile to one that sits elsewhere swaps the two; choosing another instrument puts the current one on standby.
/// Strum to see which seat is yours. Under the seats the guests (players added by hand without an input: they get a
/// part and a view; an instrument plugged in goes to them) and "Add player".
/// </summary>
internal sealed class SeatsPanel(ShellContext shell)
{
    private readonly float[] _peaks = new float[EngineAbi.MaxInputs];
    private IReadOnlyList<Profile>? _profilesSeen;
    private int _profileCount = -1;
    private MachineSettings? _machineSeen;
    private IReadOnlyList<Seat>? _seatsSeen;
    private int _toneVersion = -1;
    private string[] _profileNames = [];
    private string[] _toneNames = [];
    private readonly Gear[][] _gears = new Gear[EngineAbi.MaxInputs][];
    private readonly string[][] _gearNames = new string[EngineAbi.MaxInputs][];
    private readonly int[] _tone = new int[EngineAbi.MaxInputs];
    private IReadOnlyList<Profile>? _guestsSeen;
    private static readonly string[] NoGear = ["-"];

    public void Draw(Ui.Ui ui, RectF area)
    {
        var app = shell.App;
        var settings = app.Settings;
        var seats = settings.Seats;
        var theme = ui.Theme;
        var profiles = settings.Profiles;
        var library = app.Tones.Library;
        if (!ReferenceEquals(profiles, _profilesSeen) || profiles.Count != _profileCount || !ReferenceEquals(seats, _seatsSeen)
            || !ReferenceEquals(settings.Machine, _machineSeen) || library.Version != _toneVersion || !ReferenceEquals(settings.Guests, _guestsSeen))
            Describe(settings, seats, profiles, library);

        ui.BeginPanel(area);
        ui.Label(shell.T("seats.title"), TextStyle.Heading);
        var guests = settings.Guests;
        if (seats.Count == 0 && guests.Count == 0)
        {
            ui.Label(shell.T(app.Engine.IsRunning || !settings.Machine.IsConfigured ? "seats.none" : "seats.none.audio"), TextStyle.Small, dim: true);
            ui.Label(shell.T("seats.none.how"), TextStyle.Small, dim: true);
        }
        ref readonly var status = ref app.Engine.Status;
        foreach (var seat in seats)
        {
            var k = seat.Index;
            ui.PushId(k);
            ui.Space(10);
            // The seat's colour, as the views and the tuner show it.
            var rule = ui.Reserve(4);
            ui.Draw.Rect(ui.Px(rule with { W = Math.Min(rule.W, 64) }), theme.Strings.Color(k, EngineAbi.MaxInputs), 2 * ui.Unit);

            var profile = 0;
            for (var i = 0; i < profiles.Count; i++) if (profiles[i].Id == seat.Profile.Id) profile = i;
            if (ui.Dropdown(shell.T("seats.profile"), ref profile, _profileNames)) settings.Assign(k, profiles[profile].Id);

            var gears = _gears[k];
            var gear = Math.Max(0, Array.FindIndex(gears, g => g.Id == seat.Gear.Id));
            ui.BeginDisabled(gears.Length < 2);
            if (ui.Dropdown(shell.T("seats.gear"), ref gear, _gearNames[k])) settings.Use(gears[gear]);
            ui.EndDisabled();

            var tone = _tone[k];
            if (ui.Dropdown(shell.T("seats.tone"), ref tone, _toneNames))
                settings.Set(seat.Gear with { Tone = tone == 0 ? "" : library.All[tone - 1].Name });

            // The level as the engine sees it, -60 to 0 dBFS.
            var connected = app.Engine.IsRunning && k < status.InputCount;
            _peaks[k] = Math.Max(connected ? status.Inputs[k].Peak : 0, _peaks[k] * 0.9f);
            var level = _peaks[k] <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_peaks[k]) + 60) / 60, 0, 1);
            ui.Meter(shell.T("seats.level"), level, warn: 0.8f, bad: 0.97f);
            ui.PopId();
        }
        for (var i = 0; i < guests.Count; i++)
        {
            var k = seats.Count + i;
            var guest = guests[i];
            ui.PushId(k);
            ui.Space(10);
            var rule = ui.Reserve(4);
            ui.Draw.Rect(ui.Px(rule with { W = Math.Min(rule.W, 64) }), theme.Strings.Color(k, EngineAbi.MaxInputs), 2 * ui.Unit);
            var profile = 0;
            for (var p = 0; p < profiles.Count; p++) if (profiles[p].Id == guest.Id) profile = p;
            if (ui.Dropdown(shell.T("seats.profile"), ref profile, _profileNames)) settings.SetGuest(guest.Id, profiles[profile].Id);
            var none = 0;
            ui.BeginDisabled(true);
            ui.Dropdown(shell.T("seats.gear"), ref none, NoGear);
            ui.EndDisabled();
            ui.Label(shell.T("seats.guest.how"), TextStyle.Small, dim: true);
            if (ui.Button(shell.T("seats.guest.remove"))) settings.RemoveGuest(guest.Id);
            ui.PopId();
        }
        ui.Space(10);
        ui.BeginDisabled(!settings.CanAddPlayer || settings.SeatsFrozen);
        if (ui.Button(shell.T("seats.add"))) AddPlayer(settings);
        ui.EndDisabled();
        ui.EndPanel();
    }

    /// <summary>The profiles not playing yet, to pick one that joins.</summary>
    private void AddPlayer(SettingsStore settings)
    {
        var free = settings.Profiles.Where(p => settings.Players.All(x => x.Id != p.Id)).ToList();
        if (free.Count == 0) return;
        shell.Screens.Push(new PickerScreen(shell, shell.T("seats.add"), [.. free.Select(p => new PickItem(p.Name))],
            (i, _) => { if (i >= 0 && i < free.Count) settings.AddGuest(free[i].Id); }));
    }

    private void Describe(SettingsStore settings, IReadOnlyList<Seat> seats, IReadOnlyList<Profile> profiles, ToneLibrary library)
    {
        _profilesSeen = profiles;
        _guestsSeen = settings.Guests;
        _profileCount = profiles.Count;
        _seatsSeen = seats;
        _machineSeen = settings.Machine;
        _toneVersion = library.Version;
        _profileNames = [.. profiles.Select(p => p.Name)];
        var tones = library.All;
        _toneNames = [$"{shell.T("gear.tone.default")} ({settings.Machine.DefaultTone})", .. tones.Select(t => t.Name)];
        foreach (var seat in seats)
        {
            var k = seat.Index;
            // The gears plugged into the same input: the one in use and those on standby.
            _gears[k] = [.. settings.Machine.Gears.Where(g => g.Device == seat.Gear.Device && g.Channel == seat.Gear.Channel)];
            if (_gears[k].Length == 0) _gears[k] = [seat.Gear];
            _gearNames[k] = [.. _gears[k].Select(g => g.Name)];
            var t = seat.Gear.Tone;
            _tone[k] = t.Length == 0 ? 0 : 1 + Math.Max(0, tones.ToList().FindIndex(x => string.Equals(x.Name, t, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
