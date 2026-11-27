using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Ui;
using Fretbuzz.Views;

namespace Fretbuzz.App.Screens;

/// <summary>What practice mode repeats and how fast (docs/flows.md): sections of the chart, from one to another.</summary>
internal sealed class Practice
{
    /// <param name="part">The first player's part: its sections (<see cref="Song.SectionsOf"/>).</param>
    /// <param name="progress">How the first player has done on the part before: shown per section.</param>
    public Practice(Song song, Track? part, PartProgress? progress = null)
    {
        var sections = song.SectionsOf(part);
        Sections = sections.Count > 0 ? sections : [new Section("Song", 0, song.Length)];
        // The first block reaches back to the song's top: what sounds before the first marker belongs to it.
        Blocks = [.. Sections.Select((s, k) => new StripBlock(s.Name, k == 0 ? 0 : (float)s.Start, (float)s.End,
            progress?.Sections.GetValueOrDefault(ProgressStore.SectionKey(s)) is { } done ? (float)done.Best : -1))];
        To = Sections.Count - 1;
    }

    public IReadOnlyList<Section> Sections { get; }
    /// <summary>The sections as the practice menu's strip shows them, with the first player's best of each.</summary>
    public StripBlock[] Blocks { get; }
    /// <summary>The stretch: sections <see cref="From"/> to <see cref="To"/>; the whole song at first.</summary>
    public int From, To;
    /// <summary>Which end of the stretch the strip's Left and Right move (0: the start, 1: the end).</summary>
    public int Handle;
    public bool Loop = true;
    /// <summary>A missed note stops the song until it is played.</summary>
    public bool Wait;
    /// <summary>A round played well (see <see cref="SpeedUpAccuracy"/>) makes the next one faster.</summary>
    public bool SpeedUp;
    public const double SpeedUpAccuracy = 0.9;
    public const float SpeedStep = 5;
    /// <summary>Percent of the recorded speed.</summary>
    public float Speed = 100;

    /// <summary>
    /// Where the stretch starts. From the first section on it is the song's very top: charts mark their first section
    /// at the first note, and a run of the whole song must not skip what the band plays before it.
    /// </summary>
    public double Start => Math.Min(From, To) == 0 ? Math.Min(0, Sections[0].Start) : Sections[Math.Min(From, To)].Start;
    public double End => Sections[Math.Max(From, To)].End;

    /// <summary>Puts the choice on the session.</summary>
    public void Apply(SongSession session)
    {
        session.Speed = Speed / 100;
        session.Loop = Loop ? (Start, End) : null;
    }
}

/// <summary>
/// Playing a song (docs/flows.md): a view per seat, side by side or in a grid, each with the highway and/or the tab
/// of that player's part; one bar on top for everyone with the song, the time and the progress. Back or Confirm
/// pauses (<see cref="PauseScreen"/>). In practice mode a stretch of the song repeats at a chosen speed. Nothing here
/// allocates per frame.
/// </summary>
internal sealed class PlayScreen : IScreen
{
    private const float BarHeight = 52, HeadHeight = 26, LyricsHeight = 34;
    private static readonly int Modes = Enum.GetValues<ViewMode>().Length;

    /// <summary>One player's part of the screen.</summary>
    internal sealed class Player(ShellContext shell, int index) : IDisposable
    {
        public readonly int Index = index;
        public readonly RenderTarget HighwayTarget = new(shell.Window.Renderer, samples: 4), TabTarget = new(shell.Window.Renderer, samples: 4);
        public readonly HighwayView Highway = new(shell.Window.Renderer, shell.Font) { ShowSongInfo = false }; // the bar says the part and the time
        public readonly TabView Tab = new(shell.Window.Renderer, shell.Font);
        public readonly PlayDetection Detection = new(shell.App.Engine.Engine, shell.App.Session, () => shell.App.Engine.Status,
            shell.App.Settings.Session, shell.App.Settings.Player(index), index);
        public string Name = "", Part = "";

        public void Dispose()
        {
            Detection.Dispose();
            Highway.Dispose();
            Tab.Dispose();
            HighwayTarget.Dispose();
            TabTarget.Dispose();
        }
    }

    private readonly ShellContext _shell;
    private readonly Player[] _players;
    private readonly string _title, _hint;
    private readonly Practice? _practice;
    private readonly LyricLines? _lyrics;
    private string _practiceLine = "";
    private (int, int, float, bool) _practiceOf = (-1, -1, 0, false);
    private bool _started, _first = true, _wasHolding;
    private double _lastChartTime = double.NaN;
    private readonly int[] _roundHits = new int[EngineAbi.MaxInputs], _roundJudged = new int[EngineAbi.MaxInputs];

