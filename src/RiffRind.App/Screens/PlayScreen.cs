using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using RiffRind.App.Panels;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Charts.Guitar;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Ui;
using RiffRind.Views;

namespace RiffRind.App.Screens;

/// <summary>
/// Playing a song (docs/flows.md): a view per seat, side by side or in a grid, each with the highway and/or the tab
/// of that player's part; one bar on top for everyone with the song, the time and the progress. Back or Confirm
/// pauses (<see cref="PauseScreen"/>). In practice mode a stretch of the song repeats at a chosen speed. Nothing here
/// allocates per frame.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A screen lets go of what it holds in Leave (IScreen), which disposes _run.")]
internal sealed class PlayScreen : IScreen
{
    private const float BarHeight = 52, HeadHeight = 26, LyricsHeight = 34;
    /// <summary>How far above the bar's bottom edge a click still means the progress line (units).</summary>
    private const float SeekReach = 14;
    private bool _overSeek;

    /// <summary>One player's part of the screen.</summary>
    internal sealed class Player(ShellContext shell, int index, PlayDetection detection) : IDisposable
    {
        public readonly int Index = index;
        public readonly ChartViewsPanel Views = new(shell);
        public readonly PlayDetection Detection = detection;
        public string Name = "", Part = "";
        /// <summary>The view's picture has the score in it (the highway, the lanes): the bar doesn't say it again.</summary>
        public bool ScoreInView;

        public void Dispose() => Views.Dispose();
    }

    private readonly ShellContext _shell;
    private readonly Player[] _players;
    private readonly string _title;
    /// <summary>The keys of this screen, as the bar writes them (it has no hint bar: the picture takes the height).</summary>
    private readonly (string Key, string Text)[] _keys, _keysSeek;
    private string _toneLine = "", _toneOf = "\0";
    /// <summary>The song being played: what happens in it is decided there.</summary>
    private readonly PlayRun _run;
    private readonly Practice? _practice;
    private Profile?[] _forcedOf = [], _forcedShown = [];
    private readonly LyricLines? _lyrics;
    private string _practiceLine = "";
    private (int, int, float, bool) _practiceOf = (-1, -1, 0, false);
    private bool _first = true;

    public PlayScreen(ShellContext shell, bool practice = false)
    {
        _shell = shell;
        var app = shell.App;
        var session = app.Session;
        _run = new PlayRun(app, practice, shell.NextPractice);
        shell.NextPractice = null;
        _practice = _run.Practice;
        _players = new Player[_run.Detections.Count];
        for (var k = 0; k < _players.Length; k++)
        {
            _players[k] = new Player(shell, k, _run.Detections[k])
            {
                Name = k < app.Settings.Roster.Players.Count ? app.Settings.Roster.Players[k].Name : "",
                Part = k < session.Parts.Count ? session.Parts[k].Part.Name : "",
            };
        }
        var entry = session.Entry;
        if (session.Song is { Lyrics.Count: > 0 } sung) _lyrics = new LyricLines(sung.Lyrics);
        _forcedOf = new Profile?[_players.Length];
        _forcedShown = new Profile?[_players.Length];
        _title = entry is null ? "" : ShellContext.TitleOf(entry);
        _keys = [("Esc", "play.key.pause"), ("V", "play.key.view")];
        _keysSeek = practice
            ? [("Esc", "play.key.pause"), ("Left / Right", "play.key.step"), ("V", "play.key.view"), ("- / +", "play.hint.speed")]
            : [("Esc", "play.key.pause"), ("Left / Right", "play.key.step"), ("V", "play.key.view")];
    }

    public IReadOnlyList<Player> Players => _players;

    /// <summary>A lesson hides the notes (transcribing by ear) until the player asks for them.</summary>
    public bool NotesHidden => _run.Forced?.HideNotes == true;

    /// <summary>Shows the hidden notes, to compare what was worked out by ear with the chart.</summary>
    public void ShowNotes()
    {
        _run.ShowNotes();
        Array.Clear(_forcedOf);
    }

