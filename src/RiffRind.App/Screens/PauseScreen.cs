using System.Numerics;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The pause menu over the Play screen, also shown when the song has ended. From the top: the song's sections, where
/// it is and every player's score so far; resume, restart and practice from here; then two groups, what belongs to
/// this song (its tones, what it is made of, recording) and the sound and the app (volume, tuner, settings). Nothing
/// is folded away. In practice mode the sections are what repeats, with how fast below them.
/// </summary>
internal sealed class PauseScreen(ShellContext shell, PlayScreen play, bool ended) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "pause.resume"),
    ];

    private readonly string _start = $"{shell.T(play.Practice is null ? "pause.resume" : "practice.start")}##resume";
    /// <summary>The song and, with one player, the part they play.</summary>
    private readonly string _song = shell.App.Session switch
    {
        { Song: { } song, Parts: [var only] } => shell.T("pause.song.part", ("song", song.Info.Title), ("part", only.Part.Name)),
        { Song: { } song } => song.Info.Title,
        _ => "",
    };
    /// <summary>
    /// The sections as the strip shows them. Practice: with the first player's best of each. Playing: with how each
    /// went so far (several players: unmarked, one strip can't say it for all).
    /// </summary>
    private readonly StripBlock[] _blocks = play.Practice is { } p
        ? [.. p.Sections.Select((s, k) => new StripBlock(s.Name, (float)p.StartOf(k), (float)s.End, MarkOf(p.GradeOf(k))))]
        : play.Players.Count == 1 && play.Run.SectionResults(0) is { Count: > 0 } results
            ? BlocksOf(results)
            : [.. play.Run.Sections.Select(s => new StripBlock(s.Name, (float)s.Start, (float)s.End))];
    /// <summary>The song is at its end: there is nothing to resume until the player seeks back.</summary>
    private bool _ended = ended;

    /// <summary>How high the panel has to be for all of it to show, by the last frame.</summary>
    private float _needs = 560;

    public bool DrawsOver => true;

    private static StripBlock[] BlocksOf(IReadOnlyList<SectionResult> results) =>
        [.. results.Select(s => new StripBlock(s.Section.Name, (float)s.Section.Start, (float)s.Section.End, MarkOf(s.Grade)))];

    private static StripMark MarkOf(BestGrade grade) => grade switch
    {
        BestGrade.Good => StripMark.Good,
        BestGrade.Fair => StripMark.Warn,
        BestGrade.Poor => StripMark.Bad,
        _ => StripMark.None,
    };

    public void Draw(Gui ui, bool active)
    {
        var app = shell.App;
        var session = app.Session;
        var clock = session.Clock;
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(ui.Screen), theme.Scrim);

        var tones = false;
        foreach (var part in session.Parts) tones |= part.Part.ToneNames.Count > 0;
        var duration = session.Duration;
        var players = play.Players;
        var first = players[0].Detection;
        var take = (shell.App.Settings.Machine.DeveloperTools || first.RecordingTake) && first.CanRecordTake && (first.Listening || first.RecordingTake); // (keys report notes: nothing to record)
        var practice = play.Practice;
        // The song's end shows how it went (not practice: its rounds are marked on the strip).
        var result = _ended && practice is null ? _result ??= Result() : null;
        if (!_ended) _result = null; // (the player went back into the song: the end comes again)
        var width = Math.Min(760, ui.Width - 48);
        var height = Math.Min(ui.Content.H - 16, _needs);
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Content.H - height) / 2, width, height), frame: true);
        ui.Label(shell.T(_ended ? "pause.ended" : practice is not null ? "practice.title" : "pause.title"), TextStyle.Heading, align: Align.Center);
        Span<char> text = stackalloc char[128];
        if (result is not null) DrawResult(ui, result);
        if (practice is null && result is null)
        {
            // Which song, how far it is, and its sections.
            var line = ui.Reserve(SongLineHeight);
            text.TryWrite($"{new ClockTime(session.AudioTime)} / {new ClockTime(duration)}", out var t);
            var time = ui.TextWidth(text[..t]) + theme.Gap;
            ui.TextIn(line with { W = line.W - time }, _song, theme.Text);
            ui.TextIn(line, text[..t], theme.TextDim, align: Align.Right);
            ui.SectionBar(_blocks, (float)session.ChartTime);
        }
        foreach (var p in players)
        {
            var d = p.Detection;
            if (d.Judged == 0 || result is not null) continue;
            // The score so far: notes, how early or late on average, techniques. A stretch that repeats: this round's
            // (while the song waits for the notes there are no rounds to speak of, the wrong attacks count).
            var round = practice is { Loop: true, Wait: false } ? d.Results!.Score(practice.Start, practice.End) : new NoteScore(d.Hits, d.Judged);
            if (round.Judged == 0) continue;
            var n = 0;
            if (players.Count > 1 && text.TryWrite($"{p.Name}:  ", out var name)) n = name;
            int more;
            if (practice is { Loop: true, Wait: false })
            {
                var words = shell.T("pause.round", ("hits", round.Hits), ("judged", round.Judged), ("percent", round.Accuracy * 100));
                if (text[n..].TryWrite($"{words}", out more)) n += more;
            }
            else if (text[n..].TryWrite($"{round.Hits} / {round.Judged} {shell.T("play.hits")} ({100 * round.Accuracy:0} %)", out more))
            {
                n += more;
            }
            if (!double.IsNaN(d.MeanTiming) && text[n..].TryWrite($"  ·  {d.MeanTiming * 1000:+0;-0} ms", out more)) n += more;
            if (d.Results is { TechniquesJudged: > 0 } r && text[n..].TryWrite($"  ·  {shell.T("pause.techniques")} {r.TechniquesHit} / {r.TechniquesJudged}", out more)) n += more;
            ui.Label(text[..n], TextStyle.Small, dim: true, align: Align.Center);
        }
        ui.Space(theme.Gap);
        var view = ui.Remaining;
        ui.BeginScroll("pause", view);
        var resume = false;
        if (practice is not null)
        {
            // What repeats: the song's sections as one bar. Only a new stretch moves the song; speed and the rest don't.
            ui.Label(shell.T("practice.what"), TextStyle.Small, dim: true);
            ui.BeginDisabled(!practice.Loop);
            var position = (float)(session.ChartTime);
            var stretch = ui.SectionStrip("sections", _blocks, ref practice.From, ref practice.To, ref practice.Handle, position);
            ui.EndDisabled();
            // How it repeats on the left, how it goes by on the right.
            ui.BeginColumn(0, 2);
            var loop = ui.Toggle(shell.T("practice.loop"), ref practice.Loop);
            ui.BeginDisabled(!practice.Loop);
            ui.Toggle(shell.T("practice.speedup"), ref practice.SpeedUp);
            ui.BeginDisabled(practice.Whole);
            if (ui.Button(shell.T("practice.all")))
            {
                practice.All();
                stretch = true;
            }
            ui.EndDisabled();
            ui.EndDisabled();
            ui.EndColumn();
            ui.BeginColumn(1, 2);
            if (ui.Slider(shell.T("practice.speed"), ref practice.Speed, Practice.MinSpeed, Practice.MaxSpeed, Practice.SpeedStep, "0", " %")) practice.Apply(session);
            ui.Toggle(shell.T("practice.wait"), ref practice.Wait);
            DrawPosition(ui);
            ui.EndColumn();
            ui.EndColumns();
            if (stretch || loop)
            {
                practice.Apply(session);
                if (practice.Loop) session.SeekChart(practice.Start - SongSession.LoopLeadIn);
                _ended = false;
            }
            ui.Space(theme.Gap);
        }
        if (play.NotesHidden && ui.Button(shell.T("pause.shownotes")))
        {
            play.ShowNotes();
            resume = !_ended;
        }
        if (practice is null) DrawPosition(ui);
        // Going on, starting over and, from playing, practicing: the place the song is at, or at its end the section
        // that went worst.
        var next = practice is null ? PracticeNext() : null;
        Span<float> deeds = stackalloc float[3];
        var count = 0;
        if (!_ended) deeds[count++] = -GoOnShare;
        deeds[count++] = _ended ? -GoOnShare : -1;
        if (next is not null) deeds[count++] = -PracticeShare;
        ui.BeginRow(deeds[..count]);
        ui.FocusByDefault();
        if (!_ended) resume |= ui.Button(_start, primary: true);
        var again = ui.Button(shell.T(_ended ? "pause.again" : "pause.restart"), primary: _ended);
        var practiceIt = next is not null && ui.Button(next.Value.Label);
        ui.EndRow();
        if (again)
        {
            play.Run.Again();
            shell.Screens.Pop();
        }
        else if (practiceIt)
        {
            OpenPractice(next!.Value.Section);
            again = true; // (both screens are gone)
        }
        ui.Space(theme.Gap);
        ui.BeginColumn(0, 2);
        DrawSong(ui, tones, take);
        ui.EndColumn();
        ui.BeginColumn(1, 2);
        DrawApp(ui);
        ui.EndColumn();
        ui.EndColumns();
        ui.BeginActions();
        if (ui.Button(shell.T("pause.leave"))) shell.Screens.Pop(RunScreens);
        ui.EndActions();
        _needs = MathF.Ceiling(height - view + ui.EndScroll());
        ui.EndPanel();
        ui.HintBar(Hints);
        if (again) return;
        if (active && !_ended && ui.Back()) resume = true;
        if (!resume) return;
        play.Run.Resume();
        shell.Screens.Pop();
    }

    private (int Section, string Label)? _next;

    /// <summary>What to practice from here, worded once: the section the song stands in, at its end the weakest one (null: all went well).</summary>
    private (int Section, string Label)? PracticeNext()
    {
        var sections = play.Run.Sections;
        if (sections.Count == 0) return null;
        int section;
        if (!_ended) section = play.Run.SectionNow();
        else if (_weakest is { } weakest) section = weakest;
        else return null;
        if (_next?.Section != section || _nextEnded != _ended)
        {
            _next = (section, shell.T(_ended ? "pause.practice.weakest" : "pause.practice.here", ("section", sections[section].Name), ("time", new ClockTime(sections[section].Start))) + "###practice");
            _nextEnded = _ended;
        }
        return _next;
    }
    private bool _nextEnded;
    /// <summary>At the song's end: the first player's section to practice first.</summary>
    private int? _weakest;

    /// <summary>Leaves the run and opens the same song and parts for practice on <paramref name="section"/>.</summary>
    private void OpenPractice(int section)
    {
        var session = shell.App.Session;
        if (session is not { Song: { } song, Entry: { } entry }) return;
        string?[] parts = [.. session.Parts.Select(p => p.Part.Name)];
        shell.Screens.Pop(RunScreens); // what was played is kept (PlayRun.End)
        shell.Practice(entry, song, parts, section);
    }

    /// <summary>How one player's song went, worded once when the song ends.</summary>
    private sealed record PlayerResult(string Name, string Percent, string Word, BestGrade Grade, (string Name, string Value)[] Facts, StripBlock[] Sections);

    private PlayerResult[]? _result;
    /// <summary>How much wider "Resume" is than "Restart" beside it.</summary>
    private const float GoOnShare = 2;
    /// <summary>How much wider "Practice from here", which names its section, is than "Restart".</summary>
    private const float PracticeShare = 2.4f;
    private const float SongLineHeight = 26;
    /// <summary>The screens a run takes up: this menu and the Play screen.</summary>
    private const int RunScreens = 2;
    private const float FactHeight = 54;
    /// <summary>Notes, streak, timing, techniques, the best before.</summary>
    private const int MaxFacts = 5;

    /// <summary>Every player who was judged: the share of the notes hit, a word for it (<see cref="Practice.Grade"/>), and the facts under it.</summary>
    private PlayerResult[] Result()
    {
        var app = shell.App;
        var made = new List<PlayerResult>();
        _weakest = SectionResult.Weakest(play.Run.SectionResults(0))?.Index;
        foreach (var p in play.Players)
        {
            var d = p.Detection;
            if (d.Judged == 0 || d.Results is not { } r) continue;
            var grade = Practice.Grade(r.Accuracy);
            var facts = new List<(string, string)>
            {
                (shell.T("pause.result.notes"), shell.T("pause.result.notes.of", ("hits", r.Hits), ("judged", r.Judged))),
                (shell.T("pause.result.streak"), $"{r.BestStreak}"),
            };
            if (!double.IsNaN(d.MeanTiming))
            {
                var ms = d.MeanTiming * 1000;
                facts.Add((shell.T("pause.result.timing"), shell.T(Math.Abs(ms) < OnTimeMs ? "pause.result.ontime" : ms > 0 ? "pause.result.late" : "pause.result.early", ("ms", Math.Abs(ms)))));
            }
            if (r.TechniquesJudged > 0) facts.Add((shell.T("pause.techniques"), shell.T("pause.result.notes.of", ("hits", r.TechniquesHit), ("judged", r.TechniquesJudged))));
            // The best before this time (this one is recorded when the song is left).
            if (p.Index < app.Settings.Roster.Players.Count && p.Index < app.Session.Parts.Count && app.Session.Entry is { } entry
                && app.Progress.Of(app.Settings.Roster.Players[p.Index].Id, PartKey.Of(entry, app.Session.Parts[p.Index].Part)) is { Plays: > 0 } before)
            {
                facts.Add((shell.T("pause.result.before"), shell.T("pause.result.percent", ("percent", before.Best * 100))));
            }

            made.Add(new PlayerResult(play.Players.Count > 1 ? p.Name : "", shell.T("pause.result.percent", ("percent", r.Accuracy * 100)),
                shell.T(grade switch { BestGrade.Good => "pause.result.good", BestGrade.Fair => "pause.result.fair", _ => "pause.result.poor" }), grade, [.. facts],
                BlocksOf(play.Run.SectionResults(p.Index))));
        }
        return [.. made];
    }
    /// <summary>A mean timing closer to the beat than this (ms) is worded as on the beat.</summary>
    private const double OnTimeMs = 5;

    /// <summary>With more players than this their sections are left out: the results fill the panel.</summary>
    private const int StripsFor = 2;

    private static void DrawResult(Gui ui, PlayerResult[] result)
    {
        var theme = ui.Theme;
        Span<float> widths = stackalloc float[MaxFacts];
        widths.Clear();
        foreach (var p in result)
        {
            if (p.Name.Length > 0) ui.Label(p.Name, TextStyle.Small, dim: true, align: Align.Center);
            var color = p.Grade switch { BestGrade.Good => theme.Good, BestGrade.Fair => theme.Warn, _ => theme.Text };
            ui.TextIn(ui.Reserve(theme.TitleSize * 1.5f), p.Percent, color, TextStyle.Title, Align.Center);
            ui.Label(p.Word, align: Align.Center);
            ui.BeginRow(widths[..Math.Min(MaxFacts, p.Facts.Length)], FactHeight);
            foreach (var (name, value) in p.Facts) ui.Fact(name, value);
            ui.EndRow();
            if (result.Length <= StripsFor) ui.SectionBar(p.Sections);
        }
    }

    /// <summary>Anywhere in the song (in practice: in the stretch that repeats), where seeking is allowed: the views behind the menu follow.</summary>
    private void DrawPosition(Gui ui)
    {
        var session = shell.App.Session;
        var duration = session.Duration;
        if (session.Clock is null || duration <= 0 || !play.Run.CanSeek) return;
        var (from, to) = session.SeekRange;
        var position = (float)Math.Clamp(session.AudioTime, from, to);
        Span<char> text = stackalloc char[32];
        text.TryWrite($"{new ClockTime(position)} / {new ClockTime(duration)}", out var n);
        if (!ui.Slider(shell.T("pause.position"), ref position, (float)from, (float)to, 1, 5, text[..n])) return;
        play.Run.Seek(position);
        _ended = position >= duration - 1; // back from the end there is something to resume again
    }

    /// <summary>What belongs to this song: its tones, what it is made of, recording what is played to it.</summary>
    private void DrawSong(Gui ui, bool tones, bool take)
    {
        var app = shell.App;
        var session = app.Session;
        ui.BeginGroup(shell.T("songs.group"));
        if (tones && ui.LinkRow(shell.T("pause.tones"))) shell.Screens.Push(new SongTonesScreen(shell));
        if (session.Song is { } playing && session.Entry is { } entry && ui.LinkRow(shell.T("songs.details")))
            shell.Screens.Push(new SongPageScreen(shell, entry, playing, RunScreens));
        // What is played, into files (DI, processed or both: Settings).
        var recording = app.Recording;
        var records = recording.IsRecording;
        ui.BeginDisabled(!records && (!app.Engine.IsRunning || app.Settings.Roster.Seats.Count == 0));
        if (ui.Toggle(shell.T("pause.record"), ref records))
        {
            if (!records)
            {
                recording.Stop();
                if (recording.Last is { } last) ui.Toast(shell.T("pause.record.saved", ("files", string.Join(", ", last.Files.Select(Path.GetFileName)))), ToastKind.Good, 8);
            }
            else if (recording.Start())
            {
                ui.Toast(shell.T("pause.record.running"), ToastKind.Info, 5);
            }
            if (recording.Problem is { } problem) ui.Toast(shell.Say(problem), ToastKind.Warning, 8);
        }
        ui.EndDisabled();
        if (take) DrawTake(ui, play.Players[0].Detection);
        ui.EndGroup();
    }

    /// <summary>Recording what the detection hears, to tune it with (a developer tool).</summary>
    private void DrawTake(Gui ui, PlayDetection detection)
    {
        var records = detection.RecordingTake;
        if (!ui.Toggle(shell.T("pause.take"), ref records)) return;
        if (!records)
        {
            detection.StopTake();
            if (detection.LastTake is { } saved) ui.Toast(shell.T("pause.take.saved", ("file", saved)), ToastKind.Good, 8);
            return;
        }
        shell.App.StartTake(detection);
        if (detection.RecordingTake) ui.Toast(shell.T("pause.take.running"), ToastKind.Info, 6);
    }

    /// <summary>The sound and the app: the song's volume, the tuner, the settings.</summary>
    private void DrawApp(Gui ui)
    {
        var app = shell.App;
        ui.BeginGroup(shell.T("pause.group.app"));
        if (app.Session.HasAudio)
        {
            var volume = app.Settings.Machine.SongVolumeDb;
            if (ui.Slider(shell.T("settings.songvolume"), ref volume, -40, 6, 1, "0", " dB"))
            {
                app.Settings.Set(app.Settings.Machine with { SongVolumeDb = volume });
            }
        }
        if (ui.LinkRow(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.LinkRow(shell.T("pause.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        ui.EndGroup();
    }
}
