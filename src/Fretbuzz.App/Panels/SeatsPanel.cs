using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels;

/// <summary>
/// Who plays (docs/flows.md): the players of the session, added and removed here by hand. Each says who they are
/// (the profile), what they play (any instrument that is there, or none: they watch along), and with an instrument
/// the tone it plays and how loud it is being played right now. Each choice is a dropdown. Choosing a profile or an
/// instrument that another player has swaps the two. Strum to see which one is yours.
/// </summary>
internal sealed class SeatsPanel(ShellContext shell)
{
    private readonly float[] _peaks = new float[EngineAbi.MaxInputs];
    private IReadOnlyList<Profile>? _profilesSeen, _playersSeen;
    private int _profileCount = -1, _toneVersion = -1, _devicesVersion = -1;
    private MachineSettings? _machineSeen;
    private IReadOnlyList<Seat>? _seatsSeen;
    private string[] _profileNames = [];
    private string[] _toneNames = [];
    // Per player: the instruments to choose from (null first: none) and their names.
    private readonly Gear?[][] _gears = new Gear?[EngineAbi.MaxInputs][];
    private readonly string[][] _gearNames = new string[EngineAbi.MaxInputs][];
    private readonly int[] _gear = new int[EngineAbi.MaxInputs], _tone = new int[EngineAbi.MaxInputs];

    public void Draw(Gui ui, RectF area)
    {
        var app = shell.App;
        var settings = app.Settings;
        var seats = settings.Seats;
        var players = settings.Players;
        var theme = ui.Theme;
        var profiles = settings.Profiles;
        var library = app.Tones.Library;
        if (!ReferenceEquals(profiles, _profilesSeen) || profiles.Count != _profileCount || !ReferenceEquals(seats, _seatsSeen)
            || !ReferenceEquals(settings.Machine, _machineSeen) || library.Version != _toneVersion || !ReferenceEquals(players, _playersSeen)
            || settings.DevicesVersion != _devicesVersion)
            Describe(settings, seats, players, profiles, library);

        ui.BeginPanel(area);
        ui.Label(shell.T("seats.title"), TextStyle.Heading);
        if (players.Count == 0)
        {
            ui.Label(shell.T("seats.nobody"), TextStyle.Small, dim: true);
            if (!app.Engine.IsRunning && settings.Machine.IsConfigured) ui.Label(shell.T("seats.none.audio"), TextStyle.Small, dim: true);
        }
        ref readonly var status = ref app.Engine.Status;
        var frozen = settings.SeatsFrozen;
        for (var k = 0; k < players.Count; k++)
        {
            var player = players[k];
            var seat = k < seats.Count ? seats[k] : null;
            ui.PushId(k);
            ui.Space(10);
            // The player's colour, as the views and the tuner show it.
            var rule = ui.Reserve(4);
            ui.Draw.Rect(ui.Px(rule with { W = Math.Min(rule.W, 64) }), theme.SeatColor(k), 2 * ui.Unit);

            ui.BeginDisabled(frozen);
            var profile = 0;
            for (var i = 0; i < profiles.Count; i++) if (profiles[i].Id == player.Id) profile = i;
            if (ui.Dropdown(shell.T("seats.profile"), ref profile, _profileNames))
            {
                if (seat is not null) settings.Assign(k, profiles[profile].Id); else settings.SetGuest(player.Id, profiles[profile].Id);
            }
            var gear = _gear[k];
            if (ui.Dropdown(shell.T("seats.gear"), ref gear, _gearNames[k])) settings.SetGear(player.Id, _gears[k][gear]?.Id);
            ui.EndDisabled();

            if (seat is not null)
            {
                var tone = _tone[k];
                if (ui.Dropdown(shell.T("seats.tone"), ref tone, _toneNames))
                    settings.Set(seat.Gear with { Tone = tone == 0 ? "" : library.All[tone - 1].Name });

                // The level as the engine sees it, -60 to 0 dBFS.
                var connected = app.Engine.IsRunning && seat.Input < status.InputCount;
                _peaks[k] = Math.Max(connected ? status.Inputs[seat.Input].Peak : 0, _peaks[k] * 0.9f);
                ui.Meter(shell.T("seats.level"), Gui.MeterOf(_peaks[k]), warn: 0.8f, bad: 0.97f);
            }
            else ui.Label(shell.T(_gears[k].Length > 1 ? "seats.guest.how" : "seats.guest.nogear"), TextStyle.Small, dim: true);
            ui.BeginDisabled(frozen || players.Count < 2);
            if (ui.Button(shell.T("seats.remove"))) settings.RemovePlayer(player.Id);
            ui.EndDisabled();
            ui.PopId();
        }
        ui.Space(10);
        ui.BeginDisabled(players.Count >= EngineAbi.MaxInputs || frozen);
        if (ui.Button(shell.T("seats.add"))) AddPlayer(settings);
        ui.EndDisabled();
        ui.EndPanel();
    }

    /// <summary>The profiles not playing yet and a new one, to pick who joins.</summary>
    private void AddPlayer(SettingsStore settings)
    {
        var free = settings.Profiles.Where(p => settings.Players.All(x => x.Id != p.Id)).ToList();
        void Join(Profile profile) => settings.AddPlayer(profile.Id);
        if (free.Count == 0) { Join(settings.AddProfile()); return; }
        shell.Screens.Push(new PickerScreen(shell, shell.T("seats.add"), [.. free.Select(p => new PickItem(p.Name)), new PickItem(shell.T("seats.add.new"))],
            (i, _) => { if (i >= 0 && i < free.Count) Join(free[i]); else if (i == free.Count) Join(settings.AddProfile()); }));
    }

    private void Describe(SettingsStore settings, IReadOnlyList<Seat> seats, IReadOnlyList<Profile> players, IReadOnlyList<Profile> profiles, ToneLibrary library)
    {
        _profilesSeen = profiles;
        _playersSeen = players;
        _profileCount = profiles.Count;
        _seatsSeen = seats;
        _machineSeen = settings.Machine;
        _toneVersion = library.Version;
        _devicesVersion = settings.DevicesVersion;
        _profileNames = [.. profiles.Select(p => p.Name)];
        var tones = library.All;
        _toneNames = [$"{shell.T("gear.tone.default")} ({settings.Machine.DefaultTone})", .. tones.Select(t => t.Name)];
        // Every instrument that is there, for every player; one that someone plays says who (choosing it swaps).
        var there = settings.Machine.Gears.Where(settings.Available).ToList();
        for (var k = 0; k < players.Count && k < _gears.Length; k++)
        {
            var own = k < seats.Count ? seats[k].Gear : null;
            _gears[k] = [null, .. there];
            _gearNames[k] = [shell.T("seats.gear.none"), .. there.Select(g =>
                seats.FirstOrDefault(s => s.Gear.Id == g.Id) is { } taken && taken.Gear.Id != own?.Id ? $"{g.Name} ({taken.Profile.Name})" : g.Name)];
            _gear[k] = own is null ? 0 : Math.Max(0, Array.FindIndex(_gears[k], g => g?.Id == own.Id));
            var t = own?.Tone ?? "";
            _tone[k] = t.Length == 0 ? 0 : 1 + Math.Max(0, tones.ToList().FindIndex(x => string.Equals(x.Name, t, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
