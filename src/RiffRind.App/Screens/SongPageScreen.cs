using RiffRind.AppCore;
using RiffRind.Learn;
using RiffRind.Learn.Index;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// A song from the inside, for one part at a time: on the left the whole song and its sections, each with what it is
/// about and the player's best; on the right the chosen one: its chords with the song's own fingering, what it asks of
/// the player with the lesson for each, and the ways into it (practice it, listen to it). Opened from the song list (the song is read in the
/// background first) and from the pause menu (the song being played: then there is nothing to listen to, and
/// practicing leaves the run).
/// </summary>
internal sealed class SongPageScreen : IScreen
{
    private readonly ShellContext _shell;
    private readonly LibraryEntry _entry;
    private readonly SongPreview _preview;
    private readonly string _subtitle;
    /// <summary>The part each player plays, by name; the page shows the first one's.</summary>
    private readonly string?[] _parts;
    /// <summary>How many screens are between this one and the song list when a song is being played (the menu, the run); 0: none is.</summary>
    private readonly int _over;
    private readonly string[] _partNames;
    private int _part;
    private SongLoad? _loading;
    private Song? _song;
    private string? _error;

    private Task<SongOutline>? _reading;
    private SongOutline? _outline;
    private Row[] _rows = [];
    private int _selected;
    /// <summary>Where the song stands (chart time) when it is being played: the page opens on that section.</summary>
    private readonly double _at = double.NaN;
    /// <summary>The section that is heard.</summary>
    private int? _listening;
    private int _progressVersion = -1;
    private BestGrade[] _grades = [];
    private double[] _best = [];
    private string _tempo = "", _key = "", _tuning = "", _file = "";

    /// <summary>A section's words, made once.</summary>
    private sealed record Row(string Time, string About, string Span, string Pace, string Key, string[] ChordIds);
    /// <summary>What a row asks for, worded; made again when a lesson is done.</summary>
    private sealed record AskRow(SongAsk Ask, string What, string Value);
    private AskRow[][] _asks = [];

    /// <param name="loading">The song being read (<see cref="AppHost.LoadSong"/>).</param>
    /// <param name="parts">The part each player would play, by name (null: what each played last).</param>
    public SongPageScreen(ShellContext shell, LibraryEntry entry, SongLoad loading, string?[]? parts = null) : this(shell, entry, parts, 0) => _loading = loading;

    /// <summary>The page of the song being played, over its menu.</summary>
    /// <param name="over">How many screens the run takes up (the menu and the Play screen).</param>
    public SongPageScreen(ShellContext shell, LibraryEntry entry, Song song, int over)
        : this(shell, entry, [.. shell.App.Session.Parts.Select(p => p.Part.Name)], over)
    {
        _at = shell.App.Session.ChartTime;
        Read(song);
    }

    private SongPageScreen(ShellContext shell, LibraryEntry entry, string?[]? parts, int over)
    {
        _shell = shell;
        _entry = entry;
        _over = over;
        _preview = new SongPreview(shell.App);
        _subtitle = entry.Album.Length == 0 ? entry.Artist
            : shell.T(entry.Year > 0 ? "songpage.from.year" : "songpage.from", ("artist", entry.Artist), ("album", entry.Album), ("year", $"{entry.Year}"));
        _partNames = shell.PartNames(entry.Parts);
        var players = Math.Max(1, shell.App.Settings.Roster.Players.Count);
        _parts = parts ?? [.. Enumerable.Range(0, players).Select(k => shell.App.DefaultPart(entry, entry.Parts, k)).Select(p => p >= 0 ? entry.Parts[p].Name : null)];
        _part = Math.Max(0, entry.Parts.FindIndex(p => p.Name == _parts.FirstOrDefault()));
    }

