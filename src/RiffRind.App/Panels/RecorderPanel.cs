using RiffRind.Analysis.Recording;
using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Panels;

/// <summary>
/// The recorder, a page of its own beside the tones: on the left what is recorded and the one button that starts
/// and stops a take (its time runs above it); on the right the takes in the recording folder, newest first, each
/// to be listened to (once or around and around) or deleted.
/// </summary>
internal sealed class RecorderPanel
{
    private readonly ShellContext _shell;
    private readonly TakePlayback _takes;
    private readonly FolderRow _folder;
    private readonly string[] _modes;
    private readonly string _start, _stop;
    private string[] _names = [];
    private int _version = -1, _selected;
    private TakeResult? _lastSeen;
    private bool _wasRecording;
    /// <summary>The running time's height, the record button's, and a take's tools (units).</summary>
    private const float ClockHeight = 72, RecordHeight = 52, ToolSize = 40, RepeatWidth = 190;

    public RecorderPanel(ShellContext shell)
    {
        _shell = shell;
        _takes = new TakePlayback(shell.App);
        _folder = new FolderRow(shell, shell.T("record.folder"), shell.T("record.folder.browse"), reveal: true);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _start = $"{shell.T("record.start.short")}###record"; // (one id for both: the focus stays on it)
        _stop = $"{shell.T("record.stop")}###record";
    }

    private AppHost App => _shell.App;
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    public void Enter() => _takes.Refresh();
    public void Leave() => _takes.Stop();

    public void Draw(Gui ui)
    {
        var theme = ui.Theme;
        var take = App.Recording;
        var recording = take.IsRecording;
        var machine = App.Settings.Machine;
        _takes.Update();
        // A take that ended is in the list, on top and chosen.
        if (_wasRecording && !recording || !ReferenceEquals(take.Last, _lastSeen))
        {
            _lastSeen = take.Last;
            _takes.Refresh();
            _selected = 0;
        }
        _wasRecording = recording;
        if (_version != _takes.Version)
        {
            _version = _takes.Version;
            _names = [.. _takes.Files.Select(f => Path.GetFileNameWithoutExtension(f))];
        }
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _names.Length - 1));

        var (side, list) = ui.Split(0.34f, 300, 420);
        ui.BeginPanel(side);
        // The time, large: red while it runs.
        Span<char> text = stackalloc char[24];
        text.TryWrite($"{new ClockTime(recording ? take.Seconds : take.Last?.Seconds ?? 0, Tenths: true)}", out var n);
        ui.TextIn(ui.Reserve(ClockHeight), text[..n], recording ? theme.Accent : theme.TextDim, TextStyle.Title, Align.Center);
        ui.FocusByDefault();
        ui.BeginDisabled(!recording && (!App.Engine.IsRunning || App.Settings.Roster.Seats.Count == 0));
        ui.BeginRow([0], RecordHeight);
        if (ui.Button(recording ? _stop : _start, primary: !recording))
        {
            if (recording)
            {
                take.Stop();
            }
            else
            {
                _takes.Stop(); // (a take played back would be recorded with the playing)
                take.Start();
            }
        }
        ui.EndRow();
        ui.EndDisabled();
        if (take.WriteError is { } error && recording) ui.Paragraph(error, TextStyle.Small);
        else if (take.Problem is { } problem) ui.Paragraph(_shell.Say(problem), TextStyle.Small, dim: true);
        else if (!App.Engine.IsRunning) ui.Paragraph(T("record.audio.off"), TextStyle.Small, dim: true);
        else if (App.Settings.Roster.Seats.Count == 0) ui.Paragraph(T("record.noseat"), TextStyle.Small, dim: true);
        else if (take.DroppedFrames > 0 || take.Last is { DroppedFrames: > 0 }) ui.Paragraph(T("record.dropped", ("n", recording ? take.DroppedFrames : take.Last!.DroppedFrames)), TextStyle.Small, dim: true);
        ui.Space(theme.Gap);
        ui.BeginGroup(T("record.group"));
        ui.BeginDisabled(recording);
        var mode = (int)machine.RecordMode;
        if (ui.Dropdown(T("record.mode"), ref mode, _modes)) App.Settings.Set(machine with { RecordMode = (RecordMode)mode });
        ui.EndDisabled();
        ui.EndGroup();
        ui.EndPanel();

        // The takes.
        ui.BeginPanel(list, frame: true);
        ui.Label(T("record.takes"), TextStyle.Heading);
        // Where they are, and where the next ones go: the path (typed or pasted), the folder browser, the file manager.
        ui.BeginDisabled(recording);
        if (_folder.Draw(ui, machine.RecordingFolder) is { } folder)
        {
            App.Settings.Set(App.Settings.Machine with { RecordFolder = folder });
            _takes.Refresh();
            _selected = 0;
        }
        ui.EndDisabled();
        if (_names.Length == 0)
        {
            ui.Empty(Icon.Mic, T("record.takes.none"), T("record.takes.none.how"));
        }
        else
        {
            var activated = -1;
            // (The Delete key on the list is its delete button.)
            var deleteKey = !recording && ui.Focus == ui.Id("takes") && ui.Input.KeyPressed(Key.Delete, KeyMods.None);
            var range = ui.BeginList("takes", _names.Length, ref _selected, Math.Max(theme.RowHeight * 3, ui.Remaining - theme.RowHeight - theme.Gap));
            for (var i = range.First; i < range.End; i++)
            {
                if (ui.ListRow(i, out var row)) activated = i;
                var playing = _takes.Playing == _takes.Files[i];
                if (playing) ui.Icon(Icon.Volume2, new RectF(row.X, row.CenterY - 9, 18, 18), theme.Accent);
                ui.TextIn(row with { X = row.X + 28, W = row.W - 28 }, _names[i], theme.Text, i == _selected ? TextStyle.Emphasis : TextStyle.Body);
                if (playing) ui.ProgressLine(row, _takes.Progress);
            }
            ui.EndList();
            var chosen = _takes.Files[_selected];
            var plays = _takes.Playing == chosen;
            // Under the list, for the chosen take: listen (Enter on the row does too), around and around, delete.
            ui.BeginRow([ToolSize, RepeatWidth, 0, ToolSize]);
            ui.BeginDisabled(recording);
            var toggle = ui.IconButton(ui.Reserve(), plays ? Icon.Square : Icon.Play, "listen", tip: T(plays ? "tip.take.stop" : "tip.take.play")) || activated >= 0;
            ui.EndDisabled();
            var repeat = _takes.Repeat;
            if (ui.Toggle(T("record.repeat"), ref repeat)) _takes.Repeat = repeat;
            ui.Reserve();
            ui.BeginDisabled(recording);
            if (ui.IconButton(ui.Reserve(), Icon.Trash2, "delete", danger: true, tip: T("tip.take.delete")) || deleteKey)
            {
                _shell.Confirm(T("record.delete.ask", ("name", _names[_selected])), T("record.delete.lost"), T("record.delete"), () =>
                {
                    if (!_takes.Delete(chosen)) _shell.Ui.Toast(T("record.delete.failed"), ToastKind.Error);
                });
            }

            ui.EndDisabled();
            ui.EndRow();
            if (toggle && !recording)
            {
                if (plays && activated < 0) _takes.Stop();
                else if (!_takes.Play(chosen) && _takes.Problem is { } why) ui.Toast(_shell.Say(why), ToastKind.Warning);
            }
        }
        ui.EndPanel();
    }
}
