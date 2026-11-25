using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;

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
    private readonly string _recordStart, _recordStop, _toneLabel, _addLabel;
    private readonly string[] _useLabels = new string[EngineAbi.MaxInputs];
    private IReadOnlyList<Tone> _tones = [];
    private string[] _names = [];
    private int _version = -1, _selected;
    private string _focused = "\0", _kind = "", _recordLine = "";
    private IReadOnlyList<Seat>? _seatsSeen;
    private TakeResult? _lastOf;
    private uint _dropdownId;
    private bool _positioned;
    private float _load, _peak;

    public StudioScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        _edit = new ToneEditor(app.Tones, app.Engine.Engine, app.Paths);
        _board = new Pedalboard(shell, _edit);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _recordStart = $"{shell.T("record.start")}##record";
        _recordStop = $"{shell.T("record.stop")}##record";
        _toneLabel = shell.T("studio.tone");
        _addLabel = $"+  {shell.T("tone.add")}##add";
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
            _names = [.. _tones.Select(t => t.Name)];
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

        var content = ui.Content.Inset(24, 20);
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.25f, 290, 380));
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(T("studio.title"), TextStyle.Title);
        ui.Label(T(seats.Count > 0 ? "studio.help" : "studio.help.noseat"), TextStyle.Small, dim: true);
        ui.BeginScroll("side", ui.Remaining);
        DrawLibrary(ui, tone, seats);
        DrawRecord(ui);
        ui.EndScroll();
        ui.EndPanel();

        ui.BeginPanel(new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        if (tone is not null)
        {
            ui.BeginRow([0, 220]);
            ui.Label(tone.Name, TextStyle.Heading);
            if (ui.Button(_addLabel)) _board.OpenAdd();
            ui.EndRow();
            if (App.Tones.Message is { } message) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), message, ui.Theme.Warn, TextStyle.Small);
            _board.Draw(ui);
        }
        var inBoard = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inBoard) ui.Focus = _dropdownId; // back from the pedals to the tone
        else _shell.Screens.Pop();
    }

    private void Describe(Tone tone, IReadOnlyList<Seat> seats)
    {
        if (tone.Name != _focused) _name.Set(tone.Name);
        _focused = tone.Name;
        _seatsSeen = seats;
        _edit.Name = tone.Name;
        _kind = T(!Library.IsUser(tone.Name) ? "studio.builtin.long" : ToneLibrary.IsFactory(tone.Name) ? "studio.edited.long" : "studio.own.long");
        foreach (var seat in seats) _useLabels[seat.Index] = $"{T("studio.use")} {seat.Gear.Name}##use{seat.Index}";
    }

    /// <summary>The tone to play and edit, and what can be done with it.</summary>
    private void DrawLibrary(Ui.Ui ui, Tone? tone, IReadOnlyList<Seat> seats)
    {
        var settings = App.Settings;
        var theme = ui.Theme;
        _dropdownId = ui.Id(_toneLabel);
        ui.FocusByDefault();
        if (ui.Dropdown(_toneLabel, ref _selected, _names)) ui.Focus = _dropdownId;
        if (tone is null) return;
        ui.Label(_kind, TextStyle.Small, dim: true);
        ui.BeginRow([0, 0]);
        if (ui.Button(T("studio.new")))
        {
            var created = Library.FreeName(T("studio.new.name"));
            Library.Set(new Tone(created, new ChainSpec()));
            Focus(created);
        }
        if (ui.Button(T("studio.duplicate")))
        {
            // A copy to change without losing the original: the dropdown moves onto it.
            var copy = Library.FreeName(tone.Name);
            Library.Set(new Tone(copy, ToneService.Clone(tone.Chain)));
            Focus(copy);
            ui.Toast($"{T("studio.cloned")} {copy}", ToastKind.Good);
        }
        ui.EndRow();

        ui.TextField(T("studio.name"), _name);
        ui.BeginRow([0, 0]);
        var typed = _name.ToString().Trim();
        ui.BeginDisabled(typed.Length == 0 || string.Equals(typed, tone.Name, StringComparison.Ordinal) || (Library.Find(typed) is not null && !string.Equals(typed, tone.Name, StringComparison.OrdinalIgnoreCase)));
        if (ui.Button(T("studio.rename")) && Library.Rename(tone.Name, typed))
        {
            Renamed(tone.Name, typed);
            Focus(typed);
        }
        ui.EndDisabled();
        var own = Library.IsUser(tone.Name);
        ui.BeginDisabled(!own);
        if (ui.Button(T(own && ToneLibrary.IsFactory(tone.Name) ? "studio.reset.short" : "studio.delete")))
        {
            Library.Delete(tone.Name);
            App.Tones.Refresh();
            ui.Focus = _dropdownId;
        }
        ui.EndDisabled();
        ui.EndRow();

        // Whose tone it is outside songs.
        ui.Space(6);
        ui.Label(T("studio.plays"), TextStyle.Small, dim: true);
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
        DrawLoad(ui);
        ref readonly var s = ref App.Engine.Status;
        if (App.Engine.IsRunning && s.SampleRate is > 0 and not 48000 && tone.Chain.Blocks.Any(b => b.Type == "amp"))
            ui.TextIn(ui.Reserve(theme.SmallSize * 2.8f), T("tone.rate.short"), theme.Warn, TextStyle.Small);
    }

    /// <summary>Puts the dropdown on a tone (after it was made or renamed).</summary>
    private void Focus(string name)
    {
        _tones = Library.All;
        _names = [.. _tones.Select(t => t.Name)];
        _version = Library.Version;
        _selected = Math.Max(0, Array.FindIndex(_names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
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

    private void DrawLoad(Ui.Ui ui)
    {
        ui.Space(6);
        ref readonly var s = ref App.Engine.Status;
        if (!App.Engine.IsRunning || s.Frames <= 0 || s.SampleRate <= 0)
        {
            ui.Label(T("tone.dsp.off"), TextStyle.Small, dim: true);
            return;
        }
        var period = s.Frames * 1e6f / s.SampleRate;
        _load += 0.1f * (s.CallbackP99Us / period - _load);
        _peak = Math.Max(s.CallbackMaxUs / period, _peak * 0.995f);
        ui.Meter(T("tone.dsp"), _load, warn: 0.5f, bad: 0.7f, hold: _peak);
    }

    private void DrawRecord(Ui.Ui ui)
    {
        var theme = ui.Theme;
        var take = App.Recording;
        var recording = take.IsRecording;
        var machine = App.Settings.Machine;
        ui.Space(10);
        ui.Label(T("record.title"), TextStyle.Heading);
        Span<char> text = stackalloc char[48];
        if (recording)
        {
            var seconds = take.Seconds;
            text.TryWrite($"REC  {(int)seconds / 60}:{seconds % 60:00.0}", out var n);
            ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), text[..n], theme.Bad);
            if (take.WriteError is { } error) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), error, theme.Bad, TextStyle.Small);
        }
        ui.BeginDisabled(recording);
        var mode = (int)machine.RecordMode;
        if (ui.Dropdown(T("record.mode"), ref mode, _modes)) App.Settings.Set(machine with { RecordMode = (RecordMode)mode });
        ui.EndDisabled();
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(!recording && (!App.Engine.IsRunning || App.Settings.Seats.Count == 0));
        if (ui.Button(recording ? _recordStop : _recordStart))
        {
            if (recording) take.Stop();
            else take.Start();
        }
        ui.EndDisabled();
        if (ui.Button(T("record.open.short"))) take.Message = Shell.OpenFolder(machine.RecordingFolder);
        ui.EndRow();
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
    }
}
