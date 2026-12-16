using System.Numerics;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The pause menu over the Play screen, also shown when the song has ended: every player's score so far, resume,
/// restart, the position, the song's volume, tones, the tuner, leave; what is needed less often (recording, about
/// the song, settings) opens under "More". In practice mode it starts with what repeats (a strip of the song's
/// sections) and how fast.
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
    private readonly string _moreShow = $"{shell.T("pause.more")}##more", _moreHide = $"{shell.T("pause.less")}##more";
    /// <summary>The practice sections as the strip shows them, with the first player's best of each.</summary>
    private readonly StripBlock[] _blocks = play.Practice is { } p
        ? [.. p.Sections.Select((s, k) => new StripBlock(s.Name, (float)p.StartOf(k), (float)s.End, MarkOf(p.GradeOf(k))))]
        : [];
    /// <summary>The song is at its end: there is nothing to resume until the player seeks back.</summary>
    private bool _ended = ended;
    private bool _more;

    public bool DrawsOver => true;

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
        var width = practice is null && result is not { Length: > 1 } ? 520 : Math.Min(760, ui.Width - 48);
        var height = Math.Min(ui.Content.H - 16, 640);
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Content.H - height) / 2, width, height), frame: true);
        ui.Label(shell.T(_ended ? "pause.ended" : practice is not null ? "practice.title" : "pause.title"), TextStyle.Heading, align: Align.Center);
        Span<char> text = stackalloc char[128];
        if (result is not null) DrawResult(ui, result);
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
        ui.BeginScroll("pause", ui.Remaining);
        var resume = false;
        if (practice is not null)
        {
            // What repeats: the song's sections as one bar. Only a new stretch moves the song; speed and the rest don't.
            ui.Label(shell.T("practice.what"), TextStyle.Small, dim: true);
            ui.BeginDisabled(!practice.Loop);
            var position = (float)(session.ChartTime);
            var stretch = ui.SectionStrip("sections", _blocks, ref practice.From, ref practice.To, ref practice.Handle, position);
            ui.EndDisabled();
            ui.BeginRow([0, 0]);
            var loop = ui.Toggle(shell.T("practice.loop"), ref practice.Loop);
            ui.BeginDisabled(!practice.Loop || practice.Whole);
            if (ui.Button(shell.T("practice.all")))
            {
                practice.All();
                stretch = true;
            }
            ui.EndDisabled();
            ui.EndRow();
            if (stretch || loop)
            {
                practice.Apply(session);
                if (practice.Loop) session.SeekChart(practice.Start - SongSession.LoopLeadIn);
                _ended = false;
            }
            if (ui.Slider(shell.T("practice.speed"), ref practice.Speed, Practice.MinSpeed, Practice.MaxSpeed, Practice.SpeedStep, "0", " %")) practice.Apply(session);
            ui.BeginDisabled(!practice.Loop);
            ui.Toggle(shell.T("practice.speedup"), ref practice.SpeedUp);
            ui.EndDisabled();
            ui.Toggle(shell.T("practice.wait"), ref practice.Wait);
            ui.Space(theme.Gap);
        }
        if (play.NotesHidden && ui.Button(shell.T("pause.shownotes")))
        {
            play.ShowNotes();
            resume = !_ended;
        }
        // Going on and starting over, side by side: going on is the wide one.
        ui.BeginRow(_ended ? [0] : [-GoOnShare, -1]);
        ui.FocusByDefault();
        if (!_ended) resume |= ui.Button(_start, primary: true);
        var again = ui.Button(shell.T(_ended ? "pause.again" : "pause.restart"), primary: _ended);
        ui.EndRow();
        if (again)
        {
            play.Run.Again();
            shell.Screens.Pop();
        }
        // From playing to practicing: the place the song is at, or at its end the section that went worst.
        if (practice is null && PracticeNext() is { } next && ui.Button(next.Label))
        {
            OpenPractice(next.Section);
            again = true; // (both screens are gone)
        }
        if (clock is not null && duration > 0 && play.Run.CanSeek)
        {
            // Anywhere in the song (in practice: in the stretch that repeats): the views behind the menu follow.
            var (from, to) = session.SeekRange;
            var position = (float)Math.Clamp(session.AudioTime, from, to);
            text.TryWrite($"{new ClockTime(position)} / {new ClockTime(duration)}", out var n);
            if (ui.Slider(shell.T("pause.position"), ref position, (float)from, (float)to, 1, 5, text[..n]))
            {
                play.Run.Seek(position);
                _ended = position >= duration - 1; // back from the end there is something to resume again
            }
        }
        if (session.HasAudio)
        {
            var volume = app.Settings.Machine.SongVolumeDb;
            if (ui.Slider(shell.T("settings.songvolume"), ref volume, -40, 6, 1, "0", " dB"))
            {
                app.Settings.Set(app.Settings.Machine with { SongVolumeDb = volume });
            }
        }
        // Where else to go from here, in one row.
        ui.BeginRow(tones ? [0, 0, 0] : [0, 0]);
        if (tones && ui.Button(shell.T("pause.tones"))) shell.Screens.Push(new SongTonesScreen(shell));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.Button(_more ? _moreHide : _moreShow)) _more = !_more;
        ui.EndRow();
        if (_more) DrawMore(ui, take);
        if (ui.Button(shell.T("pause.leave"))) shell.Screens.Pop(2); // this menu and the Play screen
        ui.EndScroll();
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
            _next = (section, shell.T(_ended ? "pause.practice.weakest" : "pause.practice.here", ("section", sections[section].Name), ("time", new ClockTime(sections[section].Start))) + "##practice");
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
        shell.Screens.Pop(2); // this menu and the Play screen: what was played is kept (PlayRun.End)
        shell.NextPractice = new PracticeStart(section);
        shell.Open(entry, parts, practice: true, song);
    }

    /// <summary>How one player's song went, worded once when the song ends.</summary>
    private sealed record PlayerResult(string Name, string Percent, string Word, BestGrade Grade, (string Name, string Value)[] Facts, StripBlock[] Sections);

    private PlayerResult[]? _result;
    /// <summary>How much wider "Resume" is than "Restart" beside it.</summary>
    private const float GoOnShare = 2;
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
                [.. play.Run.SectionResults(p.Index).Select(s => new StripBlock(s.Section.Name, (float)s.Section.Start, (float)s.Section.End, MarkOf(s.Grade)))]));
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

    /// <summary>What is needed now and then: recording, the detection take, about the song, the settings.</summary>
    private void DrawMore(Gui ui, bool take)
    {
        var app = shell.App;
        var session = app.Session;
        var first = play.Players[0].Detection;
        // What is played, into files (DI, processed or both: Settings).
        var recording = app.Recording;
        ui.BeginDisabled(!recording.IsRecording && (!app.Engine.IsRunning || app.Settings.Roster.Seats.Count == 0));
        if (ui.Button(recording.IsRecording ? _recordStop : _recordStart))
        {
            if (recording.IsRecording)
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
        if (take && ui.Button(first.RecordingTake ? _takeStop : _takeStart))
        {
            if (first.RecordingTake)
            {
                first.StopTake();
                if (first.LastTake is { } saved) ui.Toast(shell.T("pause.take.saved", ("file", saved)), ToastKind.Good, 8);
            }
            else
            {
                shell.App.StartTake(first);
                if (first.RecordingTake) ui.Toast(shell.T("pause.take.running"), ToastKind.Info, 6);
            }
        }
        if (session.Song is { } playing && session.Entry is { } entry && ui.Button(shell.T("pause.details")))
            shell.Screens.Push(new SongDetailsScreen(shell, entry, playing));
        if (ui.Button(shell.T("pause.settings"))) shell.Screens.Push(new SettingsScreen(shell));
    }
}