    /// <summary>The profile seat <paramref name="k"/> is drawn with: its own, with the lesson's views forced when a lesson opened the song.</summary>
    private Profile Shown(int k)
    {
        var profile = _shell.App.Settings.Roster.ProfileOf(k);
        if (_run.Forced is null || k >= _forcedOf.Length) return profile;
        if (!ReferenceEquals(profile, _forcedOf[k]))
        {
            _forcedOf[k] = profile;
            _forcedShown[k] = profile with { View = Lessons.Apply(profile.View, _run.Forced) };
        }
        return _forcedShown[k]!;
    }
    public Practice? Practice => _practice;
    /// <summary>The song being played.</summary>
    public PlayRun Run => _run;

    public void Enter()
    {
        // Tones the charts name that have no tone of the library yet: say where to choose them.
        var open = _run.Begin();
        if (open > 0) _shell.Ui.Toast(_shell.T(Strings.Counted("play.tones.open", open), ("n", open)), ToastKind.Info, 6);
    }

    public void Leave()
    {
        foreach (var saved in _run.End()) _shell.Ui.Toast(_shell.T("pause.take.saved", ("file", saved)), ToastKind.Good, 8);
        foreach (var p in _players) p.Dispose();
        _run.Dispose();
    }

    public void Draw(Gui ui, bool active)
    {
        var app = _shell.App;
        var session = app.Session;
        if (session.Song is null || session.Clock is not { } clock || session.Parts.Count == 0)
        {
            if (active) _shell.Screens.Pop(); // no song is open
            return;
        }
        var frame = _run.Update(active); // the verdicts first, so the views show them this frame
        var time = session.ViewTime;

        // The views, in pixels, under the bar: one, two side by side, or a grid.
        var top = BarHeight + (_lyrics is null ? 0 : LyricsHeight);
        var area = new RectF(0, top, ui.Width, ui.Height - top);
        var count = _run.Count;
        var columns = count <= 1 ? 1 : 2;
        var rows = (count + columns - 1) / columns;
        for (var k = 0; k < count; k++)
        {
            var cell = new RectF(area.X + area.W / columns * (k % columns), area.Y + area.H / rows * (k / columns), area.W / columns, area.H / rows);
            DrawPlayer(ui, _players[k], session.Parts[k], cell, time, count > 1);
        }
        // Lines between the views.
        if (columns > 1) ui.Draw.Rect(ui.Px(new RectF(area.X + area.W / 2 - 1, area.Y, 2, area.H)), ui.Theme.Background);
        if (rows > 1) ui.Draw.Rect(ui.Px(new RectF(area.X, area.Y + area.H / 2 - 1, area.W, 2)), ui.Theme.Background);

        if (frame.FasterTo is { } faster) _shell.Ui.Toast(_shell.T("practice.faster", ("percent", faster)), ToastKind.Good, 3);

        DrawBar(ui, session, _run.Holding);
        if (_lyrics is not null) DrawLyrics(ui, _lyrics, session.ChartTime);

        if (!active) return;
        _shell.InstrumentsBusy = true; // the guitars play the song here
        // Practice opens on its menu: what to repeat and how fast comes first.
        if (_first && _practice is not null)
        {
            _first = false;
            _shell.Screens.Push(new PauseScreen(_shell, this, ended: false));
            return;
        }
        _first = false;
        // A step back or on, where the run lets the player move (PlayRun.CanSeek); in practice inside the stretch that repeats.
        if (ui.Input.Take(NavAction.Left)) _run.Step(-1);
        if (ui.Input.Take(NavAction.Right)) _run.Step(1);
        if (ui.Input.KeyPressed(Key.V))
        {
            for (var k = 0; k < count; k++)
            {
                // Everyone's view steps on, each the views of what they play (who wants another one sets it in their profile).
                if (k >= app.Settings.Roster.Players.Count && k > 0) break;
                var profile = app.Settings.Roster.ProfileOf(k);
                var kind = Panels.InstrumentUi.ViewsFor(session.Parts[k].Chart, app.Settings.Roster.GearOf(k));
                app.Settings.Set(profile with { View = Panels.InstrumentUi.NextView(kind, profile.View) });
            }
        }

        if (ui.Input.KeyPressed(Key.Minus)) _run.StepSpeed(-1);
        if (ui.Input.KeyPressed(Key.Equals)) _run.StepSpeed(1);
        // The pointer: a click on the bar goes to that place in the song, a click on the views pauses; so does
        // choosing another window, unless the settings say otherwise (the song doesn't play on unseen).
        var seekBand = new RectF(0, BarHeight - SeekReach, ui.Width, SeekReach);
        _overSeek = _run.CanSeek && ui.Input.Device == NavDevice.Pointer && ui.Pointed(seekBand);
        var clicked = ui.Input.PointerPressed && ui.Pointed(area);
        // (In practice the jump stays in the stretch that repeats.)
        if (_overSeek && ui.Input.PointerPressed && session.Duration > 0) _run.Seek(ui.Pointer.X / ui.Width * session.Duration);
        if (ui.Back() || ui.Input.Take(NavAction.Confirm) || clicked || (ui.Input.FocusLost && app.Settings.Machine.PauseOnFocusLoss) || frame.Ended)
        {
            _run.Pause();
            _shell.Screens.Push(new PauseScreen(_shell, this, frame.Ended));
        }
    }