    public PlayScreen(ShellContext shell, bool practice = false)
    {
        _shell = shell;
        var app = shell.App;
        var session = app.Session;
        _players = new Player[Math.Clamp(session.Parts.Count, 1, EngineAbi.MaxInputs)];
        for (var k = 0; k < _players.Length; k++)
        {
            _players[k] = new Player(shell, k)
            {
                Name = k < app.Settings.Players.Count ? app.Settings.Players[k].Name : "",
                Part = k < session.Parts.Count ? session.Parts[k].Track.Name : "",
            };
        }
        var entry = session.Entry;
        if (session.Song is { Lyrics.Count: > 0 } sung) _lyrics = new LyricLines(sung.Lyrics);
        if (practice && session.Song is { } song)
        {
            var progress = entry is not null && app.Settings.Players.Count > 0 && session.Parts.Count > 0
                ? app.Progress.Of(app.Settings.Players[0].Id, SongTones.Key(entry, session.Parts[0].Track)) : null;
            _practice = new Practice(song, session.Parts.Count > 0 ? session.Parts[0].Track : null, progress);
        }
        _title = entry is null ? "" : entry.Artist.Length > 0 ? $"{entry.Artist} – {entry.Title}" : entry.Title;
        _hint = $"Esc: {shell.T("play.hint.pause")}   Left / Right: {shell.T("play.hint.seek")}   V: {shell.T("play.hint.view")}"
            + (practice ? $"   - / +: {shell.T("play.hint.speed")}" : "");
    }

    public IReadOnlyList<Player> Players => _players;
    public Practice? Practice => _practice;

    public void Enter()
    {
        var app = _shell.App;
        var session = app.Session;
        app.Settings.SeatsFrozen = true; // plugging and unplugging mid-song must not restart the audio
        if (_practice is null)
        {
            session.Speed = 1;
            session.Loop = null;
            session.Clock?.Play();
        }
        else
        {
            _practice.Apply(session);
            if (_practice.Loop) session.SeekChart(_practice.Start - SongSession.LoopLeadIn); // ready at the start of the stretch
        }
        // Tones the charts name that have no tone of the library yet: say where to choose them.
        if (session.Entry is not { } entry) return;
        var open = 0;
        foreach (var part in session.Parts) open += app.SongTones.Unassigned(SongTones.Key(entry, part.Track), part.Track.ToneNames);
        if (open > 0) _shell.Ui.Toast($"{open} {_shell.T("play.tones.open")}", ToastKind.Info, 6);
    }

