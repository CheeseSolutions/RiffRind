using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens;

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
    private readonly string[] _modes;
    private readonly string _recordStart, _recordStop, _recordIdle, _nameLabel;
    private string[] _kinds = [];
    private readonly string[] _useLabels = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Tone> _tones = [];
    private string[] _names = [];
    private int _version = -1, _selected;
    private string _focused = "\0", _recordLine = "";
    private IReadOnlyList<Seat>? _seatsSeen;
    private TakeResult? _lastOf;
    private uint _listId;
    private bool _positioned;
    private float _load, _peak;

    public StudioScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        _edit = app.EditTone();
        _board = new Pedalboard(shell, _edit);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _recordStart = shell.T("record.start.short");
        _recordStop = shell.T("record.stop");
        _recordIdle = $"{shell.T("record.idle")}##record";
        _nameLabel = shell.T("studio.name");
    }

    private AppHost App => _shell.App;
    private ToneLibrary Library => App.Tones.Library;
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    public void Leave() => App.Tones.Audition(null);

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
        foreach (var seat in seats) _useLabels[seat.Index] = $"{seat.Gear.Name}##use{seat.Index}";
    }

    /// <summary>The tones as a list with its tools, who plays the chosen one, and the recorder.</summary>
    private void DrawLibrary(Gui ui, Tone? tone, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var theme = ui.Theme;
        ui.Label(T(seats.Count > 0 ? "studio.help" : "studio.help.noseat"), TextStyle.Small, dim: true);
        _listId = ui.Id("tones");
        // Below the list: its tools, "Plays on" (a row per seat and the default) and the recorder.
        var below = theme.RowHeight + theme.Gap + GroupHeight(theme, seats.Count + 1) + theme.Gap + GroupHeight(theme, 2) + RecordNotes(theme);
        ui.FocusByDefault();
        var range = ui.BeginList("tones", _tones.Count, ref _selected, Math.Max(theme.RowHeight * 3, ui.Remaining - below));
        for (var i = range.First; i < range.End; i++)
        {
            ui.ListRow(i, out var row);
            ui.TextIn(row with { W = row.W - KindWidth }, _names[i], theme.Text);
            ui.TextIn(new RectF(row.Right - KindWidth, row.Y, KindWidth, row.H), _kinds[i], theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        var own = tone is not null && Library.IsUser(tone.Name);
        switch (ui.ListTools(ListTool.Add | ListTool.Copy | ListTool.Delete, ListTool.Add | (tone is null ? 0 : ListTool.Copy) | (own ? ListTool.Delete : 0)))
        {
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
        if (tone is null) return;

        // Whose tone it is outside songs: a switch per instrument that is played, and the default.
        ui.BeginGroup(T("studio.plays"));
        foreach (var seat in seats)
        {
            var uses = string.Equals(App.Tones.ToneOf(seat.Gear), tone.Name, StringComparison.OrdinalIgnoreCase);
            var byDefault = uses && seat.Gear.Tone.Length == 0;
            ui.BeginDisabled(byDefault); // (it plays it as the default: nothing to switch off here)
            if (ui.Toggle(_useLabels[seat.Index], ref uses)) settings.Set(seat.Gear with { Tone = uses ? tone.Name : "" });
            ui.EndDisabled();
        }
        var isDefault = string.Equals(settings.Machine.DefaultTone, tone.Name, StringComparison.OrdinalIgnoreCase);
        ui.BeginDisabled(isDefault); // (a default is replaced by choosing another, not switched off)
        if (ui.Toggle(T("studio.default"), ref isDefault) && isDefault) settings.Set(settings.Machine with { DefaultTone = tone.Name });
        ui.EndDisabled();
        ui.EndGroup();
        DrawRecord(ui);
    }

    /// <summary>How high a group of <paramref name="rows"/> rows stands (its title and the rows).</summary>
    private static float GroupHeight(Theme theme, int rows) => GroupTitle + rows * theme.RowHeight;
    private float RecordNotes(Theme theme) => theme.SmallSize * 1.5f + theme.Gap;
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

    /// <summary>The recorder: what is recorded, and one row that starts and stops (the time runs on it).</summary>
    private void DrawRecord(Gui ui)
    {
        var theme = ui.Theme;
        var take = App.Recording;
        var recording = take.IsRecording;
        var machine = App.Settings.Machine;
        ui.BeginGroup(T("record.title"));
        ui.BeginDisabled(recording);
        var mode = (int)machine.RecordMode;
        if (ui.Dropdown(T("record.mode"), ref mode, _modes)) App.Settings.Set(machine with { RecordMode = (RecordMode)mode });
        ui.EndDisabled();
        Span<char> text = stackalloc char[48];
        var n = 0;
        if (recording) text.TryWrite($"REC  {new ClockTime(take.Seconds, Tenths: true)}", out n);
        ui.BeginDisabled(!recording && (!App.Engine.IsRunning || App.Settings.Roster.Seats.Count == 0));
        if (ui.ActionRow(recording ? text[..n] : _recordIdle, recording ? _recordStop : _recordStart, danger: recording))
        {
            if (recording) take.Stop();
            else take.Start();
        }
        ui.EndDisabled();
        ui.EndGroup();
        if (take.WriteError is { } error && recording) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), error, theme.Bad, TextStyle.Small);
        else if (take.Problem is { } problem) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), _shell.Say(problem), theme.Warn, TextStyle.Small);
        else if (!recording && take.Last is { } last)
        {
            if (!ReferenceEquals(last, _lastOf))
            {
                _lastOf = last;
                _recordLine = T("record.last", ("time", Format.Clock(last.Seconds, tenths: true)), ("files", string.Join(", ", last.Files.Select(Path.GetFileName))))
                    + (last.DroppedFrames > 0 ? " " + T("record.dropped", ("n", last.DroppedFrames)) : "");
            }
            // The last take, and the way to its folder.
            ui.BeginRow([0, 64], theme.SmallSize * 2f);
            ui.TextIn(ui.Reserve(), _recordLine, theme.TextDim, TextStyle.Small);
            if (ui.Button(ui.Reserve(), T("settings.open"), TextStyle.Small) && FileManager.OpenFolder(machine.RecordingFolder) is { } failed) ui.Toast(failed, ToastKind.Error);
            ui.EndRow();
        }
    }
}
