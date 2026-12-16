using RiffRind.AppCore;
using RiffRind.Learn;
using RiffRind.Music;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// Learn (docs/learn.md §1): the courses as tabs, the shown course's units on the left, the focused unit's lessons in
/// the middle, the focused lesson's card on the right. "Continue" opens the next lesson of the suggested path. Every lesson is open
/// (D2); those not written yet are listed, dimmed. The player whose progress is shown is chosen on the card when
/// several play.
/// </summary>
internal sealed class LearnScreen(ShellContext shell) : IScreen
{

    private int _course, _unit, _lesson, _player;
    private uint _unitsId, _lessonsId;
    private bool _placed;
    private string[] _playerNames = [];
    private IReadOnlyList<Profile>? _playersOf;
    // The card's preview of the lesson's song links: for which lesson and player, at which index size.
    private (string Lesson, int Player, int Songs) _previewOf;
    private string[] _preview = [];
    /// <summary>"12 min" for each length a lesson has, worded once.</summary>
    private readonly Dictionary<int, string> _minutes = [];
    // The courses' tabs with how far the player is in each: for which player, kind and state of the progress.
    private (string Profile, InstrumentKind Kind, int Version) _tabsOf = ("\0", default, -1);
    private readonly string[] _tabs = new string[Curriculum.Courses.Count];
    private string _continue = "", _continueOf = "\0";
    private string _factBest = NoFact, _factLast = NoFact, _factTime = NoFact, _factsOf = "\0";
    private const string NoFact = "–";
    /// <summary>A unit's and a lesson's row (the unit's has its progress under its name), the state's icon and the card's facts (units).</summary>
    private const float UnitRow = 48, StateIcon = 18, FactHeight = 50;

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
        var courses = Curriculum.Courses;
        if (!_placed && next is not null)
        {
            // Open on where the player is along the path.
            _placed = true;
            for (var c = 0; c < courses.Count; c++)
            {
                for (var u = 0; u < courses[c].Units.Count; u++)
                    if (courses[c].Units[u].Lessons.Contains(next)) (_course, _unit, _lesson) = (c, u, courses[c].Units[u].Lessons.ToList().IndexOf(next));
            }
        }
        if (_tabsOf != (profile.Id, kind, progress.Version))
        {
            _tabsOf = (profile.Id, kind, progress.Version);
            for (var c = 0; c < courses.Count; c++)
            {
                var all = courses[c].Units.SelectMany(u => u.Lessons).Where(Offered).ToList();
                _tabs[c] = shell.T("learnui.course", ("name", T(courses[c].Title)), ("done", all.Count(l => Done(l.Id))), ("of", all.Count));
            }
        }
        if (next is not null && next.Id != _continueOf) (_continue, _continueOf) = (shell.T("learnui.continue.to", ("title", T(next.Title))), next.Id);

        var theme = ui.Theme;
        // In the header: on with the path, and the reference.
        var header = ui.PageHeader(shell.T("learnui.title"));
        var reference = MathF.Ceiling(ui.TextWidth(shell.T("reference.title"))) + 36;
        var onward = next is null ? 0 : Math.Min(MathF.Ceiling(ui.TextWidth(_continue, TextStyle.Heading)) + 36, Math.Max(0, header.W - reference - theme.Gap));
        ui.BeginPanel(new RectF(header.X, header.CenterY - theme.RowHeight / 2, header.W, theme.RowHeight));
        ui.BeginRow([0, reference, onward]);
        ui.Reserve();
        if (ui.Button(shell.T("reference.title"))) shell.Screens.Push(new ReferenceScreen(shell));
        if (next is not null && ui.Button(_continue, primary: true)) Open(next);
        ui.EndRow();
        ui.EndPanel();

        if (ui.PageTabs("courses", ref _course, _tabs)) (_unit, _lesson) = (0, 0);
        _course = Math.Clamp(_course, 0, courses.Count - 1);
        var units = courses[_course].Units;
        _unit = Math.Clamp(_unit, 0, units.Count - 1);

        var content = ui.Page;
        var left = MathF.Round(Math.Clamp(content.W * 0.27f, 260, 380));
        var middle = MathF.Round(Math.Clamp(content.W * 0.33f, 300, 460));

