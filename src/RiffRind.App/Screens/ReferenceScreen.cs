using RiffRind.App.Panels;
using RiffRind.AppCore;
using RiffRind.Learn;
using RiffRind.Learn.Guitar;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs.Guitar;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The Reference (docs/learn.md §1): look up a chord (every fingering in the gear's tuning), a scale (whole neck or one
/// of its five shapes, degrees or names), the intervals around a note, a key (the circle of fifths and its chords).
/// Everything sounds through the first seat's tone. Opened from Learn; <c>--screen reference[:chords|scales|intervals|keys]</c>.
/// </summary>
internal sealed class ReferenceScreen : IScreen
{

    public enum Page { Chords, Scales, Intervals, Keys }

    private readonly ShellContext _shell;
    private readonly GuitarContext _context;
    private readonly LessonBuilder _b;
    private readonly string[] _pages, _kinds, _scales, _shapes, _labels, _strings, _frets, _intervals, _modes;
    private int _page, _root, _kind, _scale, _shape, _label, _string, _fret = 3, _interval = 7, _mode;
    private (int, int, int, int, int, int, int, int, int, int) _builtFor = (-1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    private Figure? _top, _bottom;
    private Figure? _playing;
    private RiffRind.Songs.Song? _intervalSound;
    private string _heading = "";
    private string[] _facts = [];

    public ReferenceScreen(ShellContext shell, Page page = Page.Chords)
    {
        _shell = shell;
        _page = (int)page;
        // (The reference is the guitar's: chords, scales and intervals on a neck. The first player's, or a standard one.)
        _context = Lessons.ContextOf(shell.App.Settings, 0) as GuitarContext ?? GuitarContext.Standard;
        _b = new LessonBuilder("reference", _context);
        _pages = [shell.T("reference.chords"), shell.T("reference.scales"), shell.T("reference.intervals"), shell.T("reference.keys")];
        _kinds = [.. ChordQuality.All.Select(q => q.Suffix.Length == 0 ? shell.T("reference.kind.major") : q.Suffix == "m" ? shell.T("reference.kind.minor") : q.Suffix)];
        _scales = [.. Reference.Scales.Select(s => Reference.Title(s.Name))];
        _shapes = [shell.T("reference.wholeneck"), .. Enumerable.Range(1, 5).Select(i => shell.T("reference.shape", ("n", i)))];
        _labels = [shell.T("reference.degrees"), shell.T("reference.names")];
        _strings = [.. Enumerable.Range(0, _context.Strings).Select(_context.StringName)];
        _frets = [.. Enumerable.Range(0, 13).Select(f => f.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        _intervals = [.. Enumerable.Range(1, 12).Select(i => Reference.IntervalLongName(i))];
        _modes = [shell.T("reference.kind.major"), shell.T("reference.kind.minor")];
        _root = page == Page.Keys ? 7 : 0;
    }

    /// <summary>Opened on a chord.</summary>
    public ReferenceScreen(ShellContext shell, ChordSymbol chord) : this(shell) =>
        (_root, _kind) = (chord.Root, Math.Max(0, ChordQuality.All.ToList().FindIndex(q => q.Suffix == chord.Quality.Suffix)));

    /// <summary>Opened on a scale: its root (a pitch class) and its kind ("minor pentatonic").</summary>
    public ReferenceScreen(ShellContext shell, int root, string scale) : this(shell, Page.Scales) =>
        (_root, _scale) = (root, Math.Max(0, Reference.Scales.ToList().FindIndex(s => s.Name == scale)));

    public void Draw(Gui ui, bool active)
    {
        ui.PageHeader(_shell.T("reference.title"));
        var content = ui.Page;
        var left = MathF.Round(Math.Clamp(content.W * 0.3f, 280, 400));
        var audition = _shell.App.Audition;
        if (!audition.Playing) _playing = null;

        ui.BeginPanel(new RectF(content.X, content.Y, left, content.H));
        ui.FocusByDefault();
        ui.Choice(_shell.T("reference.page"), ref _page, _pages);
        ui.Space(8);
        switch ((Page)_page)
        {
            case Page.Chords:
                ui.Choice(_shell.T("reference.root"), ref _root, Reference.Roots);
                ui.Choice(_shell.T("reference.kind"), ref _kind, _kinds);
                break;
            case Page.Scales:
                ui.Choice(_shell.T("reference.root"), ref _root, Reference.Roots);
                ui.Choice(_shell.T("reference.scale"), ref _scale, _scales);
                ui.Choice(_shell.T("reference.where"), ref _shape, _shapes);
                ui.Choice(_shell.T("reference.labels"), ref _label, _labels);
                break;
            case Page.Intervals:
                ui.Choice(_shell.T("reference.string"), ref _string, _strings);
                ui.Choice(_shell.T("reference.fret"), ref _fret, _frets);
                ui.Choice(_shell.T("reference.interval"), ref _interval, _intervals);
                break;
            case Page.Keys:
                ui.Choice(_shell.T("reference.root"), ref _root, Reference.Roots);
                ui.Choice(_shell.T("reference.mode"), ref _mode, _modes);
                break;
        }
        Build();
        ui.Space(12);
        var sound = (Page)_page == Page.Intervals ? _intervalSound : (_top?.Sound ?? _bottom?.Sound);
        if (sound is not null && ui.Button(_shell.T("learnui.hear"), primary: true))
        {
            _playing = (Page)_page == Page.Intervals ? null : _top?.Sound is not null ? _top : _bottom;
            if (!audition.Play(sound.Parts[0], 0, sound.Length, 0)) _shell.Ui.Toast(_shell.T("learnui.audio.off"), ToastKind.Warning);
        }
        ui.Space(12);
        ui.Label(_heading, TextStyle.Heading);
        foreach (var line in _facts) ui.Paragraph(line, TextStyle.Small);
        ui.EndPanel();

        // The figures.
        var x = content.X + left + 24;
        var area = new RectF(x, content.Y, content.Right - x, content.H);
        var palette = ShellContext.PaletteOf(_shell.App.Settings.Roster.ProfileOf(0));
        var onTop = _shell.App.Settings.Roster.ProfileOf(0).View.Guitar.LowStringOnTop;
        var now = audition.Time - _shell.App.Session.OutputLatency;
        var y = area.Y + 10;
        foreach (var figure in new[] { _top, _bottom })
        {
            if (figure is null) continue;
            var h = Math.Min(LessonFigures.Height(figure, _context, area.W), (area.H - 20) / (_top is null || _bottom is null ? 1 : 2) - 10);
            LessonFigures.Draw(ui, new RectF(area.X, y, area.W, h), figure, _context, palette, onTop, ReferenceEquals(figure, _playing) ? figure.Sounding(now) : -1);
            y += h + 24;
        }

        ui.HintBar(NavHints.Form);
        if (active && ui.Back())
        {
            audition.Stop();
            _shell.Screens.Pop();
        }
    }

    /// <summary>The figures and facts for what is chosen, made again only when the choice changes.</summary>
    private void Build()
    {
        var chosen = (_page, _root, _kind, _scale, _shape, _label, _string, _fret, _mode, _interval);
        if (chosen == _builtFor) return;
        _builtFor = chosen;
        _playing = null;
        var c = _context;
        switch ((Page)_page)
        {
            case Page.Chords:
                {
                    var chord = new ChordSymbol(_root, ChordQuality.All[_kind]);
                    _heading = chord.Name();
                    _facts = [$"{_shell.T("reference.notes")}: {Reference.ChordNotes(chord)}", $"{_shell.T("reference.degrees")}: {Reference.ChordDegrees(chord)}"];
                    _top = c.IsBass ? null : Reference.Fingerings(_b, chord);
                    _bottom = Reference.ChordTones(c, chord);
                    if (c.IsBass) _facts = [.. _facts, _shell.T("reference.bass")];
                    break;
                }
            case Page.Scales:
                {
                    var scale = Reference.Scales[_scale];
                    _heading = $"{Reference.Roots[_root]} {scale.Name}";
                    _top = Reference.ScaleStrip(_b, _root, scale);
                    _bottom = Reference.ScaleNeck(_b, _root, scale, _shape - 1, names: _label == 1);
                    var facts = new List<string> { $"{_shell.T("reference.degrees")}: {string.Join("  ", scale.Intervals.Select(i => ScaleShapes.Degree(i, scale.Intervals)))}" };
                    if (_shape > 0)
                    {
                        var shape = ScaleShapes.For(c.Tuning, _root, scale.Intervals)[_shape - 1];
                        // A major scale's shapes carry their CAGED letter; the pentatonic in a minor scale starts on the G shape's place.
                        var letter = scale.Intervals.Length == 7 ? shape.Caged(c.Tuning, scale.IsMinor ? 4 : 0) : null;
                        facts.Add(_shell.T("reference.frets", ("low", shape.LowFret), ("high", shape.HighFret)) + (letter is null ? "" : " · " + _shell.T("reference.cagedshape", ("letter", letter))));
                    }
                    _facts = [.. facts];
                    break;
                }
            case Page.Intervals:
                {
                    _heading = _shell.T("reference.intervals.of", ("note", c.NoteName(_string, _fret)));
                    var map = Reference.IntervalMap(c, _string, _fret);
                    // The interval chosen to hear stands out.
                    var chosenName = Reference.IntervalName(_interval + 1);
                    _top = map with { Dots = [.. map.Dots.Select(d => d.Label == chosenName ? d with { Kind = DotKind.Answer } : d)] };
                    _bottom = null;
                    _intervalSound = Reference.IntervalSound(_b, _string, _fret, _interval + 1);
                    _facts = [_shell.T("reference.halfsteps", ("name", chosenName), ("interval", Reference.IntervalLongName(_interval + 1)), ("n", _interval + 1))];
                    break;
                }
            case Page.Keys:
                {
                    var key = new MusicalKey(_root, _mode == 1);
                    _heading = key.Name();
                    _top = Reference.Key(_b, key);
                    _bottom = Reference.ScaleStrip(_b, _root, Scale.Of(key));
                    var sevenths = Harmony.ChordsOf(key, sevenths: true);
                    _facts =
                    [
                        Signature(key),
                    $"{_shell.T("reference.relative")}: {key.Relative.Name()}",
                    $"{_shell.T("reference.sevenths")}: {string.Join("  ", sevenths.Select(ch => ch.Name(key)))}",
                ];
                    break;
                }
        }
    }

    /// <summary>"Key signature: 2 sharps (F♯ C♯)".</summary>
    private string Signature(MusicalKey key)
    {
        var n = Harmony.Signature(key);
        var notes = Reference.SignatureNotes(key);
        var kind = n == 0 ? "none" : (n > 0 ? "sharp" : "flat") + (Math.Abs(n) == 1 ? "" : "s");
        return _shell.T("reference.signature." + kind, ("n", Math.Abs(n)), ("notes", string.Join(' ', notes)));
    }
}
