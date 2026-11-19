using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The pause menu over the Play screen: resume, restart, jump to another place in the song, the song's volume, the
/// score so far, the song's details, tones, tuner, settings, leave. Also shown when the song ends. A take for tuning the note detection
/// (the player's input with the chart's alignment, read by <c>tools/Fretbuzz.Takes</c>) starts and stops here too.
/// </summary>
internal sealed class PauseScreen(ShellContext shell, bool ended, PlayDetection detection) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "pause.resume"),
    ];

    private readonly string _takeStart = $"{shell.T("pause.take.start")}##take", _takeStop = $"{shell.T("pause.take.stop")}##take";

    public bool DrawsOver => true;

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = shell.App;
        var session = app.Session;
        var clock = session.Clock;
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(ui.Screen), new Vector4(0, 0, 0, 0.6f));

        var tones = session.Song is { } song && session.TrackIndex >= 0 && song.Tracks[session.TrackIndex].ToneNames.Count > 0;
        var duration = session.Duration;
        var seekable = !ended && clock is not null && duration > 0;
        var take = detection.Listening || detection.RecordingTake;
        var judged = detection.Judged;
        var rows = 5 + (ended ? 0 : 1) + (seekable ? 1 : 0) + (session.HasAudio ? 1 : 0) + (tones ? 1 : 0) + (take ? 1 : 0);
        var scoreHeight = judged > 0 ? theme.SmallSize * 1.4f + theme.Gap : 0;
        const float width = 480;
        var height = Math.Min(ui.Content.H - 16, theme.HeadingSize * 1.4f + scoreHeight + rows * (theme.RowHeight + theme.Gap) + theme.Gap + 2 * theme.Padding);
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Content.H - height) / 2, width, height), frame: true);
        ui.Label(shell.T(ended ? "pause.ended" : "pause.title"), TextStyle.Heading, align: Align.Center);
        Span<char> text = stackalloc char[96];
        if (judged > 0)
        {
            // The score so far: notes, how early or late on average, techniques.
            var n = 0;
            text.TryWrite($"{detection.Hits} / {judged} {shell.T("play.hits")} ({100.0 * detection.Hits / judged:0} %)", out n);
            if (!double.IsNaN(detection.MeanTiming) && text[n..].TryWrite($"  ·  {detection.MeanTiming * 1000:+0;-0} ms", out var more)) n += more;
            if (detection.Results is { TechniquesJudged: > 0 } r && text[n..].TryWrite($"  ·  {shell.T("pause.techniques")} {r.TechniquesHit} / {r.TechniquesJudged}", out more)) n += more;
            ui.Label(text[..n], TextStyle.Small, dim: true, align: Align.Center);
        }
        ui.Space(theme.Gap);
        ui.BeginScroll("pause", ui.Remaining);
        ui.FocusByDefault();
        var resume = !ended && ui.Button(shell.T("pause.resume"));
        if (ui.Button(shell.T("pause.restart")))
        {
            clock?.Seek(0);
            detection.ResetScore();
            resume = true;
        }
        if (seekable)
        {
            // Anywhere in the song: the views behind the menu follow.
            var position = (float)Math.Clamp(session.AudioTime, 0, duration);
            var total = (int)duration;
            text.TryWrite($"{(int)position / 60}:{(int)position % 60:00} / {total / 60}:{total % 60:00}", out var n);
            if (ui.Slider(shell.T("pause.position"), ref position, 0, (float)duration, 1, 5, text[..n])) clock!.Seek(position);
        }
        if (session.HasAudio)
        {
            var volume = app.Settings.Player.SongVolumeDb;
            if (ui.Slider(shell.T("settings.songvolume"), ref volume, -40, 6, 1, "0", " dB"))
            {
                app.Settings.Set(app.Settings.Player with { SongVolumeDb = volume });
                session.VolumeDb = volume;
            }
        }
        if (tones && ui.Button(shell.T("pause.tones"))) shell.Screens.Push(new SongTonesScreen(shell));
        if (session.Song is { } playing && session.Entry is { } entry && ui.Button(shell.T("pause.details")))
            shell.Screens.Push(new SongDetailsScreen(shell, entry, playing));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (take && ui.Button(detection.RecordingTake ? _takeStop : _takeStart))
        {
            if (detection.RecordingTake)
            {
                detection.StopTake();
                if (detection.LastTake is { } saved) ui.Toast($"{shell.T("pause.take.saved")} {saved}", ToastKind.Good, 8);
            }
            else
            {
                detection.StartTake();
                if (detection.RecordingTake) ui.Toast(shell.T("pause.take.running"), ToastKind.Info, 6);
            }
        }
        if (ui.Button(shell.T("pause.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.Button(shell.T("pause.leave"))) shell.Screens.Pop(2); // this menu and the Play screen
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && !ended && ui.Back()) resume = true;
        if (!resume) return;
        clock?.Play();
        shell.Screens.Pop();
    }
}
