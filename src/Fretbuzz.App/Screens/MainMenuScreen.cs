using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>The first screen: continue the last song, pick a song, settings, quit; and whether the audio runs.</summary>
internal sealed class MainMenuScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select")];
    private LibraryEntry? _last;
    private string _continue = "";
    private int _songsVersion = -1;
    private string _lastKey = "";
    private string _status = "";
    private (EngineState State, bool Started, int Rate, int Frames, string? Error) _statusOf = (default, false, -1, 0, null);

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = shell.App;
        var key = app.Settings.Player.PlaySong;
        if (_songsVersion != shell.SongsVersion || key != _lastKey)
        {
            _songsVersion = shell.SongsVersion;
            _lastKey = key;
            _last = key.Length == 0 ? null : shell.Songs.FirstOrDefault(s => s.Key == key);
            _continue = _last is null ? "" : $"{shell.T("menu.continue")}: {_last.Title}";
        }

        var content = ui.Content;
        var width = Math.Min(420, content.W - 48);
        ui.BeginPanel(new RectF(Math.Max(24, content.W * 0.12f), content.H * 0.1f, width, content.H * 0.88f));
        ui.Label("Fretbuzz", TextStyle.Title);
        DrawStatus(ui);
        ui.Space(20);
        ui.FocusByDefault();
        if (_last is not null)
        {
            ui.BeginDisabled(shell.Opening);
            if (ui.Button(_continue)) shell.Open(_last, app.Settings.Player.PlayTrack);
            ui.EndDisabled();
        }
        if (ui.Button(shell.T("menu.songs"))) shell.Screens.Push(new SongListScreen(shell));
        if (ui.Button(shell.T("menu.tone"))) shell.Screens.Push(new ToneScreen(shell));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.Button(shell.T(app.Recording.IsRecording ? "menu.record.on" : "menu.record"))) shell.Screens.Push(new RecordScreen(shell));
        if (ui.Button(shell.T("menu.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.Button(shell.T("menu.quit"))) shell.Quit = true;
        ui.Space(16);
        ui.Label(shell.T("menu.overlay"), TextStyle.Small, dim: true);
        ui.EndPanel();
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
