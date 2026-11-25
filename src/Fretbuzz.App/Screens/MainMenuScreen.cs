using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The first screen, the hub (docs/flows.md): Play (and the last song next to it), Studio, Tuner, Profiles, Gear,
/// Settings, Quit on the left; on the right who sits where (<see cref="SeatsPanel"/>).
/// </summary>
internal sealed class MainMenuScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select")];

    private readonly SeatsPanel _seats = new(shell);
    private int _songsVersion = -1;
    private string _lastKey = "\0";
    private LibraryEntry? _last;
    private string _continue = "";
    private string _status = "";
    private (EngineState, bool, int, int, string?) _statusOf = ((EngineState)(-1), false, 0, 0, null);

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = shell.App;
        var key = app.Settings.Machine.LastSong;
        if (_songsVersion != shell.SongsVersion || key != _lastKey)
        {
            _songsVersion = shell.SongsVersion;
            _lastKey = key;
            _last = shell.LastSong;
            _continue = _last is null ? "" : $"{shell.T("menu.continue")}: {_last.Title}##continue";
        }

        var content = ui.Content.Inset(24, 20);
        var left = Math.Min(520, content.W * 0.5f);
        ui.BeginPanel(new RectF(content.X + Math.Max(0, content.W * 0.06f), content.Y + content.H * 0.06f, left, content.H * 0.94f));
        ui.Label("Fretbuzz", TextStyle.Title);
        DrawStatus(ui);
        ui.Space(20);
        ui.FocusByDefault();
        if (_last is not null)
        {
            // The last song next to Play: one press and it starts.
            ui.BeginRow([MathF.Round(left * 0.36f), 0]);
            if (ui.Button(shell.T("menu.play"), primary: true)) shell.Screens.Push(new SongsScreen(shell));
            ui.BeginDisabled(shell.Opening);
            if (ui.Button(_continue)) shell.Open(_last);
            ui.EndDisabled();
            ui.EndRow();
        }
        else if (ui.Button(shell.T("menu.play"), primary: true)) shell.Screens.Push(new SongsScreen(shell));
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
/// Who sits where (docs/flows.md): per seat the gear, how loud it is being played right now and the profile playing
/// it. Changing the profile to one that sits elsewhere swaps the two. Strum to see which seat is yours.
/// </summary>
internal sealed class SeatsPanel(ShellContext shell)
{
    private readonly float[] _peaks = new float[EngineAbi.MaxInputs];
    private IReadOnlyList<Profile>? _profilesSeen;
    private int _profileCount = -1;
    private string[] _names = [];
    private IReadOnlyList<Seat>? _seatsSeen;
    private readonly string[] _titles = new string[EngineAbi.MaxInputs];

    public void Draw(Ui.Ui ui, RectF area)
    {
        var app = shell.App;
        var settings = app.Settings;
        var seats = settings.Seats;
        var theme = ui.Theme;
        var profiles = settings.Profiles;
        if (!ReferenceEquals(profiles, _profilesSeen) || profiles.Count != _profileCount || !ReferenceEquals(seats, _seatsSeen))
        {
            _profilesSeen = profiles;
            _profileCount = profiles.Count;
            _seatsSeen = seats;
            _names = [.. profiles.Select(p => p.Name)];
            foreach (var seat in seats)
                _titles[seat.Index] = $"{seat.Gear.Name} · {app.Tones.ToneOf(seat.Gear)}";
        }

        ui.BeginPanel(area);
        ui.Label(shell.T("seats.title"), TextStyle.Heading);
        if (seats.Count == 0)
        {
            ui.Label(shell.T(app.Engine.IsRunning || !settings.Machine.IsConfigured ? "seats.none" : "seats.none.audio"), TextStyle.Small, dim: true);
            ui.Label(shell.T("seats.none.how"), TextStyle.Small, dim: true);
        }
        ref readonly var status = ref app.Engine.Status;
        foreach (var seat in seats)
        {
            var k = seat.Index;
            ui.PushId(k);
            ui.Space(6);
            var head = ui.Reserve(theme.BodySize * 1.5f);
            ui.Draw.Rect(ui.Px(new RectF(head.X, head.Y + 4, 4, head.H - 8)), theme.Strings.Color(k, EngineAbi.MaxInputs), 2 * ui.Unit);
            ui.TextIn(head with { X = head.X + 12, W = head.W - 12 }, _titles[k], theme.Text);
            // The level as the engine sees it, -60 to 0 dBFS.
            var connected = app.Engine.IsRunning && k < status.InputCount;
            _peaks[k] = Math.Max(connected ? status.Inputs[k].Peak : 0, _peaks[k] * 0.9f);
            var level = _peaks[k] <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_peaks[k]) + 60) / 60, 0, 1);
            ui.Meter(shell.T("seats.level"), level, warn: 0.8f, bad: 0.97f);
            var profile = 0;
            for (var i = 0; i < profiles.Count; i++) if (profiles[i].Id == seat.Profile.Id) profile = i;
            if (ui.Choice(shell.T("seats.profile"), ref profile, _names)) settings.Assign(k, profiles[profile].Id);
            ui.PopId();
        }
        ui.EndPanel();
    }
}
