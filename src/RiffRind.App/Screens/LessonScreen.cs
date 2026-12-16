using System.Diagnostics.CodeAnalysis;
using RiffRind.Analysis.Guitar;
using RiffRind.App.Panels;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Learn;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// A lesson (docs/learn.md §1), step by step: read (words and a figure that sounds), watch (the chart played for the
/// player through their tone), try (the chart judged, waiting for each note or in time), listen (the right way and its
/// mistakes), a quiz, the player's songs, or a tool of the app (the tuner). What goes on is the
/// <see cref="LessonSession"/>'s; the screen draws it and puts it in words.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A screen lets go of what it holds in Leave (IScreen), which disposes _session and _views.")]
internal sealed class LessonScreen : IScreen
{
    private const float FooterHeight = 44;
    /// <summary>The share of the width the words take beside a figure.</summary>
    private const float TextShare = 0.42f, QuizTextShare = 0.46f, LinksTextShare = 0.34f;
    /// <summary>Song links shown before "More".</summary>
    private const int LinksShown = 3;

    private readonly ShellContext _shell;
    private readonly Lesson _lesson;
    private readonly int _player, _openOn;
    private readonly int? _quizSeed;
    private LessonSession _session = null!; // (from Enter on)
    private readonly string _title;
    private string[] _titles = [], _bodies = [];
    private readonly ChartViewsPanel _views;
    // Per step: what was worked out for it once.
    private IReadOnlyList<SongLink> _links = [];
    private string[] _linkLines = [], _linkDetails = [];
    private int _linksOf = -1;
    private bool _moreLinks;
    private LessonTake? _feedbackOf;
    private string[] _feedback = [];
    private int _example = -1;
    private Question? _askedOf;
    private string _prompt = "";
    private string[] _options = [];
    private Figure? _answerFigure;
    private string _answer = "";
    private bool _wait = true, _figurePlaying;
    private object? _resultOf;
    private string _result = "";
    private Profile? _profileOf;
    private Profile _shown = null!;

    /// <param name="step">The step to open on (from 0); −1: where the player left it.</param>
    /// <param name="quizSeed">The quizzes' questions from this seed (the lesson stills); null: different every time.</param>
    public LessonScreen(ShellContext shell, Lesson lesson, int player, int step = -1, int? quizSeed = null)
    {
        _shell = shell;
        (_lesson, _player, _openOn, _quizSeed) = (lesson, player, step, quizSeed);
        _title = Say(lesson.Title);
        _views = new ChartViewsPanel(shell);
    }

    /// <summary>
    /// The lesson starts here and not when the screen is made: a screen it takes the place of (a song that is left for
    /// it) has closed its song by now, and the focus of the screen below is already kept.
    /// </summary>
    public void Enter()
    {
        _session = new LessonSession(_shell.App, _lesson, _player, _openOn, _quizSeed);
        _titles = [.. _session.Plan.Steps.Select(s => Say(s.Title))];
        _bodies = [.. _session.Plan.Steps.Select(s => Say(s.Body))];
        Opened();
    }

    private string Say(Text text) => text.Fill(_shell.T(text.Key));

    private Profile Profile => _shell.App.Settings.Roster.ProfileOf(_session.Player);

    private int Step => _session.Index;

    public void Leave()
    {
        _session.Dispose();
        _views.Dispose();
    }

    private void GoTo(int step)
    {
        _session.GoTo(step);
        Opened();
    }

    /// <summary>A step was opened: what the screen keeps for the last one is forgotten.</summary>
    private void Opened()
    {
        _askedOf = null;
        _linksOf = -1;
        _moreLinks = false;
        _figurePlaying = false;
        _resultOf = null;
        _result = "";
        _shell.Ui.Focus = 0;
    }

    /// <summary>A sound through the seat's tone; says so when the audio is off.</summary>
    private bool PlayOrWarn(Songs.Song sound)
    {
        if (_session.Play(sound)) return true;
        _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
        return false;
    }

