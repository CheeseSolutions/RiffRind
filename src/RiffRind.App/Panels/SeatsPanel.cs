using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Panels;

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
    private readonly string[] _seatNames = [.. Enumerable.Range(1, EngineAbi.MaxInputs).Select(n => shell.T("seats.seat", ("n", n)))];
    /// <summary>A seat's first line (which seat, the way out of it) and its button (units).</summary>
    private const float HeadHeight = 36, RemoveWidth = 76;
    // Per player: the instruments to choose from (null first: none) and their names.
    private readonly Gear?[][] _gears = new Gear?[EngineAbi.MaxInputs][];
    private readonly string[][] _gearNames = new string[EngineAbi.MaxInputs][];
    private readonly int[] _gear = new int[EngineAbi.MaxInputs], _tone = new int[EngineAbi.MaxInputs];

    public void Draw(Gui ui, RectF area)
    {
        var app = shell.App;
        var settings = app.Settings;
        var seats = settings.Roster.Seats;
        var players = settings.Roster.Players;
        var theme = ui.Theme;
        var profiles = settings.Profiles;
        var library = app.Tones.Library;
        if (!ReferenceEquals(profiles, _profilesSeen) || profiles.Count != _profileCount || !ReferenceEquals(seats, _seatsSeen)
            || !ReferenceEquals(settings.Machine, _machineSeen) || library.Version != _toneVersion || !ReferenceEquals(players, _playersSeen)
            || settings.Roster.DevicesVersion != _devicesVersion)
        {
            Describe(settings, seats, players, profiles, library);
        }

        ui.BeginPanel(area);
        ui.Label(shell.T("seats.title"), TextStyle.Heading);
        if (players.Count == 0)
        {
            ui.Label(shell.T("seats.nobody"), TextStyle.Small, dim: true);
            if (!app.Engine.IsRunning && settings.Machine.IsConfigured) ui.Label(shell.T("seats.none.audio"), TextStyle.Small, dim: true);
        }
        ref readonly var status = ref app.Engine.Status;
        var frozen = settings.Roster.SeatsFrozen;
        for (var k = 0; k < players.Count; k++)
        {
            var player = players[k];
            var seat = k < seats.Count ? seats[k] : null;
            ui.PushId(k);
            ui.Space(4);
            // A card each, under the player's colour, as the views and the tuner show it: which seat and the way
            // out of it on one line, then the choices as rows.
            ui.BeginCard("seat", theme.SeatColor(k), flat: true);
            var head = ui.Reserve(HeadHeight);
            ui.TextIn(head.Inset(theme.Padding, 0), _seatNames[k], theme.SeatColor(k), TextStyle.Heading);
            ui.BeginDisabled(frozen || players.Count < 2);
            if (ui.Button(new RectF(head.Right - RemoveWidth - 8, head.CenterY - 13, RemoveWidth, 26), shell.T("seats.remove"), TextStyle.Small)) settings.Roster.RemovePlayer(player.Id);
            ui.EndDisabled();

            ui.BeginDisabled(frozen);
            var profile = 0;
            for (var i = 0; i < profiles.Count; i++) if (profiles[i].Id == player.Id) profile = i;
            if (ui.Dropdown(shell.T("seats.profile"), ref profile, _profileNames))
            {
                settings.Roster.SetProfile(k, profiles[profile].Id);
            }
            var gear = _gear[k];
            if (ui.Dropdown(shell.T("seats.gear"), ref gear, _gearNames[k])) settings.Roster.SetGear(player.Id, _gears[k][gear]?.Id);
            ui.EndDisabled();

            if (seat is not null)
            {
                var tone = _tone[k];
                if (ui.Dropdown(shell.T("seats.tone"), ref tone, _toneNames))
                    settings.Set(seat.Gear with { Tone = tone == 0 ? "" : library.All[tone - 1].Name });

                // The level as the engine sees it, -60 to 0 dBFS.
                var connected = app.Engine.IsRunning && seat.Index < status.InputCount;
                ui.LevelMeter(shell.T("seats.level"), ref _peaks[k], connected ? status.Inputs[seat.Index].Peak : 0);
            }
            else
            {
                ui.TextIn(ui.Reserve(theme.RowHeight * 0.8f).Inset(theme.Padding, 0), shell.T(_gears[k].Length > 1 ? "seats.guest.how" : "seats.guest.nogear"), theme.TextDim, TextStyle.Small);
            }

            ui.Space(6);
            ui.EndCard();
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
        var free = settings.Profiles.Where(p => settings.Roster.Players.All(x => x.Id != p.Id)).ToList();
        void Join(Profile profile) => settings.Roster.AddPlayer(profile.Id);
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
        _devicesVersion = settings.Roster.DevicesVersion;
        _profileNames = [.. profiles.Select(p => p.Name)];
        var tones = library.All;
        _toneNames = [shell.DefaultToneChoice, .. tones.Select(t => t.Name)];
        // Every instrument that is there, for every player; one that someone plays says who (choosing it swaps).
        var there = settings.Machine.Gears.Where(settings.Roster.Available).ToList();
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
