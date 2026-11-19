using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The pause menu over the Play screen, also shown when the song has ended: every player's score so far, resume,
/// restart, the position, the song's volume, tones, recording, the tuner, about the song, settings, leave. In
/// practice mode it starts with what repeats and how fast.
/// </summary>
internal sealed class PauseScreen(ShellContext shell, PlayScreen play, bool ended) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "pause.resume"),
    ];

    private readonly string _takeStart = $"{shell.T("pause.take.start")}##take", _takeStop = $"{shell.T("pause.take.stop")}##take";
    private readonly string _recordStart = $"{shell.T("pause.record.start")}##record", _recordStop = $"{shell.T("pause.record.stop")}##record";
    private readonly string _start = $"{shell.T(play.Practice is null ? "pause.resume" : "practice.start")}##resume";

    public bool DrawsOver => true;

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = shell.App;
        var session = app.Session;
        var clock = session.Clock;
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(ui.Screen), new Vector4(0, 0, 0, 0.6f));

        var tones = false;
        foreach (var part in session.Parts) tones |= part.Track.ToneNames.Count > 0;
        var duration = session.Duration;
        var seekable = !ended && clock is not null && duration > 0;
        var players = play.Players;
        var first = players[0].Detection;
        var take = first.Listening || first.RecordingTake;
        var practice = play.Practice;
        var scores = 0;
        foreach (var p in players) if (p.Detection.Judged > 0) scores++;
        const float width = 520;
        var height = Math.Min(ui.Content.H - 16, 640);
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Content.H - height) / 2, width, height), frame: true);
        ui.Label(shell.T(ended ? "pause.ended" : practice is not null ? "practice.title" : "pause.title"), TextStyle.Heading, align: Align.Center);
        Span<char> text = stackalloc char[128];
        foreach (var p in players)
        {
            var d = p.Detection;
            if (d.Judged == 0) continue;
            // The score so far: notes, how early or late on average, techniques.
            var n = 0;
            if (players.Count > 1 && text.TryWrite($"{p.Name}:  ", out var name)) n = name;
            if (text[n..].TryWrite($"{d.Hits} / {d.Judged} {shell.T("play.hits")} ({100.0 * d.Hits / d.Judged:0} %)", out var more)) n += more;
            if (!double.IsNaN(d.MeanTiming) && text[n..].TryWrite($"  ·  {d.MeanTiming * 1000:+0;-0} ms", out more)) n += more;
            if (d.Results is { TechniquesJudged: > 0 } r && text[n..].TryWrite($"  ·  {shell.T("pause.techniques")} {r.TechniquesHit} / {r.TechniquesJudged}", out more)) n += more;
            ui.Label(text[..n], TextStyle.Small, dim: true, align: Align.Center);
        }
        ui.Space(theme.Gap);
        ui.BeginScroll("pause", ui.Remaining);
        ui.FocusByDefault();
        var resume = !ended && ui.Button(_start);
        if (practice is not null)
        {
            var changed = ui.Choice(shell.T("practice.from"), ref practice.From, practice.Names);
            changed |= ui.Choice(shell.T("practice.to"), ref practice.To, practice.Names);
            changed |= ui.Slider(shell.T("practice.speed"), ref practice.Speed, 50, 100, 5, "0", " %");
            changed |= ui.Toggle(shell.T("practice.loop"), ref practice.Loop);
            ui.BeginDisabled(!practice.Loop);
            ui.Toggle(shell.T("practice.speedup"), ref practice.SpeedUp);
            ui.EndDisabled();
            ui.Toggle(shell.T("practice.wait"), ref practice.Wait);
            if (changed)
            {
                practice.Apply(session);
                // Ready at the start of what repeats.
                if (practice.Loop) session.SeekChart(practice.Start - Fretbuzz.Game.SongSession.LoopLeadIn);
            }
        }
        if (ui.Button(shell.T("pause.restart")))
        {
            if (session.Loop is { } loop) session.SeekChart(loop.Start - Fretbuzz.Game.SongSession.LoopLeadIn);
            else clock?.Seek(0);
            foreach (var p in players) p.Detection.ResetScore();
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
            var volume = app.Settings.Machine.SongVolumeDb;
            if (ui.Slider(shell.T("settings.songvolume"), ref volume, -40, 6, 1, "0", " dB"))
            {
                app.Settings.Set(app.Settings.Machine with { SongVolumeDb = volume });
                session.VolumeDb = volume;
            }
        }
        if (tones && ui.Button(shell.T("pause.tones"))) shell.Screens.Push(new SongTonesScreen(shell));
        // What is played, into files (DI, processed or both: Settings).
        var recording = app.Recording;
        ui.BeginDisabled(!recording.IsRecording && (!app.Engine.IsRunning || app.Settings.Seats.Count == 0));
        if (ui.Button(recording.IsRecording ? _recordStop : _recordStart))
        {
            if (recording.IsRecording)
            {
                recording.Stop();
                if (recording.Last is { } last) ui.Toast($"{shell.T("pause.record.saved")} {string.Join(", ", last.Files.Select(Path.GetFileName))}", ToastKind.Good, 8);
            }
            else if (recording.Start()) ui.Toast(shell.T("pause.record.running"), ToastKind.Info, 5);
            if (recording.Message is { } message) ui.Toast(message, ToastKind.Warning, 8);
        }
        ui.EndDisabled();
        if (session.Song is { } playing && session.Entry is { } entry && ui.Button(shell.T("pause.details")))
            shell.Screens.Push(new SongDetailsScreen(shell, entry, playing));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (take && ui.Button(first.RecordingTake ? _takeStop : _takeStart))
        {
            if (first.RecordingTake)
            {
                first.StopTake();
                if (first.LastTake is { } saved) ui.Toast($"{shell.T("pause.take.saved")} {saved}", ToastKind.Good, 8);
            }
            else
            {
                first.StartTake();
                if (first.RecordingTake) ui.Toast(shell.T("pause.take.running"), ToastKind.Info, 6);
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