    public void Leave()
    {
        var app = _shell.App;
        // What everyone played goes into their progress.
        if (app.Session is { Song: { } song, Entry: { } entry } session)
            foreach (var p in _players)
                if (p.Index < app.Settings.Players.Count && p.Index < session.Parts.Count && p.Detection.Results is { } results)
                    app.Progress.Record(app.Settings.Players[p.Index].Id, SongTones.Key(entry, session.Parts[p.Index].Track), song, results, DateTime.Now);
        foreach (var p in _players)
        {
            var recording = p.Detection.RecordingTake;
            p.Detection.StopTake();
            if (recording && p.Detection.LastTake is { } saved) _shell.Ui.Toast($"{_shell.T("pause.take.saved")} {saved}", ToastKind.Good, 8);
            p.Dispose();
        }
        app.Session.Clock?.Pause();
        app.SongTones.Release(); // back to the gears' own tones in the menus
        app.Session.Speed = 1;
        app.Session.Close();
        app.Settings.SeatsFrozen = false;
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        var app = _shell.App;
        var session = app.Session;
        if (session.Song is null || session.Clock is not { } clock || session.Parts.Count == 0)
        {
            if (active) _shell.Screens.Pop(); // no song is open
            return;
        }
        session.Update();
        var time = session.ViewTime;

        // The views, in pixels, under the bar: one, two side by side, or a grid.
        var top = BarHeight + (_lyrics is null ? 0 : LyricsHeight);
        var area = new RectF(0, top, ui.Width, ui.Height - top);
        var count = Math.Min(_players.Length, session.Parts.Count);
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

        // Practice: a missed note holds the song until it is played; then it goes on by itself.
        var holding = false;
        for (var k = 0; k < count; k++)
        {
            _players[k].Detection.WaitForNotes = _practice is { Wait: true };
            holding |= _players[k].Detection.Holding;
        }
        if (_wasHolding && !holding && active) clock.Play();
        _wasHolding = holding;
        if (_practice is not null) SpeedUp(session, count);

        DrawBar(ui, session, holding);
        if (_lyrics is not null) DrawLyrics(ui, _lyrics, session.ChartTime);

        var playing = clock.IsPlaying;
        _started |= playing;
        if (!active) return;
        _shell.GuitarBusy = true; // the guitars play the song here
        // Practice opens on its menu: what to repeat and how fast comes first.
        if (_first && _practice is not null)
        {
            _first = false;
            _shell.Screens.Push(new PauseScreen(_shell, this, ended: false));
            return;
        }
        _first = false;
        // A step back or on; in practice it stays inside the stretch that repeats.
        if (ui.Input.Take(NavAction.Left)) session.Seek(session.AudioTime - 5);
        if (ui.Input.Take(NavAction.Right)) session.Seek(session.AudioTime + 5);
        if (ui.Input.KeyPressed(Key.V))
            for (var k = 0; k < count; k++)
            {
                // Everyone's view steps on (who wants another one sets it in their profile).
                if (k >= app.Settings.Players.Count && k > 0) break;
                var profile = app.Settings.ProfileOf(k);
                app.Settings.Set(profile with { View = profile.View with { Mode = (ViewMode)(((int)profile.View.Mode + 1) % Modes) } });
            }
        if (_practice is { } practice)
        {
            var speed = practice.Speed;
            if (ui.Input.KeyPressed(Key.Minus)) speed = Math.Max(50, speed - 5);
            if (ui.Input.KeyPressed(Key.Equals)) speed = Math.Min(100, speed + 5);
            if (speed != practice.Speed)
            {
                practice.Speed = speed;
                practice.Apply(session);
            }
        }
        var ended = _started && !playing && session.Duration > 0 && session.AudioTime >= session.Duration - 0.05;
        if (ui.Back() || ui.Input.Take(NavAction.Confirm) || ended)
        {
            clock.Pause();
            _started = false;
            _shell.Screens.Push(new PauseScreen(_shell, this, ended));
        }
    }

    /// <summary>
    /// Practice: when a round of the repeating stretch ends and everyone listening played it well, the next round is
    /// a step faster.
    /// </summary>
    private void SpeedUp(SongSession session, int count)
    {
        var time = session.ChartTime;
        var last = _lastChartTime;
        _lastChartTime = session.Clock is { IsPlaying: true } ? time : double.NaN;
        if (session.Loop is not { } loop || double.IsNaN(last) || !(last >= loop.End - 0.5 && time < last - 1)) return;
        var practice = _practice!;
        var good = true;
        var anyone = false;
        for (var k = 0; k < count; k++)
        {
            var d = _players[k].Detection;
            int hits = d.Hits - _roundHits[k], judged = d.Judged - _roundJudged[k];
            (_roundHits[k], _roundJudged[k]) = (d.Hits, d.Judged);
            if (!d.Listening) continue;
            anyone |= judged >= 4;
            good &= judged < 4 || hits >= judged * Practice.SpeedUpAccuracy;
        }
        if (!practice.SpeedUp || !anyone || !good || practice.Speed >= 100) return;
        practice.Speed = Math.Min(100, practice.Speed + Practice.SpeedStep);
        practice.Apply(session);
        _shell.Ui.Toast($"{_shell.T("practice.faster")} {practice.Speed:0} %", ToastKind.Good, 3);
    }

    private void DrawPlayer(Ui.Ui ui, Player p, SongPart part, RectF cell, double time, bool head)
    {
        var app = _shell.App;
        var profile = app.Settings.ProfileOf(p.Index);
        var view = profile.View;
        var palette = profile.ColorBlindStrings ? StringPalette.ColorBlind : StringPalette.Standard;
        p.Detection.Update();
        p.Highway.Settings = p.Tab.Settings = view;
        p.Highway.Palette = p.Tab.Palette = palette;
        p.Highway.Results = p.Tab.Results = p.Detection.Results;

        var top = head ? HeadHeight : 0;
        var area = ui.Px(new RectF(cell.X, cell.Y + top, cell.W, cell.H - top));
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
            p.Highway.Draw(p.HighwayTarget, (int)highway.W, (int)highway.H, part.Chart, time);
            ui.Draw.Image(p.HighwayTarget.Texture, highway, Vector4.One);
        }
        if (tab.H >= 16)
        {
            p.Tab.Draw(p.TabTarget, (int)tab.W, (int)tab.H, part.Chart, time, view.Mode == ViewMode.TechnicalTab);
            ui.Draw.Image(p.TabTarget.Texture, tab, Vector4.One);
        }
        if (!head) return;

