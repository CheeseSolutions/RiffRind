using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Game.Playback;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Music for a chart that has none: choose the audio file, then line the chart up with it. The strip on top shows
/// the music's waveform around what is being heard, with the chart's bars, beats and notes where the sync puts them;
/// a metronome clicks on the chart's beats. "Sync by listening" finds the chart in the recording; a bar that is
/// still off is moved by hand (a sync point), and the chart follows the recording from point to point.
/// Going back saves. The work is <see cref="SongSyncEditor"/>'s.
/// </summary>
internal sealed class SongSyncScreen : IScreen
{
    private const float StripHeight = 190, StripSeconds = 6;
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "sync.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly LibraryEntry _entry;
    private readonly string _title;
    private Task<(Song? Song, string? Error)>? _loading;
    private SongSyncEditor? _edit;
    private Track? _part;
    private string? _error;
    private bool _wasAligning;
    private Task? _saving;
    // Texts that change now and then, kept so that a frame builds none.
    private int _bar = -1, _points = -1;
    private float _base;
    private string _moveLabel = "", _removeLabel = "", _status = "", _file = "", _pitch = "";
    private string? _fileOf = "\0";

    /// <param name="loading">The song as its file has it (<see cref="AppHost.LoadChart"/>).</param>
    public SongSyncScreen(ShellContext shell, LibraryEntry entry, Task<(Song? Song, string? Error)> loading)
    {
        _shell = shell;
        _entry = entry;
        _loading = loading;
        _title = $"{shell.T("sync.title")}: {(entry.Artist.Length > 0 ? $"{entry.Artist} – {entry.Title}" : entry.Title)}";
    }

    private string T(string key) => _shell.T(key);

    public void Leave() => _edit?.Dispose();