        // The course's units, each with how much of it is done.
        ui.BeginPanel(new RectF(content.X, content.Y, left, content.H));
        ui.FocusByDefault();
        _unitsId = ui.Id("units");
        var unitActivated = -1;
        Span<char> text = stackalloc char[24];
        var range = ui.BeginList("units", units.Count, ref _unit, Math.Max(UnitRow * 3, ui.Remaining), UnitRow);
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) unitActivated = i;
            var unit = units[i];
            int done = 0, offered = 0;
            foreach (var lesson in unit.Lessons)
            {
                if (!Offered(lesson)) continue;
                offered++;
                if (Done(lesson.Id)) done++;
            }
            ui.TextIn(new RectF(row.X, row.Y + 2, row.W - 52, row.H - 14), T(unit.Title), offered > 0 ? theme.Text : theme.TextDim, i == _unit ? TextStyle.Emphasis : TextStyle.Body);
            text.TryWrite($"{done}/{offered}", out var n);
            ui.TextIn(new RectF(row.Right - 52, row.Y + 2, 52, row.H - 14), text[..n], theme.TextDim, TextStyle.Small, Align.Right);
            if (offered > 0) ui.ProgressLine(row with { H = row.H - 4 }, (float)done / offered);
        }
        ui.EndList();
        ui.EndPanel();
        if (unitActivated >= 0) { _lesson = 0; ui.Focus = _lessonsId; }

        // The unit's lessons: what state each is in, and how long it takes.
        var shown = units[_unit];
        var lessons = shown.Lessons;
        _lesson = Math.Clamp(_lesson, 0, lessons.Count - 1);
        var mx = content.X + left + theme.ColumnGap;
        ui.BeginPanel(new RectF(mx, content.Y, middle, content.H));
        _lessonsId = ui.Id("lessons");
        var activated = -1;
        range = ui.BeginList("lessons", lessons.Count, ref _lesson, Math.Max(theme.RowHeight * 3, ui.Remaining));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) activated = i;
            var lesson = lessons[i];
            var done = progress.Lesson(profile.Id, kind, lesson.Id);
            var offered = Offered(lesson);
            var (icon, color) = !offered ? (Icon.Lock, theme.TextDisabled) : done is { Done: true } ? (Icon.Check, theme.Good) : done is { Step: > 0 } ? (Icon.CircleDot, theme.Warn) : (Icon.None, theme.TextDim);
            if (icon != Icon.None) ui.Icon(icon, new RectF(row.X, row.CenterY - StateIcon / 2, StateIcon, StateIcon), color);
            ui.TextIn(new RectF(row.X + StateIcon + 10, row.Y, row.W - StateIcon - 10 - 64, row.H), T(lesson.Title), offered ? theme.Text : theme.TextDisabled);
            if (!_minutes.TryGetValue(lesson.Minutes, out var minutes)) _minutes[lesson.Minutes] = minutes = shell.T("learnui.minutes", ("n", lesson.Minutes));
            ui.TextIn(new RectF(row.Right - 60, row.Y, 60, row.H), minutes, offered ? theme.TextDim : theme.TextDisabled, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        ui.EndPanel();
        if (activated >= 0 && Offered(lessons[activated])) Open(lessons[activated]);

        // The focused lesson's card.
        var lessonShown = lessons[_lesson];
        var cx = mx + middle + theme.ColumnGap;
        ui.BeginPanel(new RectF(cx, content.Y, content.Right - cx, content.H), frame: true);
        DrawCard(ui, lessonShown, progress.Lesson(profile.Id, kind, lessonShown.Id));
        ui.EndPanel();

        ui.HintBar(NavHints.Form);
        if (!active || !ui.Back()) return;
        if (ui.Focus != _unitsId && ui.Focus != _lessonsId && ui.Focus != 0 && ui.Focus != ui.Id("courses")) ui.Focus = _lessonsId;
        else if (ui.Focus == _lessonsId) ui.Focus = _unitsId;
        else shell.Screens.Pop();
    }

    private void DrawCard(Gui ui, Lesson lesson, LessonProgress? done)
    {
        var settings = shell.App.Settings;
        ui.Label(T(lesson.Title), TextStyle.Heading);
        ui.Paragraph(T(lesson.Summary));
        ui.Space(6);
        if (!Offered(lesson))
        {
            // (Written, for another kind of instrument: not the same as not written.)
            ui.Paragraph(shell.T(lesson.Ready ? "learnui.other" : "learnui.later"), TextStyle.Small, dim: true);
            return;
        }
        var of = $"{lesson.Id}|{done?.Best}|{done?.Last}";
        if (of != _factsOf)
        {
            _factsOf = of;
            _factTime = shell.T("learnui.fact.minutes", ("n", lesson.Minutes));
            _factBest = done is { Best: >= 0 } ? shell.T("learnui.fact.percent", ("n", done.Best * 100)) : NoFact;
            _factLast = done is { Last: >= 0 } ? shell.T("learnui.fact.percent", ("n", done.Last * 100)) : NoFact;
        }
        ui.BeginRow([0, 0, 0], FactHeight);
        ui.Fact(shell.T("learnui.fact.time"), _factTime);
        ui.Fact(shell.T("learnui.fact.best"), _factBest);
        ui.Fact(shell.T("learnui.fact.last"), _factLast);
        ui.EndRow();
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
        ui.BeginActions(44);
        if (ui.Button(done is { Step: > 0, Done: false } ? shell.T("learnui.resume") : shell.T("learnui.start"), primary: true)) Open(lesson);
        ui.EndActions();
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
            {
                _preview = [.. index.Find(step.Queries, context, shell.App.Settings.Roster.ProfileOf(_player).Id, count: 2, plain: step.Plain, audio: step.Audio)
                    .Select(link => LessonScreen.LinkLine(shell, link))];
            }
        }
        if (_preview.Length == 0) return;
        ui.Space(6);
        ui.Label(shell.T("learnui.card.songs"), TextStyle.Small, dim: true);
        foreach (var line in _preview) ui.Label(line, TextStyle.Small);
    }

    private InstrumentKind _kind;
    /// <summary>Written, and for the player's kind of instrument.</summary>
    private bool Offered(Lesson lesson) => lesson.Ready && lesson.Fits(_kind);

    private void Open(Lesson lesson)
    {
        if (!Offered(lesson)) return;
        shell.Screens.Push(new LessonScreen(shell, lesson, _player));
    }
}
