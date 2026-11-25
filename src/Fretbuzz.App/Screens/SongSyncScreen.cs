using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Game;
using Fretbuzz.Game.Playback;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;
using Fretbuzz.Views;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Music for a chart that has none: choose the audio file, then line the chart up with it. On top, the part as the
/// game shows it (the highway and/or the tab of the first seat's view), drawn where the sync puts it now: what reaches
/// the line is what the game will show with that music. Under it the music's waveform around what is heard, with the
/// chart's bars, beats and notes; a metronome clicks on the chart's beats. "Auto sync" finds the chart in the
/// recording. By hand the chart is moved while it plays or stands: drag the waveform, the slider, the wheel over the
/// waveform, or , and . — and "What moves" says whether that moves everything, the rest of the song from this bar on,
/// or only this bar. Going back saves. The work is <see cref="SongSyncEditor"/>'s.
/// </summary>
internal sealed class SongSyncScreen : IScreen
{
    private const float StripHeight = 130, StripSeconds = 6;
    /// <summary>A step of , and . (and of the wheel), and with Shift (seconds).</summary>
    private const double Step = 0.005, BigStep = 0.05;
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "sync.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly LibraryEntry _entry;
    private readonly string _title;
    private readonly RenderTarget _highwayTarget, _tabTarget;
    private readonly HighwayView _highway;
    private readonly TabView _tab;
    private Task<(Song? Song, string? Error)>? _loading;
    private SongSyncEditor? _edit;
    private Track[] _tracks = [];
    private string[] _trackNames = [], _scopes = [];
    private int _track = -1, _scope;
    private ChartData? _chart;
    /// <summary>The chart time of the shown part's first note ("First note is here" puts it at the line).</summary>
    private double _first;
    private string? _error;
    private bool _wasAligning;
    private Task? _saving;
    /// <summary>The bar the pointer grabbed on the waveform while it drags, else -1.</summary>
    private int _dragBar = -1;
    // Texts that change now and then, kept so that a frame builds none.
    private int _bar = -1, _points = -1, _scopeOf = -1;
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
        var renderer = shell.Window.Renderer;
        _highwayTarget = new RenderTarget(renderer, samples: 4);
        _tabTarget = new RenderTarget(renderer, samples: 4);
        _highway = new HighwayView(renderer, shell.Font) { ShowSongInfo = false };
        _tab = new TabView(renderer, shell.Font);
        _scopes = [shell.T("sync.scope.all"), shell.T("sync.scope.on"), shell.T("sync.scope.bar")];
    }

    private string T(string key) => _shell.T(key);

    public void Leave()
    {
        _edit?.Dispose();
        _highway.Dispose();
        _tab.Dispose();
        _highwayTarget.Dispose();
        _tabTarget.Dispose();
    }

    private SyncScope Scope => (SyncScope)_scope;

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
                // The parts to watch: the first lead part first, else the first with notes.
                _tracks = [.. song.Tracks.Where(t => t.Notes.Count > 0)];
                _trackNames = [.. _tracks.Select(t => t.Name.Length > 0 ? t.Name : t.Role.ToString())];
                var lead = Array.FindIndex(_tracks, t => t.Role == TrackRole.Lead && !t.IsAlternate);
                ShowTrack(song, Math.Max(0, lead));
            }
        }
        _shell.GuitarBusy = true; // the guitar would play along here, not press buttons
        var content = ui.Content.Inset(24, 12);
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
        var bar = _dragBar >= 0 ? _dragBar : edit.BarAt(position);
        Refresh(edit, bar);

        // Under the views: the waveform, a status line, three rows of controls and the help.
        var theme = ui.Theme;
        var line = theme.SmallSize * 1.4f;
        var below = StripHeight + line + 3 * theme.RowHeight + line * 2 + 6 * theme.Gap;
        DrawViews(ui, ui.Reserve(Math.Max(60, ui.Remaining - below)));
        DrawStrip(ui, edit, ui.Reserve(StripHeight), bar);
        var status = ui.Reserve(line);
        ui.TextIn(status, _status, theme.TextDim, TextStyle.Small);
        if (_pitch.Length > 0) ui.TextIn(status, _pitch, theme.Warn, TextStyle.Small, Align.Right);

        var leave = false;
        var has = edit.AudioPath is not null;
        // The music: play, where, metronome, take it off, done.
        ui.BeginRow([130, 0, 250, 200, 200]);
        ui.BeginDisabled(!has);
        if (ui.Button(T(edit.Playing ? "sync.pause" : "sync.play"))) PlayPause(edit);
        var duration = (float)edit.Duration;
        Span<char> text = stackalloc char[48];
        var at = (float)Math.Clamp(position, 0, Math.Max(duration, 0.01f));
        text.TryWrite($"{(int)at / 60}:{(int)at % 60:00} / {(int)duration / 60}:{(int)duration % 60:00}", out var n);
        if (ui.Slider(T("pause.position"), ref at, 0, Math.Max(duration, 0.01f), 0.5f, 2, text[..n])) edit.Seek(at);
        var click = edit.Click;
        if (ui.Toggle(T("sync.click"), ref click)) edit.Click = click;
        if (ui.Button(T("sync.remove"))) edit.RemoveAudio();
        ui.EndDisabled();
        if (ui.Button(T("sync.done"))) leave = true;
        ui.EndRow();

        // The sync: listen, what moves, move it.
        ui.BeginRow([230, -0.8f, -1.2f]);
        ui.BeginDisabled(!has || edit.Aligning || edit.Reading);
        if (edit.Aligning || edit.Reading)
        {
            text.TryWrite($"{T(edit.Reading ? "sync.reading" : "sync.auto.running")} {edit.Progress * 100:0} %##auto", out n);
            ui.Button(text[..n]);
        }
        else if (ui.Button(T("sync.auto"))) edit.AutoSync();
        ui.EndDisabled();
        ui.BeginDisabled(!has);
        ui.Choice(T("sync.scope"), ref _scope, _scopes);
        // This bar, earlier or later: a window of a second each way around where it was.
        var offset = (float)edit.OffsetAt(bar);
        if (Math.Abs(offset - _base) > 0.98f) _base = offset;
        text.TryWrite($"{offset:+0.000;-0.000;0.000} s", out n);
        ui.FocusByDefault();
        if (ui.Slider(_moveLabel, ref offset, _base - 1, _base + 1, 0.005f, 0.005f, text[..n])) edit.SetOffset(bar, offset, Scope);
        ui.EndDisabled();
        ui.EndRow();

        // The rest: the file, the part to watch, and the rarer moves.
        ui.BeginRow([0, 0, 220, 230, 200]);
        if (ui.Button(_file)) ChooseFile(edit);
        if (ui.Choice(T("sync.part"), ref _track, _trackNames)) ShowTrack(edit.Chart, _track);
        ui.BeginDisabled(!has);
        if (ui.Button(T("sync.first"))) edit.StartAt(position, _first);
        ui.BeginDisabled(!edit.HasPoint(bar));
        if (ui.Button(_removeLabel)) edit.RemovePoint(bar);
        ui.EndDisabled();
        ui.BeginDisabled(edit.Map.IsIdentity);
        if (ui.Button(T("sync.clear"))) edit.Clear();
        ui.EndDisabled();
        ui.EndDisabled();
        ui.EndRow();
        if (edit.Error is { } problem) ui.TextIn(ui.Reserve(line), problem, theme.Bad, TextStyle.Small);
        else ui.Label(T("sync.help"), TextStyle.Small, dim: true);
        ui.Label(T("sync.help.keys"), TextStyle.Small, dim: true);
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active) return;
        if (!ui.WantsText && has)
        {
            if (ui.Input.KeyPressed(Key.Space)) PlayPause(edit);
            if (ui.Input.KeyPressed(Key.PageUp)) edit.Seek(position - 5);
            if (ui.Input.KeyPressed(Key.PageDown)) edit.Seek(position + 5);
            var shift = ui.Input.KeyPressed(Key.Comma, KeyMods.Shift) ? -BigStep : ui.Input.KeyPressed(Key.Period, KeyMods.Shift) ? BigStep : 0;
            if (shift == 0) shift = ui.Input.KeyPressed(Key.Comma) ? -Step : ui.Input.KeyPressed(Key.Period) ? Step : 0;
            if (shift != 0) edit.Move(bar, shift, Scope);
        }
        if (ui.Back()) leave = true;
        if (_saving is { IsCompleted: true }) _saving = null;
        if (!leave) return;
        // Going back keeps what was done.
        if (edit.Dirty)
        {
            _saving = edit.Save(out var failed);
            if (failed is not null)
            {
                ui.Toast($"{T("sync.save.failed")}: {failed}", ToastKind.Error, 8);
                return;
            }
            ui.Toast(T(edit.AudioPath is null ? "sync.removed" : "sync.saved"), ToastKind.Good);
        }
        _shell.Screens.Pop();
    }

    private static void PlayPause(SongSyncEditor edit)
    {
        if (edit.Playing) edit.Pause(); else edit.Play();
    }

    /// <summary>Prepares part <paramref name="index"/> for the views (once per choice, not per frame).</summary>
    private void ShowTrack(Song song, int index)
    {
        if (index < 0 || index >= _tracks.Length) return;
        _track = index;
        _chart = new ChartData(song, _tracks[index]);
        _first = _edit?.FirstNoteOf(_tracks[index]) ?? 0;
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
        if (bar == _bar && points == _points && _scope == _scopeOf) return;
        if (bar != _bar) _base = (float)edit.OffsetAt(bar);
        _bar = bar;
        _points = points;
        _scopeOf = _scope;
        _moveLabel = Scope switch
        {
            SyncScope.Everything => $"{T("sync.move.all")}##move",
            SyncScope.FromHere => $"{T("sync.move.on")} {bar + 1} {T("sync.move.on.end")}##move",
            _ => $"{T("sync.move")} {bar + 1}##move",
        };
        _removeLabel = $"{T("sync.point.remove")} {bar + 1}##remove";
        _status = $"{T("sync.bar")} {bar + 1} / {edit.Bars.Count}  ·  {points} {T("sync.points")}";
        var semitones = Math.Abs(edit.Semitones);
        _pitch = semitones == 0 ? "" : $"{T("sync.pitch")} {(semitones == 1 ? T("sync.pitch.one") : $"{semitones} {T("sync.pitch.many")}")} {T(edit.Semitones < 0 ? "sync.pitch.lower" : "sync.pitch.higher")}";
    }

    /// <summary>
    /// The part as the game draws it, in the first seat's view. Drawn at the chart time the sync maps to what is seen
    /// now, so a note reaches the line when the game would show it with this sync.
    /// </summary>
    private void DrawViews(Ui.Ui ui, RectF cell)
    {
        if (_chart is not { } chart || _edit is not { } edit) return;
        var profile = _shell.App.Settings.ProfileOf(0);
        var view = profile.View;
        _highway.Settings = _tab.Settings = view;
        _highway.Palette = _tab.Palette = profile.ColorBlindStrings ? StringPalette.ColorBlind : StringPalette.Standard;
        var area = ui.Px(cell);
        var tabHeight = view.Mode switch
        {
            ViewMode.Highway => 0,
            ViewMode.HighwayAndTab => MathF.Round(Math.Clamp(area.H * 0.36f, 100, 420)),
            _ => area.H,
        };
        var time = edit.ViewChartTime;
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
    /// the bottom in their strings' colours. The pointer grabs the bar nearest to it and drags it (with what
    /// "What moves" says); the wheel moves the bar at the line.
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
        var now = edit.ViewPosition;
        var perSecond = area.W / StripSeconds;
        double from = now - StripSeconds / 2, to = now + StripSeconds / 2;
        float X(double audio) => area.X + (float)((audio - from) * perSecond);

        // Dragging: the bar the pointer grabbed follows it.
        var held = ui.DragArea("##strip", area, out var pointer, out var dx, out var wheel);
        if (held && _dragBar < 0) _dragBar = edit.BarAt(from + (pointer - area.X) / perSecond);
        else if (!held) _dragBar = -1;
        if (_dragBar >= 0 && dx != 0) edit.Move(_dragBar, dx / perSecond, Scope);
        if (wheel != 0) edit.Move(selected, wheel * Step, Scope);

        draw.PushClip(ui.Px(area));
        const float notesHeight = 36;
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
        if (_track >= 0 && _track < _tracks.Length && _tracks[_track] is { StringCount: > 0 } part)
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