    public void Draw(Ui.Ui ui, bool active)
    {
        if (_loading is { IsCompleted: true } done)
        {
            _loading = null;
            var (song, error) = done.Result;
            _error = error;
            if (song is not null)
            {
                var app = _shell.App;
                _edit = new SongSyncEditor(app.Session, app.Songs, () => SongSyncEditor.MusicFolders(app.Settings), _entry, song);
                // The notes drawn under the waveform: the first lead part, else the first part with notes.
                _part = song.Tracks.FirstOrDefault(t => t.Role == TrackRole.Lead && !t.IsAlternate && t.Notes.Count > 0) ?? song.Tracks.FirstOrDefault(t => t.Notes.Count > 0);
            }
        }
        _shell.GuitarBusy = true; // the guitar would play along here, not press buttons
        var content = ui.Content.Inset(24, 16);
        ui.BeginPanel(content);
        ui.Label(_title, TextStyle.Heading);
        if (_edit is not { } edit)
        {
            if (_error is not null) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), $"{T("songs.failed")}: {_error}", ui.Theme.Bad);
            else ui.Label(T("songs.loading"), dim: true);
            ui.EndPanel();
            ui.HintBar(Hints);
            if (active && ui.Back()) _shell.Screens.Pop();
            return;
        }

        edit.Update();
        Notice(ui, edit);
        var position = edit.Position;
        var bar = edit.BarAt(position);
        Refresh(edit, bar);

        DrawStrip(ui, edit, ui.Reserve(StripHeight), bar);
        ui.Label(_status, TextStyle.Small, dim: true);
        var columns = ui.Reserve(ui.Remaining);
        ui.EndPanel();

        var half = (columns.W - 24) / 2;
        var leave = false;
        ui.BeginPanel(new RectF(columns.X, columns.Y, half, columns.H), frame: true);
        DrawMusic(ui, edit, position, ref leave);
        ui.EndPanel();
        ui.BeginPanel(new RectF(columns.X + half + 24, columns.Y, half, columns.H), frame: true);
        DrawSync(ui, edit, position, bar);
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active) return;
        if (ui.Input.KeyPressed(Key.Space) && !ui.WantsText && edit.AudioPath is not null)
        {
            if (edit.Playing) edit.Pause(); else edit.Play();
        }
        if (ui.Back()) leave = true;
        if (_saving is { IsCompleted: true }) _saving = null;
        if (!leave) return;
        // Going back keeps what was done.
        if (edit.Dirty)
        {
            _saving = edit.Save(out var error);
            if (error is not null)
            {
                ui.Toast($"{T("sync.save.failed")}: {error}", ToastKind.Error, 8);
                return;
            }
            ui.Toast(T(edit.AudioPath is null ? "sync.removed" : "sync.saved"), ToastKind.Good);
        }
        _shell.Screens.Pop();
    }

    /// <summary>Says once what the listening found.</summary>
    private void Notice(Ui.Ui ui, SongSyncEditor edit)
    {
        if (_wasAligning && !edit.Aligning && edit.Aligned is { } found)
        {
            if (found.Found) ui.Toast($"{T("sync.auto.done")} ({found.Map.Points.Count} {T("sync.points")})", ToastKind.Good, 8);
            else ui.Toast(T("sync.auto.unsure"), ToastKind.Error, 10);
        }
        _wasAligning = edit.Aligning;
    }

    private void Refresh(SongSyncEditor edit, int bar)
    {
        if (edit.AudioPath != _fileOf)
        {
            _fileOf = edit.AudioPath;
            _file = edit.AudioPath is null ? T("sync.file.none") : Path.GetFileName(edit.AudioPath);
        }
        var points = edit.Map.Points.Count;
        if (bar == _bar && points == _points) return;
        if (bar != _bar) _base = (float)edit.OffsetAt(bar);
        _bar = bar;
        _points = points;
        _moveLabel = $"{T("sync.move")} {bar + 1}##move";
        _removeLabel = $"{T("sync.point.remove")} {bar + 1}##remove";
        _status = $"{T("sync.bar")} {bar + 1} / {edit.Bars.Count}  ·  {points} {T("sync.points")}";
        var semitones = Math.Abs(edit.Semitones);
        _pitch = semitones == 0 ? "" : $"{T("sync.pitch")} {(semitones == 1 ? T("sync.pitch.one") : $"{semitones} {T("sync.pitch.many")}")} {T(edit.Semitones < 0 ? "sync.pitch.lower" : "sync.pitch.higher")}";
    }

    private void DrawMusic(Ui.Ui ui, SongSyncEditor edit, double position, ref bool leave)
    {
        ui.Label(T("sync.music"), TextStyle.Small, dim: true);
        ui.FocusByDefault();
        if (ui.Button(_file)) ChooseFile(edit);
        if (edit.Error is { } error) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), error, ui.Theme.Bad, TextStyle.Small);
        var has = edit.AudioPath is not null;
        ui.BeginDisabled(!has);
        if (ui.Button(T(edit.Playing ? "sync.pause" : "sync.play")))
        {
            if (edit.Playing) edit.Pause(); else edit.Play();
        }
        var duration = (float)edit.Duration;
        Span<char> text = stackalloc char[32];
        var at = (float)Math.Clamp(position, 0, Math.Max(duration, 0.01f));
        text.TryWrite($"{(int)at / 60}:{(int)at % 60:00} / {(int)duration / 60}:{(int)duration % 60:00}", out var n);
        if (ui.Slider(T("pause.position"), ref at, 0, Math.Max(duration, 0.01f), 0.5f, 2, text[..n])) edit.Seek(at);
        var click = edit.Click;
        if (ui.Toggle(T("sync.click"), ref click)) edit.Click = click;
        if (ui.Button(T("sync.remove"))) edit.RemoveAudio();
        ui.EndDisabled();
        if (ui.Button(T("sync.done"))) leave = true;
    }

    private void DrawSync(Ui.Ui ui, SongSyncEditor edit, double position, int bar)
    {
        ui.Label(T("sync.sync"), TextStyle.Small, dim: true);
        var has = edit.AudioPath is not null;
        ui.BeginDisabled(!has || edit.Aligning || edit.Reading);
        Span<char> text = stackalloc char[48];
        if (edit.Aligning || edit.Reading)
        {
            text.TryWrite($"{T(edit.Reading ? "sync.reading" : "sync.auto.running")} {edit.Progress * 100:0} %##auto", out var n);
            ui.Button(text[..n]);
        }
        else if (ui.Button(T("sync.auto"))) edit.AutoSync();
        ui.EndDisabled();

        ui.BeginDisabled(!has);
        // This bar, earlier or later: a window of a second each way around where it was, in steps of 10 ms.
        var offset = (float)edit.OffsetAt(bar);
        if (Math.Abs(offset - _base) > 0.98f) _base = offset;
        text.TryWrite($"{offset:+0.00;-0.00} s", out var written);
        if (ui.Slider(_moveLabel, ref offset, _base - 1, _base + 1, 0.01f, 0.01f, text[..written])) edit.SetOffset(bar, offset);
        if (ui.Button(T("sync.first"))) edit.StartAt(position);
        ui.BeginDisabled(!edit.HasPoint(bar));
        if (ui.Button(_removeLabel)) edit.RemovePoint(bar);
        ui.EndDisabled();
        ui.BeginDisabled(edit.Map.IsIdentity);
        if (ui.Button(T("sync.clear"))) edit.Clear();
        ui.EndDisabled();
        ui.EndDisabled();
        if (_pitch.Length > 0) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), _pitch, ui.Theme.Warn, TextStyle.Small);
        ui.Label(T("sync.help"), TextStyle.Small, dim: true);
    }

    private void ChooseFile(SongSyncEditor edit)
    {
        var files = edit.FindAudio();
        PickItem[] items = [.. files.Select(f => new PickItem(Path.GetFileName(f.Path), Path.GetDirectoryName(f.Path) ?? ""))];
        var current = edit.AudioPath is null ? -1 : files.ToList().FindIndex(f => f.Path == edit.AudioPath);
        _shell.Screens.Push(new PickerScreen(_shell, T("sync.file.choose"), items, (i, typed) => edit.SetAudio(i < 0 ? PickerScreen.TypedPath(typed) : files[i].Path), typed =>
        {
            var path = PickerScreen.TypedPath(typed);
            return SongAudioDecoder.FileFormats.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant()) && File.Exists(path) ? new PickItem(T("tone.files.use"), path) : null;
        }, selected: Math.Max(0, current)));
    }

    /// <summary>
    /// The music around what is heard (the middle), <see cref="StripSeconds"/> wide: the waveform, the chart's bars
    /// (numbered) and beats where the sync puts them, sync points as squares on their bars, the part's notes along
    /// the bottom in their strings' colours.
    /// </summary>
    private void DrawStrip(Ui.Ui ui, SongSyncEditor edit, RectF area, int selected)
    {
        var theme = ui.Theme;
        var draw = ui.Draw;
        draw.Rect(ui.Px(area), theme.Inset, theme.Radius * ui.Unit);
        if (edit.AudioPath is null)
        {
            ui.TextIn(area, T("sync.none"), theme.TextDim, TextStyle.Body, Align.Center);
            return;
        }
        draw.PushClip(ui.Px(area));
        var now = edit.ViewPosition;
        var perSecond = area.W / StripSeconds;
        double from = now - StripSeconds / 2, to = now + StripSeconds / 2;
        float X(double audio) => area.X + (float)((audio - from) * perSecond);
        const float notesHeight = 44;
        var wave = new RectF(area.X, area.Y + 22, area.W, area.H - 22 - notesHeight);

        // The waveform, a column every two units.
        if (edit.Peaks is var (low, high))
        {
            var color = theme.TextDim with { W = 0.55f };
            const float column = 2;
            var per = column / perSecond * SongSyncEditor.PeakRate; // peaks per column
            for (var x = 0f; x < area.W; x += column)
            {
                var first = (int)((from + x / perSecond) * SongSyncEditor.PeakRate);
                var last = Math.Min(low.Length, first + Math.Max(1, (int)MathF.Ceiling(per)));
                if (first < 0 || first >= low.Length) continue;
                float min = 0, max = 0;
                for (var i = first; i < last; i++)
                {
                    if (low[i] < min) min = low[i];
                    if (high[i] > max) max = high[i];
                }
                var top = wave.CenterY - max * wave.H / 2;
                draw.Rect(ui.Px(new RectF(area.X + x, top, column, Math.Max(1, (max - min) * wave.H / 2))), color);
            }
        }
        else
        {
            Span<char> reading = stackalloc char[48];
            reading.TryWrite($"{T("sync.reading")} {edit.Progress * 100:0} %", out var n);
            ui.TextIn(wave, reading[..n], theme.TextDim, TextStyle.Body, Align.Center);
        }

        // Beats and bars of the chart, where the sync puts them.
        var map = edit.Map;
        var beats = edit.Chart.Beats;
        var selectedTime = edit.Bars[selected];
        Span<char> number = stackalloc char[8];
        for (var i = Math.Max(0, SongTiming.BeatAt(beats, map.Inverse(from))); i < beats.Count; i++)
        {
            var audio = map.Map(beats[i].Time);
            if (audio > to) break;
            var x = X(audio);
            if (!beats[i].IsDownbeat)
            {
                draw.Rect(ui.Px(new RectF(x - 0.5f, area.Y, 1, 14)), theme.Text with { W = 0.6f });
                continue;
            }
            var chosen = Math.Abs(beats[i].Time - selectedTime) < 1e-6;
            draw.Rect(ui.Px(new RectF(x - (chosen ? 1.5f : 1), area.Y, chosen ? 3 : 2, area.H - notesHeight)), chosen ? theme.Accent : theme.Text with { W = 0.7f });
            number.TryWrite($"{beats[i].Measure}", out var n);
            ui.TextIn(new RectF(x + 5, area.Y + 2, 60, 18), number[..n], chosen ? theme.Accent : theme.TextDim, TextStyle.Small);
        }
        foreach (var p in map.Points)
            if (p.Audio >= from && p.Audio <= to) draw.Rect(ui.Px(new RectF(X(p.Audio) - 5, area.Y + 20, 10, 10)), theme.Accent, 2 * ui.Unit);

        // The part's notes, by string (the lowest at the bottom).
        if (_part is { } part && part.StringCount > 0)
        {
            var lane = notesHeight / part.StringCount;
            var notes = part.Notes;
            int lo = 0, hi = notes.Count;
            var start = map.Inverse(from) - 0.5;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (notes[mid].Time < start) lo = mid + 1; else hi = mid;
            }
            for (var i = lo; i < notes.Count; i++)
            {
                var audio = map.Map(notes[i].Time);
                if (audio > to) break;
                var s = notes[i].String;
                draw.Rect(ui.Px(new RectF(X(audio) - 1.5f, area.Bottom - (s + 1) * lane, 3, Math.Max(2, lane - 1))), theme.Strings.Color(s, part.StringCount));
            }
        }
        // What is heard now.
        draw.Rect(ui.Px(new RectF(area.CenterX - 1, area.Y, 2, area.H)), theme.Good);
        draw.PopClip();
    }
}