    private void DrawPlayer(Gui ui, Player p, SongPart part, RectF cell, double time, bool head)
    {
        var app = _shell.App;
        var top = head ? HeadHeight : 0;
        p.Views.Results = p.Detection.Results;
        p.ScoreInView = p.Views.Draw(ui, ui.Px(new RectF(cell.X, cell.Y + top, cell.W, cell.H - top)), part.Chart, time, Shown(p.Index), app.Settings.Roster.GearOf(p.Index));
        if (!head) return;

        // Whose view this is: the profile, the part, the tone, the score.
        var theme = ui.Theme;
        var strip = new RectF(cell.X, cell.Y, cell.W, HeadHeight);
        ui.Draw.Rect(ui.Px(strip), theme.Surface);
        ui.Draw.Rect(ui.Px(new RectF(strip.X, strip.Y, 4, strip.H)), theme.SeatColor(p.Index));
        var inner = strip.Inset(12, 0);
        ui.TextIn(inner with { W = inner.W * 0.3f }, p.Name, theme.Text, TextStyle.Small);
        ui.TextIn(new RectF(inner.X + inner.W * 0.3f, inner.Y, inner.W * 0.25f, inner.H), p.Part, theme.TextDim, TextStyle.Small);
        var tones = app.SongTones;
        if (tones.Current(p.Index).Length > 0)
            ui.TextIn(new RectF(inner.X + inner.W * 0.55f, inner.Y, inner.W * 0.2f, inner.H), tones.Current(p.Index), tones.Playing(p.Index) is null ? theme.TextDim : theme.Accent, TextStyle.Small);
        if (p.Detection.Listening)
        {
            Span<char> text = stackalloc char[48];
            text.TryWrite($"{p.Detection.Hits} / {p.Detection.Judged}   ×{p.Detection.Streak}", out var n);
            ui.TextIn(inner, text[..n], theme.Text, TextStyle.Small, Align.Right);
        }
    }

    /// <summary>The words, once for everyone: the line being sung, what was sung of it already in the brighter colour.</summary>
    private static void DrawLyrics(Gui ui, LyricLines lyrics, double time)
    {
        var theme = ui.Theme;
        var strip = new RectF(0, BarHeight, ui.Width, LyricsHeight);
        ui.Draw.Rect(ui.Px(strip), theme.Inset);
        var index = lyrics.At(time, out var sung);
        if (index < 0) return;
        var text = lyrics[index].Text;
        var width = Math.Min(strip.W - 2 * theme.Padding, ui.TextWidth(text) + 2);
        var line = new RectF((strip.W - width) / 2, strip.Y, width, strip.H);
        ui.TextIn(line, text, theme.TextDim);
        if (sung > 0) ui.TextIn(line, text.AsSpan(0, sung), theme.Text);
    }

