using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Views;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Playing a song: the highway and/or the tab over the whole window, a bar with the song, the time and the score.
/// Back or Confirm pauses (<see cref="PauseScreen"/>). Nothing here allocates per frame.
/// </summary>
internal sealed class PlayScreen : IScreen
{
    private const float BarHeight = 52;
    private static readonly int Modes = Enum.GetValues<ViewMode>().Length;

    private readonly ShellContext _shell;
    private readonly RenderTarget _highwayTarget, _tabTarget;
    private readonly HighwayView _highway;
    private readonly TabView _tab;
    private readonly PlayDetection _detection;
    private readonly string _title, _hint;
    private bool _started;

    public PlayScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        var renderer = shell.Window.Renderer;
        _highwayTarget = new RenderTarget(renderer, samples: 4);
        _tabTarget = new RenderTarget(renderer, samples: 4);
        _highway = new HighwayView(renderer, shell.Font);
        _tab = new TabView(renderer, shell.Font);
        _detection = new PlayDetection(app.Engine.Engine, app.Session, () => app.Engine.Status, () => app.Settings.Play);
        var entry = app.Session.Entry;
        _title = entry is null ? "" : entry.Artist.Length > 0 ? $"{entry.Artist} – {entry.Title}" : entry.Title;
        _hint = $"Esc: {shell.T("play.hint.pause")}   Left / Right: {shell.T("play.hint.seek")}   V: {shell.T("play.hint.view")}";
    }

    public void Enter()
    {
        var app = _shell.App;
        var session = app.Session;
        session.Clock?.Play();
        // Tones the chart names that have no preset yet: say where to choose them.
        if (session.Song is not { } song || session.Entry is not { } entry || session.TrackIndex < 0) return;
        var track = song.Tracks[session.TrackIndex];
        var key = SongTones.Key(entry, track);
        var open = track.ToneNames.Count(tone => app.SongTones.ChoiceFor(key, tone) is null && app.SongTones.PresetFor(key, tone) is null);
        if (open > 0) _shell.Ui.Toast($"{open} {_shell.T("play.tones.open")}", ToastKind.Info, 6);
    }

    public void Leave()
    {
        var recording = _detection.RecordingTake;
        _detection.StopTake();
        if (recording && _detection.LastTake is { } saved) _shell.Ui.Toast($"{_shell.T("pause.take.saved")} {saved}", ToastKind.Good, 8);
        _shell.App.Session.Clock?.Pause();
        _shell.App.SongTones.Release(); // back to the player's own tone in the menus
        _detection.Dispose();
        _highway.Dispose();
        _tab.Dispose();
        _highwayTarget.Dispose();
        _tabTarget.Dispose();
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = _shell.App;
        var session = app.Session;
        if (session.Song is not { } song || session.Clock is not { } clock || session.Chart is not { } chart)
        {
            if (active) _shell.Screens.Pop(); // no song is open
            return;
        }
        var player = app.Settings.Player;
        var view = player.View;
        _detection.Update();
        _highway.Settings = _tab.Settings = view;
        _highway.Palette = _tab.Palette = ui.Theme.Strings;
        _highway.Results = _tab.Results = _detection.Results;

        // The views, in pixels, under the bar.
        var area = ui.Px(new RectF(0, BarHeight, ui.Width, ui.Height - BarHeight));
        var time = session.ViewTime;
        var tabHeight = view.Mode switch
        {
            ViewMode.Highway => 0,
            ViewMode.HighwayAndTab => MathF.Round(Math.Clamp(area.H * 0.36f, 120, 420)),
            _ => area.H,
        };
        var highway = new RectF(area.X, area.Y, area.W, area.H - tabHeight);
        var tab = new RectF(area.X, area.Bottom - tabHeight, area.W, tabHeight);
        if (highway.H >= 16)
        {
            _highway.Draw(_highwayTarget, (int)highway.W, (int)highway.H, chart, time);
            ui.Draw.Image(_highwayTarget.Texture, highway, Vector4.One);
        }
        if (tab.H >= 16)
        {
            _tab.Draw(_tabTarget, (int)tab.W, (int)tab.H, chart, time, view.Mode == ViewMode.TechnicalTab);
            ui.Draw.Image(_tabTarget.Texture, tab, Vector4.One);
        }

        DrawBar(ui, session, song.Tracks[session.TrackIndex].Name);

        var playing = clock.IsPlaying;
        _started |= playing;
        if (!active) return;
        _shell.GuitarBusy = true; // the guitar plays the song here
        if (ui.Input.Take(NavAction.Left)) clock.Seek(Math.Max(0, session.AudioTime - 5));
        if (ui.Input.Take(NavAction.Right)) clock.Seek(session.AudioTime + 5);
        if (ui.Input.KeyPressed(Key.V)) app.Settings.Set(player with { View = view with { Mode = (ViewMode)(((int)view.Mode + 1) % Modes) } });
        var ended = _started && !playing && session.Duration > 0 && session.AudioTime >= session.Duration - 0.05;
        if (ui.Back() || ui.Input.Take(NavAction.Confirm) || ended)
        {
            clock.Pause();
            _started = false;
            _shell.Screens.Push(new PauseScreen(_shell, ended, _detection));
        }
    }

    private void DrawBar(Ui.Ui ui, SongSession session, string track)
    {
        var theme = ui.Theme;
        var bar = new RectF(0, 0, ui.Width, BarHeight);
        ui.Draw.Rect(ui.Px(bar), theme.Surface);
        var inner = bar.Inset(theme.Padding, 0);
        var third = inner.W / 3;
        ui.TextIn(new RectF(inner.X, inner.Y + 4, third * 1.4f, 26), _title, theme.Text);
        ui.TextIn(new RectF(inner.X, inner.Y + 28, 150, 18), track, theme.TextDim, TextStyle.Small);
        // The chart's tone, in the accent colour while a preset plays for it.
        var tones = _shell.App.SongTones;
        if (tones.Current.Length > 0)
            ui.TextIn(new RectF(inner.X + 160, inner.Y + 28, third * 1.4f - 160, 18), tones.Current, tones.Preset is null ? theme.TextDim : theme.Accent, TextStyle.Small);

        Span<char> text = stackalloc char[64];
        double position = Math.Max(0, session.AudioTime), duration = session.Duration;
        text.TryWrite($"{(int)position / 60}:{(int)position % 60:00} / {(int)duration / 60}:{(int)duration % 60:00}", out var n);
        ui.TextIn(new RectF(inner.Right - 160, inner.Y + 4, 160, 26), text[..n], theme.Text, TextStyle.Body, Align.Right);
        ui.TextIn(new RectF(inner.Right - 520, inner.Y + 28, 520, 18), _hint, theme.TextDim, TextStyle.Small, Align.Right);

        var middle = new RectF(inner.X + third * 1.4f, inner.Y, inner.W - third * 1.4f - 170, 30);
        if (!session.EngineRunning && session.HasAudio) ui.TextIn(middle, _shell.T("play.audio.off"), theme.Warn, TextStyle.Small, Align.Center);
        else if (_detection.Listening)
        {
            text.TryWrite($"{_detection.Hits} / {_detection.Judged} {_shell.T("play.hits")}   {_shell.T("play.streak")} {_detection.Streak}", out n);
            ui.TextIn(middle, text[..n], theme.Text, TextStyle.Body, Align.Center);
            // A take for tuning the detection is being recorded (started in the pause menu).
            if (_detection.RecordingTake) ui.TextIn(middle with { W = middle.W - 8 }, _shell.T("play.take"), theme.Bad, TextStyle.Small, Align.Right);
        }

        // Progress along the bottom edge of the bar.
        var line = new RectF(0, BarHeight - 3, ui.Width, 3);
        ui.Draw.Rect(ui.Px(line), theme.Inset);
        if (duration > 0) ui.Draw.Rect(ui.Px(line with { W = line.W * (float)Math.Clamp(position / duration, 0, 1) }), theme.Accent);
    }
}
