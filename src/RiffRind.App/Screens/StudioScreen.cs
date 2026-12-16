using RiffRind.Analysis.Recording;
using RiffRind.App.Panels;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The Studio (docs/flows.md): the tone library on the left (the chosen tone plays on every seat at once, so picking
/// one is trying it; new, clone, rename, delete, whose tone it is; recording), the tone itself on the right as a
/// pedalboard (<see cref="Pedalboard"/>) that is edited in place. Plucks press no buttons here: the guitar is being played.
/// </summary>
internal sealed class StudioScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "studio.hint.grab"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly ToneEditor _edit;
    private readonly Pedalboard _board;
    private readonly TextBuffer _name = new(64);
    private readonly RecorderPanel _recorder;
    private readonly string[] _pages;
    private readonly string _nameLabel, _defaultKind;
    private int _page;
    private const int RecorderPage = 1;
    private string[] _kinds = [];
    private IReadOnlyList<Tone> _tones = [];
    private string[] _names = [];
    private int _version = -1, _selected;
    private string _focused = "\0";
    private IReadOnlyList<Seat>? _seatsSeen;
    private uint _listId;
    private bool _positioned;
    private float _load, _peak;

    public StudioScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        _edit = app.EditTone();
        _board = new Pedalboard(shell, _edit);
        _recorder = new RecorderPanel(shell);
        _pages = [shell.T("studio.page.tones"), shell.T("studio.page.recorder")];
        _defaultKind = shell.T("studio.kind.default");
        _nameLabel = shell.T("studio.name");
    }

    private AppHost App => _shell.App;
    private ToneLibrary Library => App.Tones.Library;
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    public void Leave()
    {
        App.Tones.Audition(null);
        _recorder.Leave();
    }

    public void Draw(Gui ui, bool active)
    {
        if (active) _shell.InstrumentsBusy = true;
        var settings = App.Settings;
        var seats = settings.Roster.Seats;
        if (_version != Library.Version)
        {
            var keep = _selected < _tones.Count ? _tones[_selected].Name : "";
            _tones = Library.All;
            _names = [.. _tones.Select(t => t.Name)];
            _kinds = [.. _tones.Select(Kind)];
            _version = Library.Version;
            var at = Array.FindIndex(_names, n => string.Equals(n, keep, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) _selected = at;
        }
        // The first time: on the tone the first seat plays.
        if (!_positioned)
        {
            _positioned = true;
            var playing = seats.Count > 0 ? App.Tones.ToneOf(seats[0].Gear) : settings.Machine.DefaultTone;
            _selected = Math.Max(0, Array.FindIndex(_names, n => string.Equals(n, playing, StringComparison.OrdinalIgnoreCase)));
        }
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _tones.Count - 1));
        var tone = _tones.Count > 0 ? _tones[_selected] : null;
        App.Tones.Audition(tone?.Name); // also after a screen above (a picker) is gone
        if (tone is not null && (tone.Name != _focused || !ReferenceEquals(seats, _seatsSeen))) Describe(tone, seats);

        ui.PageHeader(T("studio.title"));
        // Two things happen here, each on its page: making tones, and recording what is played.
        if (ui.PageTabs("studio", ref _page, _pages) && _page == RecorderPage) _recorder.Enter();
        if (_page == RecorderPage)
        {
            _recorder.Draw(ui);
            ui.HintBar(NavHints.Form); // (no knobs on this page)
            if (active && ui.Back()) _shell.Screens.Pop();
            return;
        }
        var (side, board) = ui.Split(0.27f, 300, 380);
        ui.BeginPanel(side);
        DrawLibrary(ui, tone, seats);
        ui.EndPanel();

        ui.BeginPanel(board, frame: true);
        ui.BeginFocusGroup();
        if (tone is not null)
        {
            // The tone's name, changed where it stands (Enter or leaving the field renames it), and the load.
            ui.BeginRow([0, LoadWidth]);
            ui.TextField(_nameLabel, _name);
            DrawLoad(ui);
            ui.EndRow();
            if (!ui.Typing(_nameLabel)) Rename(tone);
            if (App.Tones.Problem is { } problem) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), _shell.Say(problem), ui.Theme.Warn, TextStyle.Small);
            if (App.Engine.IsRunning && _edit.AmpsResampled(App.Engine.Status.SampleRate))
                ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), T("tone.rate.short"), ui.Theme.Warn, TextStyle.Small);
            _board.Draw(ui);
        }
        var inBoard = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inBoard) ui.Focus = _listId; // back from the pedals to the tones
        else _shell.Screens.Pop();
    }

    /// <summary>The name as typed becomes the tone's once the typing is over; one that can't be (empty, another tone's) is dropped.</summary>
    private void Rename(Tone tone)
    {
        var typed = _name.ToString().Trim();
        if (string.Equals(typed, tone.Name, StringComparison.Ordinal)) return;
        var taken = Library.Find(typed) is not null && !string.Equals(typed, tone.Name, StringComparison.OrdinalIgnoreCase);
        if (typed.Length > 0 && !taken && App.Tones.Rename(tone.Name, typed)) Focus(typed);
        else _name.Set(tone.Name);
    }

    private void Describe(Tone tone, IReadOnlyList<Seat> seats)
    {
        if (tone.Name != _focused) _name.Set(tone.Name);
        _focused = tone.Name;
        _seatsSeen = seats;
        _edit.Name = tone.Name;
    }

    /// <summary>The tones as a list with its tools, who plays the chosen one, and the recorder.</summary>
    private void DrawLibrary(Gui ui, Tone? tone, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var theme = ui.Theme;
        ui.Label(T(seats.Count > 0 ? "studio.help" : "studio.help.noseat"), TextStyle.Small, dim: true);
        _listId = ui.Id("tones");
        var below = theme.RowHeight + theme.Gap;
        ui.FocusByDefault();
        var range = ui.BeginList("tones", _tones.Count, ref _selected, Math.Max(theme.RowHeight * 3, ui.Remaining - below));
        for (var i = range.First; i < range.End; i++)
        {
            ui.ListRow(i, out var row);
            ui.TextIn(row with { W = row.W - KindWidth }, _names[i], theme.Text);
            var standard = string.Equals(settings.Machine.DefaultTone, _names[i], StringComparison.OrdinalIgnoreCase);
            ui.TextIn(new RectF(row.Right - KindWidth, row.Y, KindWidth, row.H), standard ? _defaultKind : _kinds[i], standard ? theme.Text : theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        var own = tone is not null && Library.IsUser(tone.Name);
        // (The star makes it the default: what an instrument without a tone of its own plays.)
        var isDefault = tone is not null && string.Equals(settings.Machine.DefaultTone, tone.Name, StringComparison.OrdinalIgnoreCase);
        switch (ui.ListTools(ListTool.Add | ListTool.Copy | ListTool.Star | ListTool.Delete,
            ListTool.Add | (tone is null ? 0 : ListTool.Copy) | (tone is null || isDefault ? 0 : ListTool.Star) | (own ? ListTool.Delete : 0), _listId))
        {
            case ListTool.Star when tone is not null:
                settings.Set(settings.Machine with { DefaultTone = tone.Name });
                ui.Toast(T("studio.default.now", ("name", tone.Name)), ToastKind.Good);
                break;
            case ListTool.Add:
                var created = Library.FreeName(T("studio.new.name"));
                Library.Set(new Tone(created, new ChainSpec()));
                Focus(created);
                break;
            case ListTool.Copy when tone is not null:
                // A copy to change without losing the original: the list moves onto it.
                var copy = Library.FreeName(tone.Name);
                Library.Set(new Tone(copy, ToneService.Clone(tone.Chain)));
                Focus(copy);
                ui.Toast(T("studio.cloned", ("name", copy)), ToastKind.Good);
                break;
            case ListTool.Delete when tone is not null:
                // (A built-in tone that was changed goes back to how it came; one of the user's own is gone.)
                var name = tone.Name;
                var reset = ToneLibrary.IsFactory(name);
                _shell.Confirm(T(reset ? "studio.reset.ask" : "studio.delete.ask", ("name", name)), T(reset ? "studio.reset.lost" : "studio.delete.lost"),
                    T(reset ? "studio.reset.short" : "studio.delete"), () => App.Tones.Delete(name));
                break;
        }
    }

    /// <summary>How high a group of <paramref name="rows"/> rows stands (its title and the rows).</summary>
    private static float GroupHeight(Theme theme, int rows) => GroupTitle + rows * theme.RowHeight;
    private static float RecordNotes(Theme theme) => theme.SmallSize * 1.5f + theme.Gap;
    private const float GroupTitle = 40, KindWidth = 96, LoadWidth = 250;

    /// <summary>What a tone is, for its row: built-in, a built-in one that was changed, or the user's own.</summary>
    private string Kind(Tone tone) => T(!Library.IsUser(tone.Name) ? "studio.kind.builtin" : ToneLibrary.IsFactory(tone.Name) ? "studio.kind.edited" : "studio.kind.own");

    /// <summary>Puts the list on a tone (after it was made or renamed).</summary>
    private void Focus(string name)
    {
        _tones = Library.All;
        _names = [.. _tones.Select(t => t.Name)];
        _kinds = [.. _tones.Select(Kind)];
        _version = Library.Version;
        _selected = Math.Max(0, Array.FindIndex(_names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
    }

    private void DrawLoad(Gui ui)
    {
        ref readonly var s = ref App.Engine.Status;
        if (!App.Engine.IsRunning || s.Frames <= 0 || s.SampleRate <= 0)
        {
            ui.TextIn(ui.Reserve(), T("tone.dsp.off"), ui.Theme.TextDim, TextStyle.Small, Align.Right);
            return;
        }
        var period = s.Frames * 1e6f / s.SampleRate;
        _load += 0.1f * (s.CallbackP99Us / period - _load);
        _peak = Math.Max(s.CallbackMaxUs / period, _peak * 0.995f);
        ui.Meter(T("tone.dsp"), _load, warn: 0.5f, bad: 0.7f, hold: _peak);
    }
}