        // Whose view this is: the profile, the part, the tone, the score.
        var theme = ui.Theme;
        var strip = new RectF(cell.X, cell.Y, cell.W, HeadHeight);
        ui.Draw.Rect(ui.Px(strip), theme.Surface);
        ui.Draw.Rect(ui.Px(new RectF(strip.X, strip.Y, 4, strip.H)), theme.Strings.Color(p.Index, EngineAbi.MaxInputs));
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
    private static void DrawLyrics(Ui.Ui ui, LyricLines lyrics, double time)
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

    private void DrawBar(Ui.Ui ui, SongSession session, bool holding)
    {
        var theme = ui.Theme;
        var bar = new RectF(0, 0, ui.Width, BarHeight);
        ui.Draw.Rect(ui.Px(bar), theme.Surface);
        var inner = bar.Inset(theme.Padding, 0);
        var third = inner.W / 3;
        var single = _players.Length == 1 ? _players[0] : null;
        ui.TextIn(new RectF(inner.X, inner.Y + 4, third * 1.4f, 26), _title, theme.Text);
        if (_practice is { } practice)
        {
            var now = (practice.From, practice.To, practice.Speed, practice.Loop);
            if (now != _practiceOf)
            {
                _practiceOf = now;
                int a = Math.Min(practice.From, practice.To), b = Math.Max(practice.From, practice.To);
                var what = !practice.Loop ? _shell.T("practice.whole") : a == b ? practice.Sections[a].Name : $"{practice.Sections[a].Name} → {practice.Sections[b].Name}";
                _practiceLine = $"{_shell.T("practice.title")} · {what} · {practice.Speed:0} %";
            }
            ui.TextIn(new RectF(inner.X, inner.Y + 28, third * 1.4f, 18), _practiceLine, theme.Accent, TextStyle.Small);
        }
        else if (single is not null)
        {
            ui.TextIn(new RectF(inner.X, inner.Y + 28, 150, 18), single.Part, theme.TextDim, TextStyle.Small);
            // The chart's tone, in the accent colour while a tone of the library plays for it.
            var tones = _shell.App.SongTones;
            if (tones.Current().Length > 0)
                ui.TextIn(new RectF(inner.X + 160, inner.Y + 28, third * 1.4f - 160, 18), tones.Current(), tones.Playing() is null ? theme.TextDim : theme.Accent, TextStyle.Small);
        }

        Span<char> text = stackalloc char[64];
        double position = Math.Max(0, session.AudioTime), duration = session.Duration;
        text.TryWrite($"{(int)position / 60}:{(int)position % 60:00} / {(int)duration / 60}:{(int)duration % 60:00}", out var n);
        ui.TextIn(new RectF(inner.Right - 160, inner.Y + 4, 160, 26), text[..n], theme.Text, TextStyle.Body, Align.Right);
        ui.TextIn(new RectF(inner.Right - 620, inner.Y + 28, 620, 18), _hint, theme.TextDim, TextStyle.Small, Align.Right);

        var middle = new RectF(inner.X + third * 1.4f, inner.Y, inner.W - third * 1.4f - 170, 30);
        if (!session.EngineRunning && session.HasAudio) ui.TextIn(middle, _shell.T("play.audio.off"), theme.Warn, TextStyle.Small, Align.Center);
        else if (holding) ui.TextIn(middle, _shell.T("practice.waiting"), theme.Warn, TextStyle.Body, Align.Center);
        else if (single is { Detection.Listening: true })
        {
            text.TryWrite($"{single.Detection.Hits} / {single.Detection.Judged} {_shell.T("play.hits")}   {_shell.T("play.streak")} {single.Detection.Streak}", out n);
            ui.TextIn(middle, text[..n], theme.Text, TextStyle.Body, Align.Center);
        }
        var recording = _shell.App.Recording.IsRecording;
        foreach (var p in _players) recording |= p.Detection.RecordingTake;
        if (recording) ui.TextIn(middle with { W = middle.W - 8 }, _shell.T("play.take"), theme.Bad, TextStyle.Small, Align.Right);

        // Progress along the bottom edge of the bar; in practice the stretch that repeats is marked.
        var line = new RectF(0, BarHeight - 3, ui.Width, 3);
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