    private void DrawBar(Gui ui, SongSession session, bool holding)
    {
        var theme = ui.Theme;
        var bar = new RectF(0, 0, ui.Width, BarHeight);
        ui.Draw.Rect(ui.Px(bar), theme.Surface);
        var inner = bar.Inset(theme.Padding, 0);
        var third = inner.W / 3;
        var single = _players.Length == 1 ? _players[0] : null;
        ui.TextIn(new RectF(inner.X, inner.Y + 4, third * 1.4f, 26), _title, theme.Text, TextStyle.Emphasis);
        if (_practice is { } practice)
        {
            var now = (practice.From, practice.To, practice.Speed, practice.Loop);
            if (now != _practiceOf)
            {
                _practiceOf = now;
                int a = practice.First, b = practice.Last;
                var what = !practice.Loop ? _shell.T("practice.whole") : a == b ? practice.Sections[a].Name : $"{practice.Sections[a].Name} → {practice.Sections[b].Name}";
                _practiceLine = _shell.T("practice.line", ("what", what), ("speed", practice.Speed));
            }
            ui.TextIn(new RectF(inner.X, inner.Y + 28, third * 1.4f, 18), _practiceLine, theme.Accent, TextStyle.Small);
        }
        else if (single is not null)
        {
            // The part and, named as one, the chart's tone ("Lead · tone: lead"); the accent colour while a tone
            // of the library plays for it.
            var tones = _shell.App.SongTones;
            var tone = tones.Current();
            if (!ReferenceEquals(tone, _toneOf))
            {
                _toneOf = tone;
                _toneLine = tone.Length > 0 ? _shell.T("play.part.tone", ("part", single.Part), ("tone", tone)) : single.Part;
            }
            ui.TextIn(new RectF(inner.X, inner.Y + 28, third * 1.4f, 18), _toneLine, tone.Length > 0 && tones.Playing() is not null ? theme.Accent : theme.TextDim, TextStyle.Small);
        }

        Span<char> text = stackalloc char[64];
        double position = Math.Max(0, session.AudioTime), duration = session.Duration;
        text.TryWrite($"{new ClockTime(position)} / {new ClockTime(duration)}", out var n);
        ui.TextIn(new RectF(inner.Right - 160, inner.Y + 4, 160, 26), text[..n], theme.Text, TextStyle.Body, Align.Right);
        ui.KeyHints(new RectF(inner.Right - 620, inner.Y + 27, 620, 18), _run.CanSeek ? _keysSeek : _keys);

        var middle = new RectF(inner.X + third * 1.4f, inner.Y, inner.W - third * 1.4f - 170, 30);
        if (!session.EngineRunning && session.HasAudio)
        {
            ui.TextIn(middle, _shell.T("play.audio.off"), theme.Warn, TextStyle.Small, Align.Center);
        }
        else if (holding)
        {
            ui.TextIn(middle, _shell.T("practice.waiting"), theme.Warn, TextStyle.Body, Align.Center);
        }
        else if (single is { Detection.Listening: true, ScoreInView: false })
        {
            text.TryWrite($"{single.Detection.Hits} / {single.Detection.Judged} {_shell.T("play.hits")}   {_shell.T("play.streak")} {single.Detection.Streak}", out n);
            ui.TextIn(middle, text[..n], theme.Text, TextStyle.Body, Align.Center);
        }
        var recording = _shell.App.Recording.IsRecording;
        foreach (var p in _players) recording |= p.Detection.RecordingTake;
        if (recording) ui.TextIn(middle with { W = middle.W - 8 }, _shell.T("play.take"), theme.Bad, TextStyle.Small, Align.Right);

        // Progress along the bottom edge of the bar; in practice the stretch that repeats is marked.
        // (Thicker under the pointer: it can be clicked to go there.)
        var thick = _overSeek ? 7 : 3;
        var line = new RectF(0, BarHeight - thick, ui.Width, thick);
        ui.Draw.Rect(ui.Px(line), theme.Inset);
        if (duration <= 0) return;
        if (session.Loop is { } loop)
        {
            var offset = session.Song?.Audio?.Offset ?? 0;
            float from = (float)Math.Clamp((loop.Start + offset) / duration, 0, 1), to = (float)Math.Clamp((loop.End + offset) / duration, 0, 1);
            ui.Draw.Rect(ui.Px(new RectF(line.W * from, line.Y - 2, line.W * (to - from), 5)), theme.Control);
        }
        ui.Draw.Rect(ui.Px(line with { W = line.W * (float)Math.Clamp(position / duration, 0, 1) }), theme.Accent);
    }
}
