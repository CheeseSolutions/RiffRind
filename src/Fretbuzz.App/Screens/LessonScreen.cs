using Fretbuzz.AppCore;
using Fretbuzz.Learn;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens;

/// <summary>
/// A lesson (docs/learn.md §1), step by step: read (words and a figure that sounds), watch (the chart played for the
/// player through their tone), try (the chart judged, waiting for each note or in time), or a tool of the app (the
/// tuner). Built for the player's instrument; the exercise views show what the lesson forces. Progress is kept per
/// profile: the step reached, the exercise's score, done.
/// </summary>
internal sealed class LessonScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private const float FooterHeight = 44;

    private readonly ShellContext _shell;
    private readonly Lesson _lesson;
    private readonly int _player;
    private readonly LessonContext _context;
    private readonly LessonPlan _plan;
    private readonly string _title;
    private readonly string[] _titles, _bodies;
    private readonly ChartViewsPanel _views;
    private int _step = -1;
    private LessonRun? _run;
    private QuizRun? _quiz;
    private IReadOnlyList<SongLink> _links = [];
    private string[] _linkLines = [], _linkDetails = [];
    private int _linksOf = -1;
    private bool _moreLinks;
    private LessonTake? _feedbackOf;
    private int _example = -1;
    private string[] _feedback = [];
    private Question? _askedOf;
    private string _prompt = "";
    private string[] _options = [];
    private Figure? _answerFigure;
    private string _answer = "";
    private bool _wait = true, _figurePlaying;
    private string _result = "";
    private bool _passed;
    private Profile? _profileOf;
    private Profile _shown = null!;

    /// <param name="step">The step to open on (from 0); −1: where the player left it.</param>
    public LessonScreen(ShellContext shell, Lesson lesson, int player, int step = -1)
    {
        _shell = shell;
        _lesson = lesson;
        _player = player;
        var settings = shell.App.Settings;
        _context = Lessons.ContextOf(settings, player) with { Misses = shell.App.Progress.Misses(shell.App.Settings.ProfileOf(player).Id) };
        _plan = lesson.Build(_context);
        _title = Say(lesson.Title);
        _titles = [.. _plan.Steps.Select(s => Say(s.Title))];
        _bodies = [.. _plan.Steps.Select(s => Say(s.Body))];
        _views = new ChartViewsPanel(shell);
        // Back where the player left it, unless it was finished.
        var done = shell.App.Progress.Lesson(settings.ProfileOf(player).Id, lesson.Id);
        GoTo(step >= 0 ? step : done is { Done: false } p ? Math.Clamp(p.Step, 0, _plan.Steps.Count - 1) : 0);
    }

    private string Say(Text text) => text.Fill(_shell.T(text.Key));

    private Profile Profile => _shell.App.Settings.ProfileOf(_player);

    private Step Current => _plan.Steps[_step];

    public void Leave()
    {
        _run?.Dispose();
        _run = null;
        _quiz?.Dispose();
        _quiz = null;
        _shell.App.Audition.Stop();
        _views.Dispose();
    }

    private void GoTo(int step)
    {
        _run?.Dispose();
        _run = null;
        _quiz?.Dispose();
        _quiz = null;
        _askedOf = null;
        _linksOf = -1;
        _moreLinks = false;
        _shell.App.Audition.Stop();
        _figurePlaying = false;
        _result = "";
        _passed = false;
        _step = Math.Clamp(step, 0, _plan.Steps.Count - 1);
        _shell.App.Progress.RecordLesson(Profile.Id, _lesson.Id, _step, null, false, DateTime.Now);
        var seat = Math.Min(_player, Math.Max(0, _shell.App.Settings.Seats.Count - 1));
        switch (Current)
        {
            case WatchStep watch:
                _run = new LessonRun(_shell.App, watch.Exercise.Song, seat, watch.Exercise.Backing);
                _run.Listen();
                break;
            case TryStep tried:
                _run = new LessonRun(_shell.App, tried.Exercise.Song, _player, tried.Exercise.Backing);
                break;
            case QuizStep quiz:
                _quiz = new QuizRun(_shell.App, quiz.Quiz, _player, Environment.TickCount, quiz.Title.Key);
                break;
        }
        _shell.Ui.Focus = 0;
    }

    public void Draw(Gui ui, bool active)
    {
        var theme = ui.Theme;
        var content = ui.Page;
        // A sound handed to the audition reaches the engine when it is polled: poll it every frame, whatever the step.
        _ = _shell.App.Audition.Playing;
        _run?.Update();
        if (_run is { Finished: true } finished) Ended(finished);
        if (active && _run is { Listening: true } or { Trying: true }) _shell.GuitarBusy = true;
        if (_quiz is { } quiz)
        {
            var done = quiz.State == QuizState.Done;
            quiz.Update(_shell.Dt);
            if (!done && quiz.State == QuizState.Done) QuizEnded(quiz);
            // Notes and chords answer the question here, they don't press buttons.
            if (active && quiz.State != QuizState.Done && quiz.Current.Answer is PlayNote or PlayChord) _shell.GuitarBusy = true;
        }

        // The lesson and where in it.
        var head = new RectF(content.X, content.Y, content.W, 64);
        ui.TextIn(head with { H = 38 }, _title, theme.Text, TextStyle.Heading);
        Span<char> text = stackalloc char[64];
        text.TryWrite($"{_shell.T("learnui.step")} {_step + 1} / {_plan.Steps.Count}", out var n);
        ui.TextIn(head with { H = 38 }, text[..n], theme.TextDim, TextStyle.Small, Align.Right);
        DrawSteps(ui, new RectF(head.X, head.Y + 40, head.W, 20));

        var body = new RectF(content.X, head.Bottom + 8, content.W, content.Bottom - head.Bottom - 8 - FooterHeight - 8);
        var footer = new RectF(content.X, content.Bottom - FooterHeight, content.W, FooterHeight);
        switch (Current)
        {
            case ReadStep read: DrawRead(ui, body, read); break;
            case WatchStep watch: DrawExercise(ui, body, watch.Exercise, false); break;
            case TryStep tried: DrawExercise(ui, body, tried.Exercise, true); break;
            case ToolStep tool: DrawTool(ui, body); break;
            case QuizStep: DrawQuiz(ui, body); break;
            case CheckOutStep checkOut: DrawCheckOut(ui, body, checkOut); break;
            case ListenStep listen: DrawListen(ui, body, listen); break;
        }
        DrawFooter(ui, footer);

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (_run is { Listening: true } or { Trying: true }) _run.Stop();
        else _shell.Screens.Pop();
    }

    /// <summary>The steps as small chips: done ones dim, the current one lit.</summary>
    private void DrawSteps(Gui ui, RectF strip)
    {
        var theme = ui.Theme;
        var count = _plan.Steps.Count;
        var w = (strip.W - (count - 1) * 6) / count;
        for (var i = 0; i < count; i++)
        {
            var cell = new RectF(strip.X + i * (w + 6), strip.Y, w, strip.H);
            ui.Draw.Rect(ui.Px(cell with { Y = cell.Bottom - 4, H = 4 }), i == _step ? theme.Accent : i < _step ? theme.TextDim : theme.Control);
            ui.TextIn(cell with { H = cell.H - 6 }, _titles[i], i == _step ? theme.Text : theme.TextDim, TextStyle.Small);
        }
    }

    private void DrawRead(Gui ui, RectF area, ReadStep read)
    {
        var audition = _shell.App.Audition;
        _figurePlaying &= audition.Playing;
        if (read.Figure is not { } figure)
        {
            ui.BeginPanel(new RectF(area.X, area.Y + 10, Math.Min(area.W, 760), area.H - 10));
            ui.Label(_titles[_step], TextStyle.Heading);
            ui.Paragraph(_bodies[_step]);
            ui.EndPanel();
            return;
        }
        var textWidth = MathF.Round(area.W * 0.42f);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[_step], TextStyle.Heading);
        ui.Paragraph(_bodies[_step]);
        ui.EndPanel();

        var fx = area.X + textWidth + 28;
        var fw = area.Right - fx;
        var fh = Math.Min(LessonFigures.Height(figure, _context, fw), area.H - 60);
        var place = new RectF(fx, area.Y + Math.Max(20, (area.H - fh) * 0.35f), fw, fh);
        LessonFigures.Draw(ui, place, figure, _context, ShellContext.PaletteOf(Profile), Profile.View.LowStringOnTop, _figurePlaying ? Sounding(figure) : -1);
    }

    /// <summary>Which mark of a figure sounds now.</summary>
    private int Sounding(Figure figure) => LessonFigures.Sounding(figure, _shell.App.Audition.Time - _shell.App.Session.OutputLatency);

    private void DrawExercise(Gui ui, RectF area, Exercise exercise, bool judged)
    {
        var theme = ui.Theme;
        var band = Math.Min(area.W, 1000);
        var said = MathF.Ceiling(ui.ParagraphHeight(_bodies[_step], band)) + 10;
        ui.BeginPanel(new RectF(area.X, area.Y + 4, band, said));
        ui.Paragraph(_bodies[_step]);
        ui.EndPanel();
        var views = new RectF(area.X, area.Y + said, area.W, area.H - said);
        if (_run is not { } run) return;
        var settings = _shell.App.Settings;
        var profile = Profile;
        if (!ReferenceEquals(profile, _profileOf))
        {
            _profileOf = profile;
            _shown = profile with { View = Lessons.Apply(profile.View, exercise.View) };
        }
        _views.Results = run.Results;
        _views.Draw(ui, ui.Px(views), run.Chart, run.ViewTime, _shown, settings.NeckOf(_player));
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
    /// from the target (±50 across); green within 15 cents.
    /// </summary>
    private void DrawBendMeter(Gui ui, RectF views, LessonRun.BendReading bend)
    {
        var theme = ui.Theme;
        var box = new RectF(views.X + views.W * 0.5f - 170, views.Y + 40, 340, 64);
        ui.Draw.Rect(ui.Px(box), theme.Surface with { W = 0.9f }, 10 * ui.Unit);
        var target = bend.Target switch { < 0.75 => _shell.T("learnui.bend.half"), < 1.5 => _shell.T("learnui.bend.whole"), _ => _shell.T("learnui.bend.more") };
        var words = bend.Cents switch
        {
            null => _shell.T("learnui.bend.unheard"),
            < -15 => _shell.T("learnui.bend.flat"),
            > 15 => _shell.T("learnui.bend.sharp"),
            _ => _shell.T("learnui.bend.right"),
        };
        ui.TextIn(new RectF(box.X, box.Y + 4, box.W, 22), $"{target} · {words}", theme.Text, TextStyle.Small, Align.Center);
        // The scale: ±50 cents, the target in the middle.
        var bar = new RectF(box.X + 20, box.Y + 36, box.W - 40, 8);
        ui.Draw.Rect(ui.Px(bar), theme.TextDisabled with { W = 0.5f }, 4 * ui.Unit);
        var mid = bar.X + bar.W / 2;
        ui.Draw.Rect(ui.Px(new RectF(mid - 1, bar.Y - 6, 2, bar.H + 12)), theme.Text, 0);
        if (bend.Cents is not { } cents) return;
        var x = mid + (float)Math.Clamp(cents / 50, -1, 1) * bar.W / 2;
        var color = Math.Abs(cents) <= 15 ? theme.Good : theme.Warn;
        ui.Draw.Rect(ui.Px(new RectF(x - 6, bar.Y - 4, 12, bar.H + 8)), color, 6 * ui.Unit);
    }

    /// <summary>The right way and its mistakes, a button each; the one playing is lit (docs/learn.md §6).</summary>
    private void DrawListen(Gui ui, RectF area, ListenStep step)
    {
        var theme = ui.Theme;
        var audition = _shell.App.Audition;
        if (!audition.Playing) _example = -1;
        var textWidth = MathF.Round(area.W * 0.42f);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[_step], TextStyle.Heading);
        ui.Paragraph(_bodies[_step]);
        ui.EndPanel();

        var x = area.X + textWidth + 28;
        var w = area.Right - x;
        var y = area.Y + 20;
        if (step.Figure is { } figure)
        {
            var fh = Math.Min(LessonFigures.Height(figure, _context, w), area.H * 0.45f);
            LessonFigures.Draw(ui, new RectF(x, y, w, fh), figure, _context, ShellContext.PaletteOf(Profile), Profile.View.LowStringOnTop, -1);
            y += fh + 20;
        }
        ui.BeginPanel(new RectF(x, y, w, area.Bottom - y));
        for (var i = 0; i < step.Examples.Count; i++)
        {
            var example = step.Examples[i];
            ui.BeginRow([28, 0], -1);
            // A mark before each: the right way green, a mistake in the warning colour.
            var cell = ui.Reserve();
            var dot = new RectF(cell.X + 4, cell.Y + cell.H / 2 - 8, 16, 16);
            ui.Draw.Rect(ui.Px(dot), example.Right ? theme.Good : theme.Warn, 8 * ui.Unit);
            if (i == 0) ui.FocusByDefault();
            if (ui.Button(Say(example.Label), primary: _example == i))
            {
                var seat = Math.Min(_player, Math.Max(0, _shell.App.Settings.Seats.Count - 1));
                if (audition.Play(example.Sound.Tracks[0], 0, example.Sound.Length, seat)) _example = i;
                else _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
            }
            ui.EndRow();
        }
        ui.EndPanel();
    }

    /// <summary>After a try: its recording against the example, and how its techniques measured (docs/learn.md §6).</summary>
    private void DrawTake(Gui ui, RectF views, LessonRun run)
    {
        var theme = ui.Theme;
        var take = run.LastTake;
        if (!ReferenceEquals(take, _feedbackOf))
        {
            _feedbackOf = take;
            _feedback = take?.Report is { Any: true } report ? [.. TakeFeedback.Lines(report, _shell.T)] : [];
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

    private void DrawQuiz(Gui ui, RectF area)
    {
        if (_quiz is not { } quiz) return;
        var theme = ui.Theme;
        var question = quiz.Current;
        if (!ReferenceEquals(question, _askedOf)) Asked(question);
        var textWidth = MathF.Round(area.W * 0.46f);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[_step], TextStyle.Heading);
        ui.Paragraph(_bodies[_step], TextStyle.Small, dim: true);
        ui.Space(12);
        if (quiz.State == QuizState.Done)
        {
            ui.Label($"{quiz.Right} / {quiz.Count} {_shell.T("learnui.quiz.right")} ({quiz.Score * 100:0} %)", TextStyle.Heading);
            ui.Paragraph(_result, TextStyle.Body);
            ui.EndPanel();
            return;
        }
        ui.Label($"{_shell.T("learnui.quiz.question")} {quiz.Index + 1} / {quiz.Count}", TextStyle.Small, dim: true);
        ui.Paragraph(_prompt, TextStyle.Heading);
        ui.Space(8);
        var playing = question.Answer is PlayNote or PlayChord;
        if (question.Answer is Choose && quiz.State == QuizState.Asking)
            for (var i = 0; i < _options.Length; i++)
            {
                if (i == 0) ui.FocusByDefault();
                if (ui.Button(_options[i])) quiz.Choose(i);
            }
        var status = ui.Reserve(30);
        switch (quiz.State)
        {
            case QuizState.Right:
                ui.TextIn(status, quiz.Missed ? _shell.T("learnui.quiz.found") : _shell.T("learnui.quiz.yes"), theme.Good);
                break;
            case QuizState.Wrong:
                var marked = _answerFigure is null ? "" : question.Answer switch
                {
                    PlayNote => " " + _shell.T("learnui.quiz.marked"),
                    PlayChord => " " + _shell.T("learnui.quiz.boxed"),
                    _ => "",
                };
                ui.TextIn(status, $"{_shell.T("learnui.quiz.itis")} {_answer}{marked}", theme.Warn);
                break;
            case QuizState.Asking when playing && !quiz.Listening:
                ui.Paragraph(_shell.T("learnui.quiz.deaf"), TextStyle.Small, dim: true);
                break;
            case QuizState.Asking when playing && quiz.Missed:
                var heard = quiz.HeardNote is { } h ? Music.Notes.PitchClass(h, signs: true) : quiz.HeardChord?.Name() ?? "";
                ui.TextIn(status, $"{_shell.T("learnui.quiz.heard")} {heard}: {_shell.T("learnui.quiz.notit")}", theme.Warn);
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
        var fw = area.Right - fx;
        var fh = Math.Min(LessonFigures.Height(figure, _context, fw), area.H - 60);
        LessonFigures.Draw(ui, new RectF(fx, area.Y + Math.Max(20, (area.H - fh) * 0.35f), fw, fh), figure, _context, ShellContext.PaletteOf(Profile), Profile.View.LowStringOnTop);
    }

    /// <summary>A new question: its words, options and the figure of its answer, once.</summary>
    private void Asked(Question question)
    {
        _askedOf = question;
        _prompt = Say(question.Prompt);
        _options = question.Answer is Choose choose ? [.. choose.Options.Select(Say)] : [];
        (_answer, _answerFigure) = question.Answer switch
        {
            PlayNote note => (Music.Notes.PitchClass(note.Pitch, signs: true), note.Where is { } at ? AnswerOn(question.Figure, at, Music.Notes.PitchClass(note.Pitch, signs: true)) : null),
            PlayChord chord => (chord.Chord.Name(), chord.Shape is { } shape ? new ChordFigure([(chord.Chord.Name(), shape)]) : null),
            Choose c => (_options[c.Correct], (Figure?)null),
            _ => ("", null),
        };
        _shell.Ui.Focus = 0;
    }

    /// <summary>The answer's note added to the question's neck (its gold root stays), or a neck of its own when the question has none.</summary>
    private static Figure AnswerOn(Figure? question, (int String, int Fret) at, string name)
    {
        var answer = new FigureDot(at.String, at.Fret, name, DotKind.Answer);
        if (question is NeckFigure neck)
            return neck with
            {
                Frets = Math.Max(neck.Frets, at.Fret + 2),
                Dots = [.. neck.Dots, answer],
                Lit = neck.Lit is null ? null : [.. neck.Lit.Append(at.String).Distinct()],
                Sound = null,
            };
        return new NeckFigure(Math.Max(5, at.Fret + 2), [answer], Lit: [at.String]);
    }

    private void QuizEnded(QuizRun quiz)
    {
        var pass = Current is QuizStep step ? step.Pass : 0.8;
        _passed |= quiz.Score >= pass;
        _result = _shell.T(quiz.Score >= pass ? "learnui.passed" : "learnui.quiz.again");
        _shell.App.Progress.RecordLesson(Profile.Id, _lesson.Id, _step, quiz.Score, false, DateTime.Now);
        _shell.App.Progress.RecordQuiz(Profile.Id, quiz.Tally);
    }

    /// <summary>Places in the player's songs (docs/learn.md §7); found again while the index is still reading songs.</summary>
    private void DrawCheckOut(Gui ui, RectF area, CheckOutStep step)
    {
        var theme = ui.Theme;
        var index = _shell.App.LearnIndex;
        if (_linksOf != index.Count)
        {
            _linksOf = index.Count;
            _links = index.Find(step.Queries, _context, Profile.Id, plain: step.Plain, audio: step.Audio);
            _linkLines = [.. _links.Select(Line)];
            _linkDetails = [.. _links.Select(Details)];
        }
        var textWidth = MathF.Round(area.W * 0.34f);
        ui.BeginPanel(new RectF(area.X, area.Y + 10, textWidth, area.H - 10));
        ui.Label(_titles[_step], TextStyle.Heading);
        ui.Paragraph(_bodies[_step]);
        if (index.Building)
        {
            var (done, total) = index.Progress;
            ui.Space(8);
            ui.Paragraph($"{_shell.T("learnui.links.reading")} {done} / {total}", TextStyle.Small, dim: true);
        }
        ui.EndPanel();

        ui.BeginPanel(new RectF(area.X + textWidth + 28, area.Y + 10, area.W - textWidth - 28, area.H - 10));
        if (_links.Count == 0)
            ui.Paragraph(_shell.T(index.Building ? "learnui.links.wait" : "learnui.links.none"), TextStyle.Body, dim: true);
        ui.BeginScroll("links", ui.Remaining); // "More" lists more than fit
        var shown = _moreLinks ? _links.Count : Math.Min(3, _links.Count);
        for (var i = 0; i < shown; i++)
        {
            if (i == 0) ui.FocusByDefault();
            if (ui.Button(_linkLines[i], primary: i == 0 && !_moreLinks)) Open(_links[i]);
            ui.Label(_linkDetails[i], TextStyle.Small, dim: true);
            ui.Space(6);
        }
        if (!_moreLinks && _links.Count > 3 && ui.Button($"{_shell.T("learnui.links.more")} ({_links.Count - 3})")) _moreLinks = true;
        ui.EndScroll();
        ui.EndPanel();
    }

    /// <summary>"32 power chords in the pre-chorus of Artist – Title" (section names as charts write them: "Solo2" is "solo").</summary>
    private string Line(SongLink link) => LinkLine(_shell, link);

    /// <summary>"E minor pentatonic in the solo of <i>Song</i>": a song link in words (also the Learn screen's card).</summary>
    internal static string LinkLine(ShellContext shell, SongLink link)
    {
        var section = link.Section.Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ').ToLowerInvariant();
        return shell.T("learnui.links.line").Replace("{what}", link.What.Fill(shell.T(link.What.Key))).Replace("{section}", section)
            .Replace("{song}", ShellContext.TitleOf(link.Entry));
    }

    /// <summary>"Lead · E standard · with audio · played before · 4.1 notes a second".</summary>
    private string Details(SongLink link)
    {
        var parts = new List<string> { link.Part };
        if (!link.Playable) parts.Add(_shell.T("learnui.links.retune"));
        if (link.Entry.HasAudio) parts.Add(_shell.T("learnui.links.audio"));
        parts.Add(_shell.T(link.Played ? "learnui.links.played" : "learnui.links.new"));
        parts.Add($"{link.Section.NotesPerSecond:0.0} {_shell.T("learnui.links.nps")}");
        return string.Join(" · ", parts);
    }

    /// <summary>Practice on the link's section, the lesson's views on, the player on its part; leaving the song comes back here.</summary>
    private void Open(SongLink link)
    {
        var seats = Math.Max(1, _shell.App.Settings.Seats.Count);
        var parts = new string?[seats];
        parts[Math.Min(_player, seats - 1)] = link.Part;
        var view = ((CheckOutStep)Current).View;
        // By ear (notes hidden): slowed down, as a player transcribing would.
        var speed = view.HideNotes == true ? 70 : link.Section.NotesPerSecond > 5 ? 80 : 100;
        _shell.NextPractice = new PracticeStart(link.Section.Index, speed, view);
        _shell.App.Progress.RecordLesson(Profile.Id, _lesson.Id, _step, null, false, DateTime.Now);
        _shell.Open(link.Entry, parts, practice: true);
    }

    private void DrawTool(Gui ui, RectF area)
    {
        ui.BeginPanel(new RectF(area.X, area.Y + 10, Math.Min(area.W, 760), area.H - 10));
        ui.Label(_titles[_step], TextStyle.Heading);
        ui.Paragraph(_bodies[_step]);
        ui.EndPanel();
    }

    private void DrawFooter(Gui ui, RectF footer)
    {
        var last = _step == _plan.Steps.Count - 1;
        var running = _run is { Listening: true } or { Trying: true };
        ui.BeginPanel(footer);
        ui.BeginRow([200, 200, 0, 180, 200], FooterHeight);
        switch (Current)
        {
            case ReadStep { Figure.Sound: { } sound }:
                if (ui.Button(_shell.T("learnui.hear")))
                {
                    _figurePlaying = _shell.App.Audition.Play(sound.Tracks[0], 0, sound.Length, Math.Min(_player, Math.Max(0, _shell.App.Settings.Seats.Count - 1)));
                    if (!_figurePlaying) _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
                }
                ui.Reserve();
                break;
            case WatchStep:
                if (running) { if (ui.Button(_shell.T("learnui.stop"))) _run!.Stop(); }
                else if (ui.Button(_shell.T("learnui.again"))) _run?.Listen();
                ui.Reserve();
                break;
            case TryStep:
                if (running)
                {
                    if (ui.Button(_shell.T("learnui.stop"))) _run!.Stop();
                    ui.Reserve();
                }
                else
                {
                    ui.FocusByDefault();
                    if (ui.Button(_result.Length > 0 ? _shell.T("learnui.again") : _shell.T("learnui.play"), primary: !_passed)) _run?.Try(_wait);
                    ui.Toggle(_shell.T("learnui.wait"), ref _wait);
                }
                break;
            case QuizStep when _quiz is { } quiz:
                if (quiz.State == QuizState.Done)
                {
                    if (!_passed) ui.FocusByDefault();
                    if (ui.Button(_shell.T("learnui.again"), primary: !_passed))
                    {
                        _quiz.Dispose();
                        _quiz = new QuizRun(_shell.App, ((QuizStep)Current).Quiz, _player, Environment.TickCount, Current.Title.Key);
                        _askedOf = null;
                        _result = "";
                    }
                    ui.Reserve();
                    break;
                }
                if (quiz.Current.Sound is not null) { if (ui.Button(_shell.T("learnui.hear"))) quiz.Hear(); }
                else ui.Reserve();
                if (quiz.State == QuizState.Wrong) { ui.FocusByDefault(); if (ui.Button(_shell.T("learnui.quiz.next"), primary: true)) quiz.Next(); }
                else if (quiz.State == QuizState.Asking && quiz.Current.Answer is PlayNote or PlayChord) { if (ui.Button(_shell.T("learnui.quiz.show"))) quiz.Reveal(); }
                else ui.Reserve();
                break;
            case ToolStep:
                ui.FocusByDefault();
                if (ui.Button(_shell.T("learnui.tuner"), primary: true)) _shell.Screens.Push(new TunerScreen(_shell));
                ui.Reserve();
                break;
            default:
                ui.Reserve();
                ui.Reserve();
                break;
        }
        // The middle: how the last try went.
        var middle = ui.Reserve();
        if (!running && _result.Length > 0 && Current is TryStep)
            ui.TextIn(middle, _result, _passed ? ui.Theme.Good : ui.Theme.Text, TextStyle.Small, Align.Center);
        ui.BeginDisabled(_step == 0);
        if (ui.Button(_shell.T("learnui.previous"))) GoTo(_step - 1);
        ui.EndDisabled();
        if (Current is ReadStep or WatchStep or ListenStep || _passed) ui.FocusByDefault();
        var primary = Current is ReadStep or WatchStep or ListenStep || (Current is TryStep or QuizStep && _passed);
        if (ui.Button(last ? _shell.T("learnui.finish") : _shell.T("learnui.next"), primary: primary))
        {
            if (last) Finish();
            else GoTo(_step + 1);
        }
        ui.EndRow();
        ui.EndPanel();
    }

    /// <summary>A run reached its end: a try's score is said and kept.</summary>
    private void Ended(LessonRun run)
    {
        var trying = run.Trying;
        run.Stop();
        if (!trying || run.LastTry is not { } t) return;
        if (!t.Judged || t.Notes == 0)
        {
            _result = _shell.T("learnui.done.unjudged");
            return;
        }
        var score = (double)t.Hits / t.Notes;
        var pass = Current is TryStep step ? step.Pass : 0.8;
        _passed |= score >= pass;
        _result = $"{t.Hits} / {t.Notes} ({score * 100:0} %) · {_shell.T(score >= pass ? (t.Wait ? "learnui.passed.wait" : "learnui.passed") : "learnui.again.hint")}";
        // In time, how the notes sat on the beat.
        if (!t.Wait && run.LastTiming is { } timing)
        {
            var ms = (int)Math.Round(timing.Mean * 1000);
            var side = Math.Abs(ms) < 10 ? _shell.T("learnui.timing.on") : $"{Math.Abs(ms)} ms {_shell.T(ms < 0 ? "learnui.timing.early" : "learnui.timing.late")}";
            _result += $" · {side}, ±{timing.Spread * 1000:0} ms";
        }
        _shell.App.Progress.RecordLesson(Profile.Id, _lesson.Id, _step, score, false, DateTime.Now);
    }

    private void Finish()
    {
        _shell.App.Progress.RecordLesson(Profile.Id, _lesson.Id, _step, null, true, DateTime.Now);
        _shell.Ui.Toast($"{_shell.T("learnui.finished")}: {_title}", ToastKind.Good, 4);
        _shell.Screens.Pop();
    }
}