    private AppHost App => _shell.App;
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);
    private bool Running => _over > 0;

    public void Leave() => _preview.Stop();

    public void Draw(Gui ui, bool active)
    {
        Load();
        ui.PageHeader(_entry.Title);
        var page = ui.Page;
        ui.BeginPanel(page with { H = TopHeight });
        DrawTop(ui);
        ui.EndPanel();
        var body = page with { Y = page.Y + TopHeight + ui.Theme.Gap * 2, H = page.H - TopHeight - ui.Theme.Gap * 2 };
        if (_outline is { } outline && _song is { } song)
        {
            var listWidth = MathF.Round(body.W * ListShare);
            ui.BeginPanel(body with { W = listWidth });
            DrawSections(ui, outline);
            ui.EndPanel();
            ui.BeginPanel(new RectF(body.X + listWidth + ui.Theme.ColumnGap, body.Y, body.W - listWidth - ui.Theme.ColumnGap, body.H), frame: true);
            DrawSection(ui, song, RowOf(outline, _selected), _rows[_selected]);
            ui.EndPanel();
        }
        else
        {
            ui.BeginPanel(body);
            if (_error is not null) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), $"{T("songs.failed")}: {_error}", ui.Theme.Bad);
            else if (_entry.Parts.Count == 0) ui.Label(T("songpage.noparts"), dim: true);
            else ui.Label(T("songs.loading"), dim: true);
            ui.EndPanel();
        }
        Listen(active);
        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    // ---- Reading ---------------------------------------------------------------------------------------------------

    private void Load()
    {
        if (_loading is not null && _loading.Finished(out var song, out _error))
        {
            _loading = null;
            if (song is not null) Read(song);
        }
        if (_reading is { IsCompleted: true } done)
        {
            _reading = null;
            _outline = done.GetAwaiter().GetResult();
            Word(_outline);
        }
        if (_outline is { } shown && _progressVersion != App.Progress.Version) Grade(shown);
    }

    /// <summary>Works the chosen part out, off the UI's thread (a long part takes a while).</summary>
    private void Read(Song song)
    {
        _song = song;
        _outline = null;
        _listening = null;
        if (_part >= song.Parts.Count) return;
        var part = song.Parts[_part];
        _reading = Task.Run(() =>
        {
            LessonsAbout.Of(default); // (made once, from every lesson: not on the UI's thread either)
            return SongOutline.Of(song, part);
        });
    }

    private void Word(SongOutline outline)
    {
        var song = _song!;
        _rows = [.. Listed(outline).Select(s => new Row(
            Format.Clock(s.Section.Start), About(s), T("songpage.span", ("from", Format.Clock(s.Section.Start)), ("to", Format.Clock(s.Section.End))),
            T("songpage.pace.value", ("n", s.AttacksPerSecond)), s.Key?.Name() ?? NoFact, [.. s.Chords.Select(c => "##" + c.Name)]))];
        // On the whole song; while it is played, on the section it is in.
        _selected = double.IsNaN(_at) ? 0 : outline.Sections.Count(s => s.Section.Start <= _at);
        double slow = song.Tempos.Count > 0 ? song.Tempos.Min(t => t.Bpm) : 0, fast = song.Tempos.Count > 0 ? song.Tempos.Max(t => t.Bpm) : 0;
        _tempo = fast <= 0 ? NoFact : Math.Round(slow) == Math.Round(fast) ? T("songs.fact.bpm", ("bpm", fast)) : T("songpage.tempo.range", ("slow", slow), ("fast", fast));
        _key = outline.Key?.Name() ?? NoFact;
        _tuning = outline.Part is GuitarPart guitar
            ? guitar.Capo > 0 ? T("songpage.tuning.capo", ("tuning", TuningPresets.NameOf(guitar.Instrument, guitar.Tuning)), ("fret", guitar.Capo)) : TuningPresets.NameOf(guitar.Instrument, guitar.Tuning)
            : _shell.Name(outline.Part.Instrument);
        _file = T(_entry.BuiltIn ? "songpage.file.builtin" : "songpage.file", ("format", _shell.FormatName(_entry.Format)), ("file", Path.GetFileName(_entry.Path)), ("n", outline.Part.NoteCount));
        _progressVersion = -1;
    }

    /// <summary>The list's rows: the whole song, then its sections.</summary>
    private static IEnumerable<OutlineSection> Listed(SongOutline outline) => outline.Sections.Prepend(outline.Whole);
    private static OutlineSection RowOf(SongOutline outline, int row) => row == 0 ? outline.Whole : outline.Sections[row - 1];
    private static bool IsWhole(OutlineSection section) => section.Index < 0;

    /// <summary>What a section is about, in the list's one line.</summary>
    private string About(OutlineSection s) => IsWhole(s) ? T("songpage.whole.about") : s.Subject switch
    {
        SectionSubject.Chords => string.Join(" ", s.Chords.Select(c => c.Name)),
        SectionSubject.Scale => s.Scales[0].Name,
        SectionSubject.Technique => TechniqueName(s.Techniques[0].Name),
        SectionSubject.Notes => T("songpage.about.notes"),
        _ => T("songpage.about.rest"),
    };

    private string TechniqueName(string name) => T("technique." + name.ToLowerInvariant());

    private void Grade(SongOutline outline)
    {
        _progressVersion = App.Progress.Version;
        var players = App.Settings.Roster.Players;
        var done = players.Count > 0 ? App.Progress.Of(players[0].Id, PartKey.Of(_entry, outline.Part)) : null;
        _best = [.. Listed(outline).Select(s => IsWhole(s) ? done is { Plays: > 0 } ? done.Best : -1 : done?.Sections.GetValueOrDefault(ProgressStore.SectionKey(s.Section))?.Best ?? -1)];
        _grades = [.. _best.Select(Practice.Grade)];
        // The lessons are the first player's, as everything here: for their kind of instrument, ticked as they did them.
        var kind = Instruments.Of(App.Settings.Roster.Seats, 0).Kind;
        var profile = App.Settings.Roster.ProfileOf(0);
        bool Learned(string id) => App.Progress.Lesson(profile.Id, kind, id) is { Done: true };
        _asks = [.. Listed(outline).Select(s => SongLessons.Of(s, outline.Part.Instrument.Kind == kind ? kind : null, Learned, missingFirst: IsWhole(s)).Select(Ask).ToArray())];
    }

    private AskRow Ask(SongAsk ask) => new(ask,
        ask.Kind == SubjectKind.Technique ? T("songpage.ask.technique", ("name", TechniqueName(ask.Words)), ("n", ask.Count)) : ask.Words,
        ask.Lesson is { } lesson ? lesson.Title.Fill(T(lesson.Title.Key)) : ask.Scale is not null ? T("songpage.lookup") : "");

    // ---- Drawing ---------------------------------------------------------------------------------------------------

    private const float TopHeight = 104, ListShare = 0.42f, SectionRow = 40, TimeWidth = 48, NameShare = 0.36f, GradeWidth = 4;
    private const string NoFact = "–";

    /// <summary>The cover, the song's facts, whose part it is, and the ways to play all of it.</summary>
    private void DrawTop(Gui ui)
    {
        var theme = ui.Theme;
        var row = ui.Reserve(TopHeight);
        ui.Cover(row with { W = TopHeight }, _shell.Art.Of(_entry), _entry.Artist.Length > 0 ? _entry.Artist : _entry.Title, lit: true);
        ui.BeginPanel(new RectF(row.X + TopHeight + 16, row.Y, row.W - TopHeight - 16, row.H));
        ui.BeginColumn(0, 2);
        ui.Label(_subtitle);
        ui.Space(FactsDrop);
        ui.BeginRow([0, 0, 0, 0], FactsHeight);
        ui.Fact(T("songs.fact.length"), _length ??= Format.Clock(_entry.Length));
        ui.Fact(T("songs.fact.tempo"), _tempo);
        ui.Fact(T("songpage.key"), _key);
        ui.Fact(T(_outline is { Part: not GuitarPart } ? "songpage.instrument" : "songpage.tuning"), _tuning);
        ui.EndRow();
        ui.EndColumn();
        ui.BeginColumn(1, 2);
        // (Until the sections are there for the first time, keys meant for them would land here.)
        ui.BeginDisabled(!_focused);
        if (_partNames.Length > 0 && ui.Choice(T("songs.part"), ref _part, _partNames))
        {
            if (_parts.Length > 0) _parts[0] = _entry.Parts[_part].Name;
            if (_song is { } song) Read(song);
        }
        ui.EndDisabled();
        if (!Running)
        {
            ui.BeginDisabled(!_focused || _shell.Opening || _song is null || _partNames.Length == 0);
            ui.BeginRow([0, 0]);
            if (ui.Button(T(_shell.Opening ? "songs.loading" : "songs.play"), primary: true)) Open(practice: false);
            if (ui.Button(T("songs.practice"))) Open(practice: true);
            ui.EndRow();
            ui.EndDisabled();
        }
        ui.EndColumn();
        ui.EndColumns();
        ui.EndPanel();
    }
    private const float FactsHeight = 50, FactsDrop = 12;
    private string? _length;

    private void DrawSections(Gui ui, SongOutline outline)
    {
        var theme = ui.Theme;
        var foot = theme.SmallSize * 1.5f;
        // (The sections come after the page opened: the focus goes to them once, when they are there.)
        if (!_focused) ui.Focus = ui.Id("sections");
        _focused = true;
        var before = _selected;
        var range = ui.BeginList("sections", _rows.Length, ref _selected, Math.Max(SectionRow * 2, ui.Remaining - foot - theme.Gap), SectionRow);
        for (var i = range.First; i < range.End; i++)
        {
            var section = RowOf(outline, i);
            if (ui.ListRow(i, out var row)) ui.FocusNext(); // into the section's panel
            if (_grades[i] != BestGrade.None)
                ui.Draw.Rect(ui.Px(new RectF(row.X - GradeWidth * 2, row.Y + 8, GradeWidth, row.H - 16)), ColorOf(ui, _grades[i]), GradeWidth / 2 * ui.Unit);
            var name = new RectF(row.X + 4, row.Y, row.W * NameShare, row.H);
            var ink = section.IsPlayed ? theme.Text : theme.TextDisabled;
            ui.TextIn(name, NameOf(section), ink, i == _selected ? TextStyle.Emphasis : TextStyle.Body);
            if (!IsWhole(section)) ui.TextIn(new RectF(name.Right + theme.Gap, row.Y, TimeWidth, row.H), _rows[i].Time, section.IsPlayed ? theme.TextDim : theme.TextDisabled, TextStyle.Small);
            var about = name.Right + theme.Gap + TimeWidth;
            ui.TextIn(new RectF(about, row.Y, row.Right - about, row.H), _rows[i].About, section.IsPlayed ? theme.TextDim : theme.TextDisabled, TextStyle.Small);
        }
        ui.EndList();
        if (before != _selected) _listening = null;
        ui.Label(_file, TextStyle.Small, dim: true);
    }

    private bool _focused;
    private string NameOf(OutlineSection section) => IsWhole(section) ? T("songpage.whole") : section.Name;

    private static System.Numerics.Vector4 ColorOf(Gui ui, BestGrade grade) => grade switch
    {
        BestGrade.Good => ui.Theme.Good,
        BestGrade.Fair => ui.Theme.Warn,
        BestGrade.Poor => ui.Theme.Bad,
        _ => ui.Theme.TextDim,
    };

    private void DrawSection(Gui ui, Song song, OutlineSection section, Row words)
    {
        var theme = ui.Theme;
        var line = ui.Reserve(theme.Size(TextStyle.Heading) * 1.4f);
        ui.TextIn(line, NameOf(section), theme.Text, TextStyle.Heading);
        ui.TextIn(line, words.Span, theme.TextDim, TextStyle.Small, Align.Right);
        if (!section.IsPlayed)
        {
            ui.Label(T("songpage.rest"), dim: true);
            return;
        }
        ui.BeginRow([0, 0, 0], FactsHeight);
        ui.Fact(T("songpage.best"), _best[_selected] >= 0 ? T("pause.result.percent", ("percent", _best[_selected] * 100)) : NoFact);
        ui.Fact(T("songpage.pace"), words.Pace);
        ui.Fact(T("songpage.key"), words.Key);
        ui.EndRow();
        // (The whole song's ways in are at the top of the page.)
        if (!IsWhole(section)) DrawWays(ui, song, section);
        ui.Space(theme.Gap);
        ui.BeginScroll(IsWhole(section) ? "whole" : "section", ui.Remaining);
        if (IsWhole(section)) DrawAsks(ui, "songpage.asks.whole");
        if (section.Chords.Count > 0) DrawChords(ui, section, words);
        if (section.Chords.Count > 1 && section.Progression.Length > 0)
        {
            Heading(ui, "songpage.progression");
            ui.Paragraph(section.Progression);
            ui.Space(theme.Gap);
        }
        if (!IsWhole(section)) DrawAsks(ui, "songpage.asks");
        ui.EndScroll();
    }

    /// <summary>What it asks of the player, each with the lesson for it; a scale without one can be looked up.</summary>
    private void DrawAsks(Gui ui, string title)
    {
        var asks = _asks[_selected];
        if (asks.Length == 0) return;
        ui.BeginGroup(T(title));
        for (var i = 0; i < asks.Length; i++)
        {
            var (ask, what, value) = asks[i];
            ui.PushId(i);
            if (ask.Lesson is { } lesson)
            {
                if (ui.ValueRow(what, value, ticked: ask.Done)) OpenLesson(lesson);
            }
            else if (ask.Scale is { } scale && OnGuitar)
            {
                if (ui.ValueRow(what, value)) LookUp(new ReferenceScreen(_shell, scale.Root, scale.Kind));
            }
            else
            {
                ui.InfoRow(what, "");
            }
            ui.PopId();
        }
        ui.EndGroup();
        ui.Space(ui.Theme.Gap);
    }

    /// <summary>The reference shows chords and scales on a guitar's neck.</summary>
    private bool OnGuitar => _outline is { Part: GuitarPart };

    private void LookUp(ReferenceScreen reference)
    {
        _preview.Stop();
        _listening = null;
        _shell.Screens.Push(reference);
    }

    /// <summary>Opens a lesson over this page; a song that is being played is left for it, after asking.</summary>
    private void OpenLesson(Lesson lesson)
    {
        _preview.Stop();
        _listening = null;
        if (!Running)
        {
            _shell.Screens.Push(new LessonScreen(_shell, lesson, 0));
            return;
        }
        _shell.Confirm(T("songpage.leave", ("lesson", lesson.Title.Fill(T(lesson.Title.Key)))), T("songpage.leave.body"), T("songpage.leave.deed"), () =>
        {
            _shell.Screens.Pop(1 + _over);
            _shell.Screens.Push(new LessonScreen(_shell, lesson, 0));
        });
    }

    /// <summary>Practice the section, listen to it.</summary>
    private void DrawWays(Gui ui, Song song, OutlineSection section)
    {
        ui.BeginDisabled(_shell.Opening);
        ui.BeginRow(song.Audio is not null && !Running ? [0, 0] : [0]);
        if (ui.Button(T("songpage.practice"), primary: Running)) PracticeOn(section.Index);
        if (song.Audio is not null && !Running)
        {
            ui.BeginDisabled(!App.Engine.IsRunning);
            if (ui.Button(T(_listening == section.Index ? "songpage.listen.stop" : "songpage.listen") + "###listen"))
                _listening = _listening == section.Index ? null : section.Index;
            ui.EndDisabled();
        }
        ui.EndRow();
        ui.EndDisabled();
    }

    private void Heading(Gui ui, string key) => ui.Label(T(key), TextStyle.Heading, dim: true);

    /// <summary>
    /// The section's chords as boxes with the shapes the song plays (a press looks the chord up), or their names alone
    /// (a keyboard's).
    /// </summary>
    private void DrawChords(Gui ui, OutlineSection section, Row words)
    {
        Heading(ui, "songpage.chords");
        var theme = ui.Theme;
        var boxes = section.Chords.Any(c => c.Shape is not null);
        var height = boxes ? BoxHeight : theme.RowHeight;
        var mirrored = boxes && App.Settings.Roster.ProfileOf(0).View.Guitar.LeftHanded;
        for (var first = 0; first < section.Chords.Count; first += ChordsAcross)
        {
            var row = ui.Reserve(height);
            var width = (row.W - theme.Gap * (ChordsAcross - 1)) / ChordsAcross;
            for (var i = 0; i < ChordsAcross && first + i < section.Chords.Count; i++)
            {
                var (name, symbol, shape) = section.Chords[first + i];
                var cell = new RectF(row.X + i * (width + theme.Gap), row.Y, width, height);
                if (symbol is { } chord && OnGuitar)
                {
                    if (ui.Button(cell, words.ChordIds[first + i])) LookUp(new ReferenceScreen(_shell, chord));
                }
                else
                {
                    ui.Draw.Rect(ui.Px(cell), theme.Inset, theme.Radius * ui.Unit);
                }
                if (shape is null) ui.TextIn(cell.Inset(6, 0), name, theme.Text, align: Align.Center);
                else ui.ChordDiagram(cell.Inset(4, 6), name, shape.Frets, shape.Fingers, mirrored);
            }
        }
        ui.Space(theme.Gap);
    }
    private const int ChordsAcross = 5;
    private const float BoxHeight = 116;

    // ---- Deeds -----------------------------------------------------------------------------------------------------

    /// <summary>The whole song with everyone's parts, played or practiced.</summary>
    private void Open(bool practice)
    {
        _preview.Stop();
        _listening = null;
        _shell.Open(_entry, _parts, practice, _song);
    }

    /// <summary>Practice on one section; a song that is being played is left for it.</summary>
    private void PracticeOn(int section)
    {
        if (_song is not { } song) return;
        _preview.Stop();
        _listening = null;
        if (Running) _shell.Screens.Pop(1 + _over); // this page and the run: what was played is kept
        _shell.Practice(_entry, song, _parts, section);
    }

    private void Listen(bool active)
    {
        if (Running) return; // (the sound is the run's)
        if (!active || _preview.Done || _shell.Opening) _listening = null;
        if (_listening is { } k && _outline is { } outline) _preview.Update(_song, (outline.Sections[k].Section.Start, outline.Sections[k].Seconds));
        else if (_preview.Playing || _preview.Done) _preview.Stop();
    }
}
