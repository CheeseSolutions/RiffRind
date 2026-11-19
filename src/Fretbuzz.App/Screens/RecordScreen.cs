using Fretbuzz.Analysis.Recording;
using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Recording what you play into WAV files: the dry guitar (DI), the processed sound, or both, sample-aligned. A take
/// keeps running when the screen is left (the main menu shows it). Plucked strings press no buttons while one runs.
/// </summary>
internal sealed class RecordScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly TextBuffer _folder;
    private readonly string[] _modes;
    private readonly string _start, _stop;
    private string _folderSeen = "\0", _goesTo = "", _last = "";
    private TakeResult? _lastOf;

    public RecordScreen(ShellContext shell)
    {
        _shell = shell;
        _folder = new TextBuffer(shell.App.Settings.Machine.RecordFolder, 512);
        _modes = [shell.T("record.mode.both"), shell.T("record.mode.di"), shell.T("record.mode.processed")];
        _start = $"{shell.T("record.start")}##record";
        _stop = $"{shell.T("record.stop")}##record";
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Draw(Ui.Ui ui, bool active)
    {
        var take = App.Recording;
        var recording = take.IsRecording;
        if (active && recording) _shell.GuitarBusy = true;
        var theme = ui.Theme;
        var m = App.Settings.Machine;

        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(T("record.title"), TextStyle.Title);
        ui.Label(T("record.help"), TextStyle.Small, dim: true);
        ui.Space(8);

        Span<char> text = stackalloc char[48];
        if (recording)
        {
            var seconds = take.Seconds;
            text.TryWrite($"REC  {(int)seconds / 60}:{seconds % 60:00.0}", out var n);
            ui.TextIn(ui.Reserve(theme.TitleSize * 1.4f), text[..n], theme.Bad, TextStyle.Title);
            if (take.DroppedFrames > 0)
            {
                text.TryWrite($"{take.DroppedFrames} {T("record.dropped")}", out n);
                ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), text[..n], theme.Warn, TextStyle.Small);
            }
            if (take.WriteError is { } error) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), error, theme.Bad, TextStyle.Small);
        }
        else ui.TextIn(ui.Reserve(theme.TitleSize * 1.4f), T(App.Engine.IsRunning ? "record.ready" : "record.audio.off"), App.Engine.IsRunning ? theme.TextDim : theme.Warn, TextStyle.Heading);

        ui.FocusByDefault();
        ui.BeginDisabled(!recording && !App.Engine.IsRunning);
        if (ui.Button(recording ? _stop : _start))
        {
            if (recording) take.Stop();
            else take.Start();
        }
        ui.EndDisabled();

        ui.BeginDisabled(recording);
        var mode = (int)m.RecordMode;
        if (ui.Choice(T("record.mode"), ref mode, _modes)) App.Settings.Set(m with { RecordMode = (RecordMode)mode });
        if (ui.TextField(T("record.folder"), _folder)) SetFolder();
        ui.EndDisabled();
        if (m.RecordingFolder != _folderSeen)
        {
            _folderSeen = m.RecordingFolder;
            _goesTo = $"{T("record.goes")} {_folderSeen}";
        }
        ui.Label(_goesTo, TextStyle.Small, dim: true);
        if (ui.Button(T("record.open"))) take.Message = Shell.OpenFolder(m.RecordingFolder);

        if (take.Message is { } message) ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), message, theme.Warn);
        else if (!recording && take.Last is { } last)
        {
            if (!ReferenceEquals(last, _lastOf))
            {
                _lastOf = last;
                _last = $"{T("record.last")}: {TakeRecording.Time(last.Seconds)} · {string.Join(", ", last.Files.Select(Path.GetFileName))}"
                    + (last.DroppedFrames > 0 ? $" ({last.DroppedFrames} {T("record.dropped")})" : "");
            }
            ui.Label(_last, TextStyle.Small, dim: true);
        }
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    /// <summary>The typed folder becomes where takes go (empty: the default folder). It is created when a take starts.</summary>
    private void SetFolder()
    {
        var typed = _folder.ToString().Trim().Trim('"');
        if (typed.StartsWith('~')) typed = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + typed[1..];
        string folder;
        try { folder = typed.Length == 0 ? "" : Path.GetFullPath(typed); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return; }
        App.Settings.Set(App.Settings.Machine with { RecordFolder = folder });
    }
}
