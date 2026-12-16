using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using RiffRind.App.Panels;
using RiffRind.AppCore;
using RiffRind.Formats.Rocksmith;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The first-run setup, also reachable from the settings: sound devices, the latency of this output (sound and
/// picture), the guitar for note detection, and where the songs are. Every step can be skipped. The settings also
/// open single steps of it (measuring the latency, calibrating a guitar, the song folders).
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A screen lets go of what it holds in Leave (IScreen), which disposes _latency.")]
internal sealed class SetupScreen : IScreen
{
    internal enum Step { Sound, Latency, Instrument, Songs }

    private readonly string[] _stepTitles;

    private readonly ShellContext _shell;
    private readonly AudioSection _audio;
    private readonly LatencyCalibration _latency;
    // The step of the seat's kind of instrument (a guitar: its calibration).
    private readonly ISetupStep _instrument;
    private readonly TextBuffer _folder = new(256);
    private readonly Step? _only;
    private readonly string[] _tapWith;
    private readonly string _soundMoreLabel, _soundLessLabel;
    private Step _step;
    private string _backLabel = "", _nextLabel = "", _keysWhere = "", _keysNote = "";
    private bool _keysFound;
    private string _heading = "", _offsets = "", _latencyNote = "", _songs = "", _keys = "", _folderNote = "";
    private (float Audio, float Video, int Reported) _offsetsOf = (float.NaN, float.NaN, 0);
    private (int Songs, int Done, int Total, bool Scanning) _songsOf = (-1, 0, 0, false);
    private string[] _folders = [];
    private int _foldersVersion = -1;

    /// <param name="only">Show this step alone (from the settings), not the whole setup.</param>
    /// <param name="seat">The seat whose gear the guitar step calibrates and whose guitar the latency step listens to.</param>
    public SetupScreen(ShellContext shell, Step? only = null, int seat = 0)
    {
        _shell = shell;
        _only = only;
        var app = shell.App;
        _audio = new AudioSection(shell) { TestOnChange = only is null };
        _latency = new LatencyCalibration(app.Engine, app.Settings, app.Session) { Seat = seat };
        _instrument = InstrumentUi.SetupStep(Instruments.Of(app.Settings.Roster.Seats, seat).Kind, shell, seat, alone: only is not null);
        _stepTitles = ["setup.sound", "setup.latency", _instrument.Title, "setup.songs"];
        _tapWith = [shell.T("setup.latency.guitar"), shell.T("setup.latency.key")];
        _soundMoreLabel = $"{shell.T("setup.sound.more")}###soundmore";
        _soundLessLabel = $"{shell.T("setup.sound.less")}###soundmore";
        Go(only ?? Step.Sound);
    }

    private AppHost App => _shell.App;
    private bool Running => App.Engine.IsRunning;
    private bool Busy => _latency.Test != LatencyTest.None || _instrument.Busy;

    private void Go(Step step)
    {
        _latency.Stop();
        _instrument.Cancel();
        _step = step;
        _heading = _only is null ? $"{(int)step + 1} / {_stepTitles.Length}  {_shell.T(_stepTitles[(int)step])}" : _shell.T(_stepTitles[(int)step]);
        // The same ids on every step, so the focus stays on Next from step to step.
        _backLabel = $"{_shell.T(step == Step.Sound ? "setup.leave" : "setup.back")}###back";
        _nextLabel = $"{_shell.T(_only is not null ? "setup.done" : step == Step.Songs ? "setup.finish" : "setup.next")}###next";
    }

    public void Leave()
    {
        _latency.Dispose();
        _instrument.Dispose();
        if (_only is null) _audio.Now(App.Settings.Machine with { SetupDone = true }); // finished or not: it doesn't come back by itself
        _audio.Flush();
    }

    public void Draw(Gui ui, bool active)
    {
        if (Busy) _shell.InstrumentsBusy = true; // strums and plucks are the test's, not button presses
        // While a test takes key taps, Space and Enter are taps, not "press the focused button".
        var keyTaps = _latency.Test != LatencyTest.None && !_latency.WithGuitar;
        if (_latency.Test != LatencyTest.None)
        {
            while (_shell.Keys.TryTake(out var key, out var ns))
                if (key is Key.Space or Key.Enter or Key.KeypadEnter) _latency.KeyTap(ns);
            if (keyTaps) ui.Input.Take(NavAction.Confirm);
            _latency.Update();
        }
        _instrument.Update();

        ui.PageHeader(_only is null ? _shell.T("setup.title") : _heading);
        ui.BeginPanel(ui.Column(760));
        if (_only is null) ui.Label(_heading, TextStyle.Heading);
        var footer = ui.Theme.RowHeight + ui.Theme.Gap;
        ui.BeginScroll("setup", ui.Remaining - footer);
        switch (_step)
        {
            case Step.Sound: DrawSound(ui); break;
            case Step.Latency: DrawLatency(ui); break;
            case Step.Instrument: _instrument.Draw(ui); break;
            default: DrawSongs(ui); break;
        }
        ui.EndScroll();

        var last = _step == Step.Songs || _only is not null;
        ui.BeginRow([160, 0, 200]);
        ui.BeginDisabled(Busy);
        var back = false;
        if (_only is null) back = ui.Button(_backLabel); else ui.Reserve();
        ui.Reserve();
        ui.FocusByDefault();
        var next = ui.Button(_nextLabel, primary: true);
        ui.EndDisabled();
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);

        if (active && ui.Back())
        {
            if (Busy) { _latency.Stop(); _instrument.Cancel(); }
            else if (_only is null)
            {
                back = true;
            }
            else
            {
                next = true;
            }
        }
        if (next && last || back && _step == Step.Sound) _shell.Screens.Pop();
        else if (next) Go(_step + 1);
        else if (back) Go(_step - 1);
    }

    private void Text(Gui ui, string key) => ui.Label(_shell.T(key), TextStyle.Small, dim: true);

    private static void Note(Gui ui, string text, Vector4 color)
    {
        if (text.Length > 0) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), text, color);
    }

    // ---- 1: sound ------------------------------------------------------------------------------------------------

    private void DrawSound(Gui ui)
    {
        Text(ui, "setup.sound.1");
        ui.Space(4);
        _audio.DrawOutput(ui);
        var volume = App.Settings.Machine.OutputVolumeDb;
        if (ui.Slider(_shell.T("settings.volume"), ref volume, -60, 12, 0.5f, "0.0", " dB")) _audio.Now(App.Settings.Machine with { OutputVolumeDb = volume });
        // Is it the right output? A chime, the level going out, and the question.
        _audio.DrawSoundCheck(ui);
        ui.Space(4);
        Text(ui, "setup.sound.3");
        // Who is plugged in, with the level: strum to see it move. A guitar that was heard says so.
        var seats = App.Settings.Roster.Seats;
        if (seats.Count == 0) Note(ui, _shell.T("seats.none.how"), ui.Theme.Warn);
        ref readonly var status = ref App.Engine.Status;
        foreach (var seat in seats)
        {
            var peak = Running && seat.Index < status.InputCount ? status.Inputs[seat.Index].Peak : 0;
            var level = ui.HoldLevel(ref _peaks[seat.Index], peak);
            if (level > 0.03f && _instrumentHeard[seat.Index] != seat.Gear.Name)
            {
                _instrumentHeard[seat.Index] = seat.Gear.Name;
                _instrumentLabel[seat.Index] = _shell.T("setup.sound.heard", ("gear", seat.Gear.Name));
            }
            ui.PushId(seat.Index);
            ui.Meter(_instrumentHeard[seat.Index] == seat.Gear.Name ? _instrumentLabel[seat.Index] : seat.Gear.Name,
                Gui.MeterOf(level), warn: 0.8f, bad: 0.97f);
            ui.PopId();
        }
        // What is rarely touched on a first run stays folded away.
        ui.Space(4);
        if (ui.Button(_soundMore ? _soundLessLabel : _soundMoreLabel)) _soundMore = !_soundMore;
        if (!_soundMore) return;
        Text(ui, "setup.sound.2");
        _audio.DrawDetails(ui);
    }
    private bool _soundMore;
    private readonly float[] _peaks = new float[RiffRind.Audio.Engine.EngineAbi.MaxInputs];
    private readonly string?[] _instrumentHeard = new string?[RiffRind.Audio.Engine.EngineAbi.MaxInputs];
    private readonly string[] _instrumentLabel = new string[RiffRind.Audio.Engine.EngineAbi.MaxInputs];

    // ---- 2: latency ----------------------------------------------------------------------------------------------

    private void DrawLatency(Gui ui)
    {
        var test = _latency.Test;
        if (test == LatencyTest.None)
        {
            Text(ui, "setup.latency.1");
            Text(ui, "setup.latency.2");
            ui.Space(4);
            if (!Running) { Note(ui, _shell.T(_only is null ? "setup.needsaudio" : "setup.needsaudio.settings"), ui.Theme.Warn); return; }
            var with = App.Settings.Machine.CalibrateWithGuitar && App.Settings.Roster.Seats.Count > 0 ? 0 : 1;
            // The tests in their order, each a row with its deed; then the numbers by hand.
            ui.BeginGroup(_shell.T("setup.latency.measure"));
            ui.BeginDisabled(App.Settings.Roster.Seats.Count == 0);
            if (ui.Choice(_shell.T("setup.latency.with"), ref with, _tapWith)) _audio.Now(App.Settings.Machine with { CalibrateWithGuitar = with == 0 });
            ui.EndDisabled();
            var run = _shell.T("setup.latency.run");
            if (ui.ActionRow(_shell.T("setup.latency.audio"), run)) StartTest(LatencyTest.Audio);
            if (ui.ActionRow(_shell.T("setup.latency.video"), run)) StartTest(LatencyTest.Video);
            if (ui.ActionRow(_shell.T("setup.latency.check"), run)) StartTest(LatencyTest.Check);
            ui.EndGroup();

            if (_latency.Result is { } r)
            {
                _latencyNote = $"{_shell.T(r.Test == LatencyTest.Audio ? "setup.latency.audio.done" : "setup.latency.video.done")}: {r.Ms:0} ms (±{r.SpreadMs:0} ms)"
                    + (r.Unsteady ? $". {_shell.T("setup.latency.unsteady")}" : "");
            }
            else if (_latency.Failure != LatencyFailure.None)
            {
                _latencyNote = _shell.T(_latency.Failure == LatencyFailure.ClicksEnded ? "setup.latency.ended" : "setup.latency.nostream");
            }

            Note(ui, _latencyNote, _latency.Failure != LatencyFailure.None || _latency.Result is { Unsteady: true } ? ui.Theme.Warn : ui.Theme.Good);

            var av = App.Settings.Machine.CurrentAv;
            var reported = (int)Math.Round(App.Session.ReportedLatency * 1000);
            if ((av.AudioMs, av.VideoMs, reported) != _offsetsOf)
            {
                _offsetsOf = (av.AudioMs, av.VideoMs, reported);
                _offsets = _shell.T("setup.latency.now", ("sound", av.AudioMs), ("picture", av.VideoMs))
                    + " · " + _shell.T("setup.latency.reported", ("ms", reported));
            }
            // By hand, for fine-tuning after the check.
            ui.BeginGroup(_shell.T("setup.latency.byhand"));
            float audio = av.AudioMs, video = av.VideoMs;
            var edited = ui.Slider(_shell.T("setup.latency.sound.ms"), ref audio, -100, 400, 1, "0", " ms");
            edited |= ui.Slider(_shell.T("setup.latency.picture.ms"), ref video, -100, 300, 1, "0", " ms");
            if (edited) _audio.Now(App.Settings.Machine.WithAv(new AvOffsets { AudioMs = audio, VideoMs = video, MeasuredBy = OffsetSource.ByHand }));
            ui.BeginDisabled(av.AudioMs == 0 && av.VideoMs == 0);
            if (ui.ActionRow(_shell.T("setup.latency.reset.label"), _shell.T("setup.latency.reset"))) _audio.Now(App.Settings.Machine.WithAv(new AvOffsets()));
            ui.EndDisabled();
            ui.Note(_offsets);
            ui.EndGroup();
            return;
        }

        var key = test switch
        {
            LatencyTest.Audio => _latency.WithGuitar ? "setup.latency.audio.strum" : "setup.latency.audio.press",
            LatencyTest.Video => _latency.WithGuitar ? "setup.latency.video.strum" : "setup.latency.video.press",
            _ => "setup.latency.check.watch",
        };
        ui.Label(_shell.T(key));
        if (test != LatencyTest.Check)
        {
            Span<char> count = stackalloc char[16];
            count.TryWrite($"{_latency.Count} / {LatencyCalibration.Taps}", out var n);
            ui.Label(count[..n], TextStyle.Heading);
        }
        DrawLane(ui, test);
        if (ui.Button(_shell.T("setup.stop"))) _latency.Stop();
    }

    private void StartTest(LatencyTest test)
    {
        _latencyNote = "";
        _shell.Keys.Clear();
        _latency.Start(test);
    }

    /// <summary>Blocks falling onto a line on every pulse (picture test and check) and a light that shows a tap was caught.</summary>
    private void DrawLane(Gui ui, LatencyTest test)
    {
        var area = ui.Reserve(test == LatencyTest.Audio ? 60 : 240);
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(area), theme.Inset, theme.Radius * ui.Unit);
        var flash = (float)Math.Clamp(1 - _latency.LastTapAgo / 0.15, 0, 1);
        ui.Draw.Rect(ui.Px(new RectF(area.Right - 40, area.Y + 16, 24, 24)), Vector4.Lerp(theme.Control, theme.Good, flash), 12 * ui.Unit);
        if (test == LatencyTest.Audio) return;

        const float speed = 340; // units per second
        var now = _latency.PulseTime;
        var period = LatencyCalibration.Period;
        var lineY = area.Bottom - 30;
        var hit = Math.Abs(now - Math.Round(now / period) * period) < 0.04 && now > -0.05;
        ui.Draw.PushClip(ui.Px(area));
        ui.Draw.Rect(ui.Px(new RectF(area.X + 16, lineY - (hit ? 3 : 1.5f), area.W - 32, hit ? 6 : 3)), hit ? theme.Text : theme.TextDim);
        var first = Math.Max(0, (int)Math.Floor(now / period));
        for (var k = first; k < first + 6; k++)
        {
            var dt = k * period - now;
            if (dt < -0.15) continue;
            var y = lineY - (float)dt * speed;
            if (y < area.Y - 20) break;
            ui.Draw.Rect(ui.Px(new RectF(area.X + area.W * 0.3f, y - 12, area.W * 0.4f, 12)), k % 4 == 0 ? theme.Warn : theme.Accent, 3 * ui.Unit);
        }
        ui.Draw.PopClip();
    }

    // ---- 4: songs ------------------------------------------------------------------------------------------------

    private void DrawSongs(Gui ui)
    {
        var library = App.Songs;
        Text(ui, "setup.songs.1");
        ui.Space(4);
        var machine = App.Settings.Machine;
        if (_foldersVersion != machine.SongFolders.Count)
        {
            _foldersVersion = machine.SongFolders.Count;
            _folders = [AppPaths.DefaultSongsFolder, .. SongSources.RocksmithFolders().Select(f => $"{f}  (Rocksmith 2014)")];
            ReadKeys();
        }
        foreach (var folder in _folders) ui.Label(folder);
        // The player's own folders can be taken out again.
        for (var i = 0; i < machine.SongFolders.Count; i++)
        {
            ui.PushId(i);
            ui.BeginRow([0, 120]);
            ui.TextIn(ui.Reserve(), machine.SongFolders[i], ui.Theme.Text);
            var remove = ui.Button(_shell.T("setup.songs.remove"));
            ui.EndRow();
            ui.PopId();
            if (!remove) continue;
            var gone = machine.SongFolders[i];
            _shell.Confirm(_shell.T("setup.songs.remove.ask", ("folder", gone)), _shell.T("setup.songs.remove.lost"), _shell.T("setup.songs.remove"), () =>
            {
                var now = App.Settings.Machine;
                _audio.Now(now with { SongFolders = [.. now.SongFolders.Where(f => f != gone)] }); // the library rescans by itself
            });
            break;
        }
        // Another folder: typed and added, or found with the folder browser (taken as soon as it is chosen).
        ui.BeginToolRow(2);
        ui.TextField(_shell.T("setup.songs.add"), _folder);
        var browse = ui.RowTool(Icon.Ellipsis, "browse", tip: _shell.T("tip.browse"));
        var add = ui.RowTool(Icon.Plus, "add", tip: _shell.T("tip.folder.add"));
        ui.EndToolRow();
        if (add && _folder.Length > 0) AddFolder(AppPaths.FromTyped(_folder.ToString()));
        if (browse) _shell.Screens.Push(new FolderScreen(_shell, _shell.T("setup.songs.add.browse"), Home, folder => AddFolder(folder)));
        Note(ui, _folderNote, ui.Theme.Warn);

        // The Rocksmith keys: found or not, the key file found with the browser (copied into place), and the folder they go in.
        ui.Space(4);
        ui.BeginToolRow(2);
        ui.TextIn(ui.Reserve(), _keys, _keysFound ? ui.Theme.Text : ui.Theme.Warn);
        if (ui.RowTool(Icon.Ellipsis, "choose key file", tip: _shell.T("tip.keys.browse")))
            _shell.Screens.Push(new FolderScreen(_shell, _shell.T("setup.songs.keys.browse"), Home, TakeKeys, files: "*.json", fileIcon: Icon.Lock));
        if (ui.RowTool(Icon.FolderOpen, "reveal", tip: _shell.T("tip.reveal")) && FileManager.OpenFolder(Path.GetDirectoryName(RocksmithKeys.DefaultPath)!) is { } failed) ui.Toast(failed, ToastKind.Error);
        ui.EndToolRow();
        if (!_keysFound) ui.Paragraph(_keysWhere, TextStyle.Small, dim: true);
        if (_keysNote.Length > 0) ui.Paragraph(_keysNote, TextStyle.Small);

        var (done, total) = library.Progress;
        var now = (_shell.Songs.Count, done, total, library.Scanning);
        if (now != _songsOf)
        {
            _songsOf = now;
            _songs = library.Scanning ? _shell.T("songs.scanning", ("done", done), ("total", total)) : _shell.T("songs.count", ("n", _shell.Songs.Count));
        }
        ui.Label(_songs, TextStyle.Heading);
        ui.BeginDisabled(library.Scanning);
        ui.BeginActions();
        if (ui.Button(_shell.T("songs.rescan"))) library.Rescan();
        ui.EndActions();
        ui.EndDisabled();
    }

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private void ReadKeys()
    {
        _keysFound = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out _) is not null;
        _keys = _shell.T(_keysFound ? "setup.songs.keys.found" : "setup.songs.keys.missing");
        _keysWhere = _shell.T("setup.songs.keys.where", ("path", RocksmithKeys.DefaultPath));
    }

    /// <summary>The key file the player chose: copied into place when it reads as keys, and the songs read again with them.</summary>
    private void TakeKeys(string file)
    {
        if (RocksmithKeys.Install(file, RocksmithKeys.DefaultPath, out var error) is null)
        {
            _keysNote = _shell.T("setup.songs.keys.bad", ("problem", error ?? ""));
            return;
        }
        ReadKeys();
        _keysNote = _shell.T("setup.songs.keys.taken");
        App.Songs.Rescan();
    }

    private void AddFolder(string? folder)
    {
        if (folder is null || !Directory.Exists(folder))
        {
            _folderNote = _shell.T("setup.songs.nofolder", ("folder", folder ?? _folder.ToString()));
            return;
        }
        var machine = App.Settings.Machine;
        _audio.Now(machine with { SongFolders = [.. machine.SongFolders.Append(folder).Distinct()] });
        _folder.Set("");
        _folderNote = "";
    }
}