    public void Draw(Gui ui, bool active)
    {
        var theme = ui.Theme;
        // The lesson's name in the page's header, as on every screen (with its way back for the pointer).
        ui.PageHeader(_title);
        var content = ui.Page;
        _session.Update(_shell.Dt);
        Worded();
        // Notes and chords play the lesson or answer the question here, they don't press buttons.
        if (active && (_session.Running || _session.Quiz is { State: not QuizState.Done, Current.Answer: PlayNote or PlayChord })) _shell.InstrumentsBusy = true;

        // Where in the lesson: its steps, the current one lit.
        var head = new RectF(content.X, content.Y, content.W, 24);
        DrawSteps(ui, new RectF(head.X, head.Y, head.W, 20));

        var body = new RectF(content.X, head.Bottom + 8, content.W, content.Bottom - head.Bottom - 8 - FooterHeight - 8);
        var footer = new RectF(content.X, content.Bottom - FooterHeight, content.W, FooterHeight);
        // Each kind of step: its body, then its buttons at the left of the footer (two cells).
        switch (_session.Current)
        {
            case ReadStep read: DrawRead(ui, body, read); break;
            case WatchStep watch: DrawExercise(ui, body, watch.Exercise, false); break;
            case TryStep tried: DrawExercise(ui, body, tried.Exercise, true); break;
            case ToolStep: DrawWords(ui, body); break;
            case QuizStep: DrawQuiz(ui, body); break;
            case CheckOutStep checkOut: DrawCheckOut(ui, body, checkOut); break;
            case ListenStep listen: DrawListen(ui, body, listen); break;
        }
        ui.BeginPanel(footer);
        ui.BeginRow([200, 200, 0, 180, 200], FooterHeight);
        switch (_session.Current)
        {
            case ReadStep { Figure.Sound: { } sound }: ReadButtons(ui, sound); break;
            case WatchStep: WatchButtons(ui); break;
            case TryStep: TryButtons(ui); break;
            case ToolStep: ToolButtons(ui); break;
            case QuizStep: QuizButtons(ui); break;
            default: NoButtons(ui); break;
        }
        StepButtons(ui);
        ui.EndRow();
        ui.EndPanel();

        ui.HintBar(NavHints.List);
        if (!active || !ui.Back()) return;
        if (_session.Running) _session.Run!.Stop();
        else _shell.Screens.Pop();
    }

    /// <summary>The last try's or quiz's outcome in words, once each.</summary>
    private void Worded()
    {
        var outcome = (object?)_session.LastTry ?? _session.LastQuiz;
        if (ReferenceEquals(outcome, _resultOf)) return;
        _resultOf = outcome;
        _result = outcome switch
        {
            TryOutcome { Judged: false } => _shell.T("learnui.done.unjudged"),
            TryOutcome t => TryWords(t),
            QuizOutcome q => _shell.T(q.Passed ? "learnui.passed" : "learnui.quiz.again"),
            _ => "",
        };
    }

    private string TryWords(TryOutcome t)
    {
        var verdict = _shell.T(t.Passed ? (t.Wait ? "learnui.passed.wait" : "learnui.passed") : "learnui.again.hint");
        var result = _shell.T("learnui.try.score", ("hits", t.Hits), ("notes", t.Notes), ("percent", Math.Round(t.Score * 100)), ("verdict", verdict));
        // In time, how the notes sat on the beat.
        if (t.Timing is not { } timing) return result;
        var ms = (int)Math.Round(timing.Mean * 1000);
        var side = Math.Abs(ms) < 10 ? _shell.T("learnui.timing.on") : _shell.T(ms < 0 ? "learnui.timing.early" : "learnui.timing.late", ("ms", Math.Abs(ms)));
        return _shell.T("learnui.try.timing", ("result", result), ("side", side), ("spread", Math.Round(timing.Spread * 1000)));
    }

