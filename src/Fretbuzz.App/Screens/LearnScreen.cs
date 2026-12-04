using Fretbuzz.Music;
using Fretbuzz.AppCore;
using Fretbuzz.Learn;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Learn (docs/learn.md §1): the courses and their units on the left, the focused unit's lessons in the middle, the
/// focused lesson's card on the right. "Continue" opens the next lesson of the suggested path. Every lesson is open
/// (D2); those not written yet are listed, dimmed. The player whose progress is shown is chosen on the card when
/// several play.
/// </summary>
internal sealed class LearnScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly List<(Course Course, Unit Unit)> _units = [.. Curriculum.Courses.SelectMany(c => c.Units.Select(u => (c, u)))];
    private int _unit, _lesson, _player;
    private uint _unitsId, _lessonsId;
    private bool _placed;
    private string[] _playerNames = [];
    private IReadOnlyList<Profile>? _playersOf;
    // The card's preview of the lesson's song links: for which lesson and player, at which index size.
    private (string Lesson, int Player, int Songs) _previewOf;
    private string[] _preview = [];

    private string T(Text text) => text.Fill(shell.T(text.Key));

    public void Draw(Gui ui, bool active)
    {
        var app = shell.App;
        var settings = app.Settings;
        _player = Math.Clamp(_player, 0, Math.Max(0, settings.Roster.Players.Count - 1));
        var profile = settings.Roster.ProfileOf(_player);
        var progress = app.Progress;
        // The lessons offered are those of the player's kind of instrument; what was done is kept per kind too.
        var kind = _kind = Instruments.Of(settings.Roster.Seats, _player).Kind;
        bool Done(string id) => progress.Lesson(profile.Id, kind, id) is { Done: true };
        var next = Curriculum.Next(Done, kind);
        if (!_placed && next is not null)
        {
            // Open on where the player is along the path.
            _placed = true;
            _unit = Math.Max(0, _units.FindIndex(u => u.Unit.Lessons.Contains(next)));
            _lesson = Math.Max(0, _units[_unit].Unit.Lessons.ToList().IndexOf(next));
        }

        var theme = ui.Theme;
        var content = ui.Page;
        var left = MathF.Round(Math.Clamp(content.W * 0.27f, 260, 380));
        var middle = MathF.Round(Math.Clamp(content.W * 0.33f, 300, 460));

        // The units, grouped by course.
        ui.BeginPanel(new RectF(content.X, content.Y, left, content.H));
        ui.Label(shell.T("learnui.title"), TextStyle.Title);
        ui.FocusByDefault();
        if (next is not null && ui.Button($"{shell.T("learnui.continue")}: {T(next.Title)}", primary: true)) Open(next);
        if (ui.Button(shell.T("reference.title"))) shell.Screens.Push(new ReferenceScreen(shell));
        _unitsId = ui.Id("units");
        var unitActivated = -1;
        Span<char> text = stackalloc char[24];
        var range = ui.BeginList("units", _units.Count, ref _unit, Math.Max(theme.RowHeight * 3, ui.Remaining));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) unitActivated = i;
            var (course, unit) = _units[i];
            var first = i == 0 || _units[i - 1].Course != course;
            var done = unit.Lessons.Count(l => Done(l.Id));
            ui.TextIn(new RectF(row.X, row.Y, row.W - 64, row.H), T(unit.Title), unit.Lessons.Any(Offered) ? theme.Text : theme.TextDim);
            text.TryWrite($"{done}/{unit.Lessons.Count}", out var n);
            ui.TextIn(new RectF(row.Right - 60, row.Y, 60, row.H), first ? T(course.Title) : text[..n], first ? theme.Accent : theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        ui.EndPanel();
        if (unitActivated >= 0) { _lesson = 0; ui.Focus = _lessonsId; }

        // The unit's lessons.
        var (_, shown) = _units[Math.Clamp(_unit, 0, _units.Count - 1)];
        var lessons = shown.Lessons;
        _lesson = Math.Clamp(_lesson, 0, lessons.Count - 1);
        var mx = content.X + left + 20;
        ui.BeginPanel(new RectF(mx, content.Y, middle, content.H));
        ui.Label(T(shown.Title), TextStyle.Heading);
        ui.Space(6);
        _lessonsId = ui.Id("lessons");
        var activated = -1;
        range = ui.BeginList("lessons", lessons.Count, ref _lesson, Math.Max(theme.RowHeight * 3, ui.Remaining));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) activated = i;
            var lesson = lessons[i];
            var done = progress.Lesson(profile.Id, kind, lesson.Id);
            ui.TextIn(new RectF(row.X, row.Y, row.W - 120, row.H), T(lesson.Title), Offered(lesson) ? theme.Text : theme.TextDisabled);
            ui.TextIn(new RectF(row.Right - 120, row.Y, 120, row.H), State(lesson, done), StateColor(theme, lesson, done), TextStyle.Small, Align.Right);
        }
        ui.EndList();
        ui.EndPanel();
        if (activated >= 0 && Offered(lessons[activated])) Open(lessons[activated]);

        // The focused lesson's card.
        var lessonShown = lessons[_lesson];
        var cx = mx + middle + 20;
        ui.BeginPanel(new RectF(cx, content.Y, content.Right - cx, content.H), frame: true);
        DrawCard(ui, lessonShown, progress.Lesson(profile.Id, kind, lessonShown.Id));
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (ui.Focus != _unitsId && ui.Focus != _lessonsId && ui.Focus != 0) ui.Focus = _lessonsId;
        else if (ui.Focus == _lessonsId) ui.Focus = _unitsId;
        else shell.Screens.Pop();
    }

    private void DrawCard(Gui ui, Lesson lesson, LessonProgress? done)
    {
        var settings = shell.App.Settings;
        ui.Label(T(lesson.Title), TextStyle.Heading);
        ui.Label($"{lesson.Id} · {T(Curriculum.UnitOf(lesson.Id).Title)} · ≈ {lesson.Minutes} min", TextStyle.Small, dim: true);
        ui.Space(6);
        ui.Paragraph(T(lesson.Summary));
        ui.Space(10);
        if (!Offered(lesson))
        {
            ui.Paragraph(shell.T("learnui.later"), TextStyle.Small, dim: true);
            return;
        }
        if (done is { Best: >= 0 } p) ui.Label($"{shell.T("learnui.best")}: {p.Best * 100:0} %   {shell.T("learnui.last")}: {p.Last * 100:0} %", TextStyle.Small);
        if (done is { Done: true }) ui.Label(shell.T("learnui.done"), TextStyle.Small, dim: true);
        // Who takes the lesson, when several play.
        var players = settings.Roster.Players;
        if (players.Count > 1)
        {
            if (!ReferenceEquals(players, _playersOf))
            {
                _playersOf = players;
                _playerNames = [.. players.Select(x => x.Name)];
            }
            ui.Choice(shell.T("learnui.player"), ref _player, _playerNames);
        }
        if (_player >= settings.Roster.Seats.Count) ui.Paragraph(shell.T("learnui.noseat"), TextStyle.Small, dim: true);
        DrawPreview(ui, lesson);
        ui.Space(6);
        if (ui.Button(done is { Step: > 0, Done: false } ? shell.T("learnui.resume") : shell.T("learnui.start"), primary: true)) Open(lesson);
    }

    /// <summary>The lesson's first song links (docs/learn.md §1), as its "In your songs" step would list them.</summary>
    private void DrawPreview(Gui ui, Lesson lesson)
    {
        var index = shell.App.LearnIndex;
        var key = (lesson.Id, _player, index.Count);
        if (key != _previewOf)
        {
            _previewOf = key;
            _preview = [];
            var context = Lessons.ContextOf(shell.App.Settings, _player);
            if (index.Count > 0 && lesson.SongLinks(context) is { } step)
                _preview = [.. index.Find(step.Queries, context, shell.App.Settings.Roster.ProfileOf(_player).Id, count: 2, plain: step.Plain, audio: step.Audio)
                    .Select(link => LessonScreen.LinkLine(shell, link))];
        }
        if (_preview.Length == 0) return;
        ui.Space(6);
        ui.Label(shell.T("learnui.card.songs"), TextStyle.Small, dim: true);
        foreach (var line in _preview) ui.Label(line, TextStyle.Small);
    }

    private InstrumentKind _kind;
    /// <summary>Written, and for the player's kind of instrument.</summary>
    private bool Offered(Lesson lesson) => lesson.Ready && lesson.Fits(_kind);

    private string State(Lesson lesson, LessonProgress? p)
    {
        if (!Offered(lesson)) return shell.T("learnui.state.later");
        if (p is null) return "";
        if (p.Done) return p.Best >= 0 ? $"✓ {p.Best * 100:0} %" : "✓";
        return shell.T("learnui.state.started");
    }

    private System.Numerics.Vector4 StateColor(Theme theme, Lesson lesson, LessonProgress? p) =>
        !Offered(lesson) ? theme.TextDisabled : p is { Done: true } ? theme.Good : theme.TextDim;

    private void Open(Lesson lesson)
    {
        if (!Offered(lesson)) return;
        shell.Screens.Push(new LessonScreen(shell, lesson, _player));
    }
}
