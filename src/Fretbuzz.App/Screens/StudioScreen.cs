using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The Studio (docs/flows.md): the tone library. The focused tone plays on every seat at once, so moving through the
/// list is trying tones. A tone can be edited (<see cref="ToneScreen"/>), copied, renamed, deleted, made a gear's
/// tone or the default one; what is played can be recorded. Plucks press no buttons here: the guitar is being played.
/// </summary>
internal sealed class StudioScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly ToneEditor _titles;
    private readonly TextBuffer _name = new(64);
    private readonly string[] _modes;
    private readonly string _recordStart, _recordStop;
    private readonly string[] _useLabels = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Tone> _tones = [];
    private int _version = -1, _selected;
    private string _focused = "\0", _summary = "", _kind = "", _recordLine = "";
    private ChainSpec? _chainSeen;
    private IReadOnlyList<Seat>? _seatsSeen;
    private TakeResult? _lastOf;
    private uint _listId;
    private bool _positioned;

    public StudioScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        _titles = new ToneEditor(app.Tones, app.Engine.Engine, app.Paths);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _recordStart = $"{shell.T("record.start")}##record";
        _recordStop = $"{shell.T("record.stop")}##record";
    }

    private AppHost App => _shell.App;
    private ToneLibrary Library => App.Tones.Library;
    private string T(string key) => _shell.T(key);

    public void Leave() => App.Tones.Audition(null);

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true;
        var settings = App.Settings;
        var seats = settings.Seats;
        if (_version != Library.Version)
        {
            var keep = _selected < _tones.Count ? _tones[_selected].Name : "";
            _tones = Library.All;
            _version = Library.Version;
            var at = _tones.ToList().FindIndex(t => string.Equals(t.Name, keep, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) _selected = at;
        }
        // The first time: on the tone the first seat plays.
        if (!_positioned)
        {
            _positioned = true;
            var playing = seats.Count > 0 ? App.Tones.ToneOf(seats[0].Gear) : settings.Machine.DefaultTone;
            _selected = Math.Max(0, _tones.ToList().FindIndex(t => string.Equals(t.Name, playing, StringComparison.OrdinalIgnoreCase)));
        }
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _tones.Count - 1));
        var tone = _tones.Count > 0 ? _tones[_selected] : null;
        if (active) App.Tones.Audition(tone?.Name);
        if (tone is not null && (tone.Name != _focused || !ReferenceEquals(tone.Chain, _chainSeen) || !ReferenceEquals(seats, _seatsSeen))) Describe(tone, seats);

        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.4f, 320, 520));
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(T("studio.title"), TextStyle.Title);
        ui.Label(T(seats.Count > 0 ? "studio.help" : "studio.help.noseat"), TextStyle.Small, dim: true);
        var below = theme.RowHeight + theme.Gap;
        _listId = ui.Id("tones");
        var activated = -1;
        ui.FocusByDefault();
        var range = ui.BeginList("tones", _tones.Count, ref _selected, Math.Max(theme.RowHeight * 2, ui.Remaining - below));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) activated = i;
            var name = _tones[i].Name;
            ui.TextIn(new RectF(row.X, row.Y, row.W - 90, row.H), name, theme.Text);
            ui.TextIn(new RectF(row.Right - 90, row.Y, 90, row.H), T(!Library.IsUser(name) ? "studio.builtin" : ToneLibrary.IsFactory(name) ? "studio.edited" : "studio.own"),
                theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        if (ui.Button(T("studio.new")))
        {
            var created = Library.FreeName(T("studio.new.name"));
            Library.Set(new Tone(created, new ChainSpec()));
            _shell.Screens.Push(new ToneScreen(_shell, created));
            Focus(created);
        }
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext(); // into the tone's panel

        ui.BeginPanel(new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        if (tone is not null) DrawTone(ui, tone, seats);
        var inPanel = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inPanel) ui.Focus = _listId;
        else _shell.Screens.Pop();
    }

    /// <summary>Puts the list on a tone (after it was made or renamed).</summary>
    private void Focus(string name)
    {
        _tones = Library.All;
        _version = Library.Version;
        _selected = Math.Max(0, _tones.ToList().FindIndex(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)));
    }

    private void Describe(Tone tone, IReadOnlyList<Seat> seats)
    {
        if (tone.Name != _focused) _name.Set(tone.Name);
        _focused = tone.Name;
        _chainSeen = tone.Chain;
        _seatsSeen = seats;
        _titles.Name = tone.Name;
        _summary = tone.Chain.Blocks.Count == 0 ? T("tone.empty")
            : string.Join("  →  ", tone.Chain.Blocks.Select(b => b.Type is "amp" or "cab" && b.Resource is { } file ? App.Resources.Name(file) : _titles.TitleOf(b)));
        _kind = T(!Library.IsUser(tone.Name) ? "studio.builtin.long" : ToneLibrary.IsFactory(tone.Name) ? "studio.edited.long" : "studio.own.long");
        foreach (var seat in seats) _useLabels[seat.Index] = $"{T("studio.use")} {seat.Gear.Name}##use{seat.Index}";
    }

    private void DrawTone(Ui.Ui ui, Tone tone, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var theme = ui.Theme;
        ui.Label(tone.Name, TextStyle.Heading);
        ui.Label(_kind, TextStyle.Small, dim: true);
        ui.Label(_summary, TextStyle.Small, dim: true);
        if (App.Tones.Message is { } message) ui.TextIn(ui.Reserve(theme.SmallSize * 1.4f), message, theme.Warn, TextStyle.Small);
        ui.Space(8);
        ui.BeginScroll("tone", ui.Remaining);
        ui.BeginRow([0, 0]);
        if (ui.Button(T("studio.edit"), primary: true)) _shell.Screens.Push(new ToneScreen(_shell, tone.Name));
        if (ui.Button(T("studio.duplicate")))
        {
            // A copy to change without losing the original: the list moves onto it.
            var copy = Library.FreeName(tone.Name);
            Library.Set(new Tone(copy, ToneService.Clone(tone.Chain)));
            Focus(copy);
            ui.Toast($"{T("studio.cloned")} {copy}", ToastKind.Good);
        }
        ui.EndRow();

        // Whose tone it is outside songs.
        foreach (var seat in seats)
        {
            var uses = string.Equals(App.Tones.ToneOf(seat.Gear), tone.Name, StringComparison.OrdinalIgnoreCase);
            ui.BeginDisabled(uses && seat.Gear.Tone.Length > 0);
            if (ui.Button(_useLabels[seat.Index]))
            {
                settings.Set(seat.Gear with { Tone = tone.Name });
                ui.Toast($"{seat.Gear.Name}: {tone.Name}", ToastKind.Good);
            }
            ui.EndDisabled();
        }
        var isDefault = string.Equals(settings.Machine.DefaultTone, tone.Name, StringComparison.OrdinalIgnoreCase);
        ui.BeginDisabled(isDefault);
        if (ui.Button(T(isDefault ? "studio.default.is" : "studio.default"))) settings.Set(settings.Machine with { DefaultTone = tone.Name });
        ui.EndDisabled();

        ui.Space(8);
        ui.BeginRow([0, 160]);
        ui.TextField(T("studio.name"), _name);
        var typed = _name.ToString().Trim();
        ui.BeginDisabled(typed.Length == 0 || string.Equals(typed, tone.Name, StringComparison.Ordinal) || (Library.Find(typed) is not null && !string.Equals(typed, tone.Name, StringComparison.OrdinalIgnoreCase)));
        if (ui.Button(T("studio.rename")) && Library.Rename(tone.Name, typed))
        {
            Renamed(tone.Name, typed);
            Focus(typed);
        }
        ui.EndDisabled();
        ui.EndRow();
        var own = Library.IsUser(tone.Name);
        ui.BeginDisabled(!own);
        if (ui.Button(T(own && ToneLibrary.IsFactory(tone.Name) ? "studio.reset" : "studio.delete")))
        {
            Library.Delete(tone.Name);
            App.Tones.Refresh();
            ui.Focus = _listId;
        }
        ui.EndDisabled();

        DrawRecord(ui);
        ui.EndScroll();
    }

    /// <summary>A renamed tone keeps its users: gears, the default, the songs' tones.</summary>
    private void Renamed(string from, string to)
    {
        bool Is(string name) => string.Equals(name, from, StringComparison.OrdinalIgnoreCase);
        var machine = App.Settings.Machine;
        App.Settings.Set(machine with
        {
            DefaultTone = Is(machine.DefaultTone) && !ToneLibrary.IsFactory(from) ? to : machine.DefaultTone,
            Gears = [.. machine.Gears.Select(g => Is(g.Tone) ? g with { Tone = to } : g)],
            SongTones = machine.SongTones.ToDictionary(e => e.Key, e => e.Value.ToDictionary(t => t.Key, t => Is(t.Value) ? to : t.Value)),
        });
        App.Tones.Refresh();
    }

    private void DrawRecord(Ui.Ui ui)
    {
        var theme = ui.Theme;
        var take = App.Recording;
        var recording = take.IsRecording;
        var machine = App.Settings.Machine;
        ui.Space(12);
        ui.Label(T("record.title"), TextStyle.Heading);
        Span<char> text = stackalloc char[48];
        if (recording)
        {
            var seconds = take.Seconds;
            text.TryWrite($"REC  {(int)seconds / 60}:{seconds % 60:00.0}", out var n);
            ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), text[..n], theme.Bad);
            if (take.WriteError is { } error) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), error, theme.Bad, TextStyle.Small);
        }
        ui.BeginDisabled(!recording && (!App.Engine.IsRunning || App.Settings.Seats.Count == 0));
        if (ui.Button(recording ? _recordStop : _recordStart))
        {
            if (recording) take.Stop();
            else take.Start();
        }
        ui.EndDisabled();
        ui.BeginDisabled(recording);
        var mode = (int)machine.RecordMode;
        if (ui.Choice(T("record.mode"), ref mode, _modes)) App.Settings.Set(machine with { RecordMode = (RecordMode)mode });
        ui.EndDisabled();
        if (take.Message is { } message) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), message, theme.Warn, TextStyle.Small);
        else if (!recording && take.Last is { } last)
        {
            if (!ReferenceEquals(last, _lastOf))
            {
                _lastOf = last;
                _recordLine = $"{T("record.last")}: {TakeRecording.Time(last.Seconds)} · {string.Join(", ", last.Files.Select(Path.GetFileName))}"
                    + (last.DroppedFrames > 0 ? $" ({last.DroppedFrames} {T("record.dropped")})" : "");
            }
            ui.Label(_recordLine, TextStyle.Small, dim: true);
        }
        if (ui.Button(T("record.open"))) take.Message = Shell.OpenFolder(machine.RecordingFolder);
    }
}