    /// <summary>The steps as small chips: done ones dim, the current one lit.</summary>
    private void DrawSteps(Gui ui, RectF strip)
    {
        var theme = ui.Theme;
        var count = _session.Plan.Steps.Count;
        var w = (strip.W - (count - 1) * 6) / count;
        for (var i = 0; i < count; i++)
        {
            var cell = new RectF(strip.X + i * (w + 6), strip.Y, w, strip.H);
            ui.Draw.Rect(ui.Px(cell with { Y = cell.Bottom - 4, H = 4 }), i == Step ? theme.Accent : i < Step ? theme.TextDim : theme.Control);
            ui.TextIn(cell with { H = cell.H - 6 }, _titles[i], i == Step ? theme.Text : theme.TextDim, TextStyle.Small);
        }
    }

    // ---- Layout shared by the steps --------------------------------------------------------------------------------

    /// <summary>The step's title and words alone, as wide as reads well.</summary>
    private void DrawWords(Gui ui, RectF area)
    {
        ui.BeginPanel(new RectF(area.X, area.Y + 10, Math.Min(area.W, 760), area.H - 10));
        ui.Label(_titles[Step], TextStyle.Heading);
        ui.Paragraph(_bodies[Step]);
        ui.EndPanel();
    }

    /// <summary>The step's title and words on the left (<paramref name="share"/> of the width); returns the rest.</summary>
    private RectF DrawWordsBeside(Gui ui, RectF area, float share)
    {
        var textWidth = MathF.Round(area.W * share);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[Step], TextStyle.Heading);
        ui.Paragraph(_bodies[Step]);
        ui.EndPanel();
        var x = area.X + textWidth + 28;
        return new RectF(x, area.Y, area.Right - x, area.H);
    }

    /// <summary>A figure in the space beside the words, a little above the middle.</summary>
    private void DrawFigure(Gui ui, RectF space, Figure figure, int sounding)
    {
        if (figure is HandsFigure hands)
        {
            DrawHands(ui, space, hands);
            return;
        }
        var context = _session.Context;
        var fh = Math.Min(LessonFigures.Height(figure, context, space.W), space.H - 60);
        var place = new RectF(space.X, space.Y + Math.Max(20, (space.H - fh) * 0.35f), space.W, fh);
        LessonFigures.Draw(ui, place, figure, context, ShellContext.PaletteOf(Profile), Profile.View.Guitar.LowStringOnTop, sounding);
    }

    /// <summary>The highway with the ghost hands at the figure's moment, standing still (the views are free: a read step has no exercise running).</summary>
    private void DrawHands(Gui ui, RectF space, HandsFigure hands)
    {
        var settings = _shell.App.Settings;
        var profile = Profile;
        if (!ReferenceEquals(hands, _handsOf) || !ReferenceEquals(profile, _handsProfile))
        {
            (_handsOf, _handsProfile) = (hands, profile);
            var part = hands.Song.Parts[0];
            _handsChart = RiffRind.Charts.ChartFactory.Make(hands.Song, part, Instruments.PlayedBy(settings, _session.Player, part));
            var view = Lessons.Apply(profile.View, hands.View);
            _handsShown = profile with { View = view with { Guitar = view.Guitar with { Mode = ViewMode.Highway } } };
        }
        var height = Math.Min(space.H - 40, MathF.Round(space.W * HandsAspect));
        var place = new RectF(space.X, space.Y + 20, space.W, height);
        _views.Results = null;
        _views.Draw(ui, ui.Px(place), _handsChart!, hands.At, _handsShown!, settings.Roster.GearOf(_session.Player));
        ui.Draw.Border(ui.Px(place), ui.Theme.Border, MathF.Max(1, MathF.Round(ui.Unit)), ui.Theme.Radius * ui.Unit);
    }
    /// <summary>A hands figure's height as a part of its width.</summary>
    private const float HandsAspect = 0.6f;
    private HandsFigure? _handsOf;
    private Profile? _handsProfile, _handsShown;
    private RiffRind.Charts.Chart? _handsChart;

    // ---- Read --------------------------------------------------------------------------------------------------

    private void DrawRead(Gui ui, RectF area, ReadStep read)
    {
        _figurePlaying &= _shell.App.Audition.Playing;
        if (read.Figure is not { } figure)
        {
            DrawWords(ui, area);
            return;
        }
        var space = DrawWordsBeside(ui, area, TextShare);
        DrawFigure(ui, space, figure, _figurePlaying ? figure.Sounding(_shell.App.Audition.Time - _shell.App.Session.OutputLatency) : -1);
    }

    private void ReadButtons(Gui ui, Songs.Song sound)
    {
        if (ui.Button(_shell.T("learnui.hear"))) _figurePlaying = PlayOrWarn(sound);
        ui.Reserve();
    }

    // ---- Watch and try -------------------------------------------------------------------------------------------

    private void DrawExercise(Gui ui, RectF area, Exercise exercise, bool judged)
    {
        var theme = ui.Theme;
        var band = Math.Min(area.W, 1000);
        var said = MathF.Ceiling(ui.ParagraphHeight(_bodies[Step], band)) + 10;
        ui.BeginPanel(new RectF(area.X, area.Y + 4, band, said));
        ui.Paragraph(_bodies[Step]);
        ui.EndPanel();
        var views = new RectF(area.X, area.Y + said, area.W, area.H - said);
        if (_session.Run is not { } run) return;
        var profile = Profile;
        if (!ReferenceEquals(profile, _profileOf))
        {
            _profileOf = profile;
            _shown = profile with { View = Lessons.Apply(profile.View, exercise.View) };
        }
        _views.Results = run.Results;
        _views.Draw(ui, ui.Px(views), run.Chart, run.ViewTime, _shown, _shell.App.Settings.Roster.GearOf(_session.Player));
        if (exercise.View.ForcesAnything)
        {
            var chip = new RectF(views.Right - 132, views.Y + 8, 124, 24);
            ui.Draw.Rect(ui.Px(chip), theme.Surface with { W = 0.85f }, 12 * ui.Unit);
            ui.TextIn(chip, _shell.T("learnui.lessonview"), theme.Accent, TextStyle.Small, Align.Center);
        }
        // What is going on, over the views, low in the middle (the highway's score sits top left, its titles top middle).
        var line = new RectF(views.X + views.W * 0.25f, views.Bottom - 40, views.W * 0.5f, 28);
        if (!run.Audible) ui.TextIn(line, _shell.T(judged ? "learnui.audio.off.try" : "learnui.audio.off"), theme.Warn, TextStyle.Small, Align.Center);
        else if (run.Trying && !run.Judged) ui.TextIn(line, _shell.T("learnui.notjudged"), theme.Warn, TextStyle.Small, Align.Center);
        else if (run.Trying && run.Holding) ui.TextIn(line, _shell.T("practice.waiting"), theme.Warn, TextStyle.Body, Align.Center);
        if (judged && !run.Trying && run.LastTry is not null) DrawTake(ui, views, run);
        if (run.Trying && run.Bend is { } bend) DrawBendMeter(ui, views, bend);
    }

    /// <summary>
    /// The bend being played, live (docs/learn.md §6.4): how far it should go and a needle for the pitch heard, in cents
    /// from the target (±50 across); green when on pitch (<see cref="TechniqueLimits.BendCents"/>).
    /// </summary>
    private void DrawBendMeter(Gui ui, RectF views, LessonRun.BendReading bend)
    {
        var theme = ui.Theme;
        var box = new RectF(views.X + views.W * 0.5f - 170, views.Y + 40, 340, 64);
        ui.Draw.Rect(ui.Px(box), theme.Surface with { W = 0.9f }, 10 * ui.Unit);
        var target = bend.Target switch { < 0.75 => _shell.T("learnui.bend.half"), < 1.5 => _shell.T("learnui.bend.whole"), _ => _shell.T("learnui.bend.more") };
        var verdict = bend.Cents is not { } heard ? _shell.T("learnui.bend.unheard") : TechniqueLimits.Bend(heard) switch
        {
            PitchVerdict.Flat => _shell.T("learnui.bend.flat"),
            PitchVerdict.Sharp => _shell.T("learnui.bend.sharp"),
            _ => _shell.T("learnui.bend.right"),
        };
        ui.TextIn(new RectF(box.X, box.Y + 4, box.W, 22), _shell.T("learnui.bend.line", ("target", target), ("verdict", verdict)), theme.Text, TextStyle.Small, Align.Center);
        // The scale: ±50 cents, the target in the middle.
        var bar = new RectF(box.X + 20, box.Y + 36, box.W - 40, 8);
        ui.Draw.Rect(ui.Px(bar), theme.TextDisabled with { W = 0.5f }, 4 * ui.Unit);
        var mid = bar.X + bar.W / 2;
        ui.Draw.Rect(ui.Px(new RectF(mid - 1, bar.Y - 6, 2, bar.H + 12)), theme.Text, 0);
        if (bend.Cents is not { } cents) return;
        var x = mid + (float)Math.Clamp(cents / 50, -1, 1) * bar.W / 2;
        var color = TechniqueLimits.Bend(cents) == PitchVerdict.Right ? theme.Good : theme.Warn;
        ui.Draw.Rect(ui.Px(new RectF(x - 6, bar.Y - 4, 12, bar.H + 8)), color, 6 * ui.Unit);
    }

    /// <summary>After a try: its recording against the example, and how its techniques measured (docs/learn.md §6).</summary>
    private void DrawTake(Gui ui, RectF views, LessonRun run)
    {
        var theme = ui.Theme;
        var take = run.LastTake;
        if (!ReferenceEquals(take, _feedbackOf))
        {
            _feedbackOf = take;
            _feedback = take?.Report is { Any: true } report ? [.. TakeFeedback.Lines(report, _shell)] : [];
        }
        var width = Math.Min(560, views.W - 32);
        var lineHeight = 22f;
        var height = 16 + (_feedback.Length + (run.ReadingTake ? 1 : 0)) * lineHeight + 44 + 16;
        var box = new RectF(views.X + 16, views.Bottom - height - 16, width, height);
        ui.Draw.Rect(ui.Px(box), theme.Surface with { W = 0.92f }, 10 * ui.Unit);
        ui.BeginPanel(new RectF(box.X + 12, box.Y + 12, box.W - 24, box.H - 24));
        foreach (var text in _feedback) ui.Label(text, TextStyle.Small);
        if (run.ReadingTake) ui.Label(_shell.T("learnui.take.reading"), TextStyle.Small, dim: true);
        ui.BeginRow([0, 0], 40);
        ui.BeginDisabled(take is null);
        if (ui.Button(_shell.T("learnui.take.mine")) && !run.PlayTake()) _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
        ui.EndDisabled();
        if (ui.Button(_shell.T("learnui.take.example")) && !run.PlayExample()) _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
        ui.EndRow();
        ui.EndPanel();
    }

    private void WatchButtons(Gui ui)
    {
        if (_session.Running) { if (ui.Button(_shell.T("learnui.stop"))) _session.Run!.Stop(); }
        else if (ui.Button(_shell.T("learnui.again")))
        {
            _session.Run?.Listen();
        }

        ui.Reserve();
    }

    private void TryButtons(Gui ui)
    {
        if (_session.Running)
        {
            if (ui.Button(_shell.T("learnui.stop"))) _session.Run!.Stop();
            ui.Reserve();
            return;
        }
        ui.FocusByDefault();
        if (ui.Button(_result.Length > 0 ? _shell.T("learnui.again") : _shell.T("learnui.play"), primary: !_session.Passed)) _session.Run?.Try(_wait);
        ui.Toggle(_shell.T("learnui.wait"), ref _wait);
    }

    // ---- Listen ------------------------------------------------------------------------------------------------

    /// <summary>The right way and its mistakes, a button each; the one playing is lit (docs/learn.md §6).</summary>
    private void DrawListen(Gui ui, RectF area, ListenStep step)
    {
        var theme = ui.Theme;
        if (!_shell.App.Audition.Playing) _example = -1;
        var space = DrawWordsBeside(ui, area, TextShare);
        var y = space.Y + 20;
        if (step.Figure is { } figure)
        {
            var fh = Math.Min(LessonFigures.Height(figure, _session.Context, space.W), area.H * 0.45f);
            LessonFigures.Draw(ui, new RectF(space.X, y, space.W, fh), figure, _session.Context, ShellContext.PaletteOf(Profile), Profile.View.Guitar.LowStringOnTop, -1);
            y += fh + 20;
        }
        ui.BeginPanel(new RectF(space.X, y, space.W, area.Bottom - y));
        for (var i = 0; i < step.Examples.Count; i++)
        {
            var example = step.Examples[i];
            ui.BeginRow([28, 0], -1);
            // A mark before each: the right way green, a mistake in the warning colour.
            var cell = ui.Reserve();
            var dot = new RectF(cell.X + 4, cell.Y + cell.H / 2 - 8, 16, 16);
            ui.Draw.Rect(ui.Px(dot), example.Right ? theme.Good : theme.Warn, 8 * ui.Unit);
            if (i == 0) ui.FocusByDefault();
            if (ui.Button(Say(example.Label), primary: _example == i) && PlayOrWarn(example.Sound)) _example = i;
            ui.EndRow();
        }
        ui.EndPanel();
    }

    // ---- Quiz --------------------------------------------------------------------------------------------------

    private void DrawQuiz(Gui ui, RectF area)
    {
        if (_session.Quiz is not { } quiz) return;
        var theme = ui.Theme;
        var question = quiz.Current;
        if (!ReferenceEquals(question, _askedOf)) Asked(question);
        var textWidth = MathF.Round(area.W * QuizTextShare);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[Step], TextStyle.Heading);
        ui.Paragraph(_bodies[Step], TextStyle.Small, dim: true);
        ui.Space(12);
        if (quiz.State == QuizState.Done)
        {
            ui.Label(_shell.T("learnui.quiz.score", ("right", quiz.Right), ("count", quiz.Count), ("percent", Math.Round(quiz.Score * 100))), TextStyle.Heading);
            ui.Paragraph(_result, TextStyle.Body);
            ui.EndPanel();
            return;
        }
        ui.Label(_shell.T("learnui.quiz.question", ("n", quiz.Index + 1), ("of", quiz.Count)), TextStyle.Small, dim: true);
        ui.Paragraph(_prompt, TextStyle.Heading);
        ui.Space(8);
        var playing = question.Answer is PlayNote or PlayChord;
        if (question.Answer is Choose && quiz.State == QuizState.Asking)
        {
            for (var i = 0; i < _options.Length; i++)
            {
                if (i == 0) ui.FocusByDefault();
                if (ui.Button(_options[i])) quiz.Choose(i);
            }
        }

        var status = ui.Reserve(30);
        switch (quiz.State)
        {
            case QuizState.Right:
                ui.TextIn(status, quiz.Missed ? _shell.T("learnui.quiz.found") : _shell.T("learnui.quiz.yes"), theme.Good);
                break;
            case QuizState.Wrong:
                var key = _answerFigure is null ? "learnui.quiz.itis" : question.Answer switch
                {
                    PlayNote => "learnui.quiz.itis.marked",
                    PlayChord => "learnui.quiz.itis.boxed",
                    _ => "learnui.quiz.itis",
                };
                ui.TextIn(status, _shell.T(key, ("answer", _answer)), theme.Warn);
                break;
            case QuizState.Asking when playing && !quiz.Listening:
                ui.Paragraph(_shell.T("learnui.quiz.deaf"), TextStyle.Small, dim: true);
                break;
            case QuizState.Asking when playing && quiz.Missed:
                var heard = quiz.HeardNote is { } h ? Music.Notes.PitchClass(h, signs: true) : quiz.HeardChord?.Name() ?? "";
                ui.TextIn(status, _shell.T("learnui.quiz.heard", ("heard", heard)), theme.Warn);
                break;
            case QuizState.Asking when playing:
                ui.TextIn(status, _shell.T("learnui.quiz.play"), theme.TextDim);
                break;
        }
        ui.EndPanel();

        // The question's figure; once the answer is shown, the answer drawn on it (the question's notes stay).
        var figure = quiz.State == QuizState.Wrong && _answerFigure is not null ? _answerFigure : question.Figure;
        if (figure is null) return;
        var fx = area.X + textWidth + 28;
        DrawFigure(ui, new RectF(fx, area.Y, area.Right - fx, area.H), figure, -1);
    }

    /// <summary>A new question: its words, options and the figure of its answer, once.</summary>
    private void Asked(Question question)
    {
        _askedOf = question;
        _prompt = Say(question.Prompt);
        _options = question.Answer is Choose choose ? [.. choose.Options.Select(Say)] : [];
        _answer = question.Answer switch
        {
            PlayNote note => Music.Notes.PitchClass(note.Pitch, signs: true),
            PlayChord chord => chord.Chord.Name(),
            Choose c => _options[c.Correct],
            _ => "",
        };
        _answerFigure = question.AnswerFigure();
        _shell.Ui.Focus = 0;
    }

    private void QuizButtons(Gui ui)
    {
        if (_session.Quiz is not { } quiz)
        {
            NoButtons(ui);
            return;
        }
        if (quiz.State == QuizState.Done)
        {
            if (!_session.Passed) ui.FocusByDefault();
            if (ui.Button(_shell.T("learnui.again"), primary: !_session.Passed))
            {
                _session.RestartQuiz();
                _askedOf = null;
                _resultOf = null;
                _result = "";
            }
            ui.Reserve();
            return;
        }
        if (quiz.Current.Sound is not null) { if (ui.Button(_shell.T("learnui.hear"))) quiz.Hear(); }
        else
        {
            ui.Reserve();
        }

        if (quiz.State == QuizState.Wrong) { ui.FocusByDefault(); if (ui.Button(_shell.T("learnui.quiz.next"), primary: true)) quiz.Next(); }
        else if (quiz.State == QuizState.Asking && quiz.Current.Answer is PlayNote or PlayChord) { if (ui.Button(_shell.T("learnui.quiz.show"))) quiz.Reveal(); }
        else
        {
            ui.Reserve();
        }
    }

    // ---- In your songs -----------------------------------------------------------------------------------------

    /// <summary>Places in the player's songs (docs/learn.md §7); found again while the index is still reading songs.</summary>
    private void DrawCheckOut(Gui ui, RectF area, CheckOutStep step)
    {
        var index = _shell.App.LearnIndex;
        if (_linksOf != index.Count)
        {
            _linksOf = index.Count;
            _links = index.Find(step.Queries, _session.Context, Profile.Id, plain: step.Plain, audio: step.Audio);
            _linkLines = [.. _links.Select(link => LinkLine(_shell, link))];
            _linkDetails = [.. _links.Select(Details)];
        }
        var textWidth = MathF.Round(area.W * LinksTextShare);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[Step], TextStyle.Heading);
        ui.Paragraph(_bodies[Step]);
        if (index.Building)
        {
            var (done, total) = index.Progress;
            ui.Space(8);
            ui.Paragraph(_shell.T("learnui.links.reading", ("done", done), ("total", total)), TextStyle.Small, dim: true);
        }
        ui.EndPanel();

        ui.BeginPanel(new RectF(area.X + textWidth + 28, area.Y + 10, area.W - textWidth - 28, area.H - 10));
        if (_links.Count == 0)
            ui.Paragraph(_shell.T(index.Building ? "learnui.links.wait" : "learnui.links.none"), TextStyle.Body, dim: true);
        ui.BeginScroll("links", ui.Remaining); // "More" lists more than fit
        var shown = _moreLinks ? _links.Count : Math.Min(LinksShown, _links.Count);
        for (var i = 0; i < shown; i++)
        {
            if (i == 0) ui.FocusByDefault();
            if (ui.Button(_linkLines[i], primary: i == 0 && !_moreLinks)) Open(_links[i]);
            ui.Label(_linkDetails[i], TextStyle.Small, dim: true);
            ui.Space(6);
        }
        if (!_moreLinks && _links.Count > LinksShown && ui.Button(_shell.T("learnui.links.more", ("n", _links.Count - LinksShown)))) _moreLinks = true;
        ui.EndScroll();
        ui.EndPanel();
    }

    /// <summary>"E minor pentatonic in the solo of <i>Song</i>": a song link in words (also the Learn screen's card).</summary>
    internal static string LinkLine(ShellContext shell, SongLink link) =>
        shell.T("learnui.links.line", ("what", link.What.Fill(shell.T(link.What.Key))), ("section", link.SectionKind.ToLowerInvariant()),
            ("song", ShellContext.TitleOf(link.Entry)));

    /// <summary>"Lead · E standard · with audio · played before · 4.1 notes a second".</summary>
    private string Details(SongLink link)
    {
        var parts = new List<string> { link.Part };
        if (!link.Playable) parts.Add(_shell.T("learnui.links.retune"));
        if (link.Entry.HasAudio) parts.Add(_shell.T("learnui.links.audio"));
        parts.Add(_shell.T(link.Played ? "learnui.links.played" : "learnui.links.new"));
        parts.Add(_shell.T("learnui.links.nps", ("n", link.Section.NotesPerSecond.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))));
        return string.Join(" · ", parts);
    }

    /// <summary>Practice on the link's section, the lesson's views on, the player on its part; leaving the song comes back here.</summary>
    private void Open(SongLink link)
    {
        var (start, parts) = _session.Practice(link);
        _shell.NextPractice = start;
        _shell.Open(link.Entry, parts, practice: true);
    }

    // ---- Tool --------------------------------------------------------------------------------------------------

    private void ToolButtons(Gui ui)
    {
        ui.FocusByDefault();
        if (ui.Button(_shell.T("learnui.tuner"), primary: true)) _shell.Screens.Push(new TunerScreen(_shell));
        ui.Reserve();
    }

    // ---- The footer ----------------------------------------------------------------------------------------------

    private static void NoButtons(Gui ui)
    {
        ui.Reserve();
        ui.Reserve();
    }

    /// <summary>The footer's right: how the last try went, previous and next (or finish).</summary>
    private void StepButtons(Gui ui)
    {
        var current = _session.Current;
        var middle = ui.Reserve();
        if (!_session.Running && _result.Length > 0 && current is TryStep)
            ui.TextIn(middle, _result, _session.Passed ? ui.Theme.Good : ui.Theme.Text, TextStyle.Small, Align.Center);
        ui.BeginDisabled(_session.First);
        if (ui.Button(_shell.T("learnui.previous"))) GoTo(Step - 1);
        ui.EndDisabled();
        // Steps without a test lead on; a try or a quiz once passed.
        var onward = current is ReadStep or WatchStep or ListenStep || (current is TryStep or QuizStep && _session.Passed);
        if (current is ReadStep or WatchStep or ListenStep || _session.Passed) ui.FocusByDefault();
        if (ui.Button(_session.Last ? _shell.T("learnui.finish") : _shell.T("learnui.next"), primary: onward))
        {
            if (_session.Last) Finish();
            else GoTo(Step + 1);
        }
    }

    private void Finish()
    {
        _session.Finish();
        _shell.Ui.Toast(_shell.T("learnui.finished", ("title", _title)), ToastKind.Good, 4);
        _shell.Screens.Pop();
    }
}
