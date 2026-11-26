using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The first-run setup, also reachable from the settings: sound devices, the latency of this output (sound and
/// picture), the guitar for note detection, and where the songs are. Every step can be skipped. The settings also
/// open single steps of it (measuring the latency, calibrating a guitar, the song folders).
/// </summary>
internal sealed class SetupScreen : IScreen
{
    internal enum Step { Sound, Latency, Guitar, Songs }

    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly string[] StepTitles = ["setup.sound", "setup.latency", "setup.guitar", "setup.songs"];

    private readonly ShellContext _shell;
    private readonly AudioSection _audio;
    private readonly LatencyCalibration _latency;
    private readonly GuitarCalibrationRun _guitar;
    private readonly TextBuffer _folder = new(256);
    private readonly TextBuffer _guitarName;
    private readonly Step? _only;
    private readonly string[] _tapWith;
    private readonly string _soundMoreLabel, _soundLessLabel;
    private Step _step;
    private string _backLabel = "", _nextLabel = "";
    private string _heading = "", _offsets = "", _latencyNote = "", _guitarNote = "", _pick = "", _songs = "", _keys = "", _folderNote = "";
    private (float Audio, float Video, int Reported) _offsetsOf = (float.NaN, float.NaN, 0);
    private string _guitarWarn = "";
    private (int Target, GuitarCalibrationStep Step) _pickOf = (-1, GuitarCalibrationStep.Idle);
    private GuitarFeedback _feedbackOf;
    private (int Songs, int Done, int Total, bool Scanning) _songsOf = (-1, 0, 0, false);
    private string[] _folders = [];
    private int _foldersVersion = -1;

    /// <param name="only">Show this step alone (from the settings), not the whole setup.</param>
    /// <param name="seat">The seat whose gear the guitar step calibrates and whose guitar the latency step listens to.</param>
    public SetupScreen(ShellContext shell, Step? only = null, int seat = 0)
    {
        _shell = shell;
        _only = only;
        _guitarName = new TextBuffer(shell.T("setup.guitar.name"), 64);
        var app = shell.App;
        _audio = new AudioSection(shell) { TestOnChange = only is null };
        _latency = new LatencyCalibration(app.Engine, app.Settings, app.Session) { Seat = seat };
        _guitar = new GuitarCalibrationRun(app.Engine, app.Settings) { Seat = seat };
        _tapWith = [shell.T("setup.latency.guitar"), shell.T("setup.latency.key")];
        _soundMoreLabel = $"{shell.T("setup.sound.more")}##soundmore";
        _soundLessLabel = $"{shell.T("setup.sound.less")}##soundmore";
        Go(only ?? Step.Sound);
    }

    private AppHost App => _shell.App;
    private bool Running => App.Engine.IsRunning;
    private bool Busy => _latency.Test != LatencyTest.None || _guitar.Active;

    private void Go(Step step)
    {
        _latency.Stop();
        _guitar.Cancel();
        _step = step;
        _heading = _only is null ? $"{(int)step + 1} / {StepTitles.Length}  {_shell.T(StepTitles[(int)step])}" : _shell.T(StepTitles[(int)step]);
        // The same ids on every step, so the focus stays on Next from step to step.
        _backLabel = $"{_shell.T(step == Step.Sound ? "setup.leave" : "setup.back")}##back";
        _nextLabel = $"{_shell.T(_only is not null ? "setup.done" : step == Step.Songs ? "setup.finish" : "setup.next")}##next";
    }

    public void Leave()
    {
        _latency.Dispose();
        _guitar.Dispose();
        if (_only is null) _audio.Now(App.Settings.Machine with { SetupDone = true }); // finished or not: it doesn't come back by itself
        _audio.Flush();
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        if (Busy) _shell.GuitarBusy = true; // strums and plucks are the test's, not button presses
        // While a test takes key taps, Space and Enter are taps, not "press the focused button".
        var keyTaps = _latency.Test != LatencyTest.None && !_latency.WithGuitar;
        if (_latency.Test != LatencyTest.None)
        {
            while (_shell.Keys.TryTake(out var key, out var ns))
                if (key is Key.Space or Key.Enter or Key.KeypadEnter) _latency.KeyTap(ns);
            if (keyTaps) ui.Input.Take(NavAction.Confirm);
            _latency.Update();
        }
        _guitar.Update();

        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        if (_only is null)
        {
            ui.Label(_shell.T("setup.title"), TextStyle.Title);
            ui.Label(_heading, TextStyle.Heading);
        }
        else ui.Label(_heading, TextStyle.Title);
        var footer = ui.Theme.RowHeight + ui.Theme.Gap;
        ui.BeginScroll("setup", ui.Remaining - footer);
        switch (_step)
        {
            case Step.Sound: DrawSound(ui); break;
            case Step.Latency: DrawLatency(ui); break;
            case Step.Guitar: DrawGuitar(ui); break;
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
        ui.HintBar(Hints);

        if (active && ui.Back())
        {
            if (Busy) { _latency.Stop(); _guitar.Cancel(); }
            else if (_only is null) back = true;
            else next = true;
        }
        if (next && last || back && _step == Step.Sound) _shell.Screens.Pop();
        else if (next) Go(_step + 1);
        else if (back) Go(_step - 1);
    }

    private void Text(Ui.Ui ui, string key) => ui.Label(_shell.T(key), TextStyle.Small, dim: true);

    private void Note(Ui.Ui ui, string text, Vector4 color)
    {
        if (text.Length > 0) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), text, color);
    }

    // ---- 1: sound ------------------------------------------------------------------------------------------------

    private void DrawSound(Ui.Ui ui)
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
        var seats = App.Settings.Seats;
        if (seats.Count == 0) Note(ui, _shell.T("seats.none.how"), ui.Theme.Warn);
        ref readonly var status = ref App.Engine.Status;
        foreach (var seat in seats)
        {
            var peak = Running && seat.Index < status.InputCount ? status.Inputs[seat.Index].Peak : 0;
            _peaks[seat.Index] = Math.Max(peak, _peaks[seat.Index] * 0.92f);
            var level = _peaks[seat.Index];
            if (level > 0.03f && _guitarHeard[seat.Index] != seat.Gear.Name)
            {
                _guitarHeard[seat.Index] = seat.Gear.Name;
                _guitarLabel[seat.Index] = $"{seat.Gear.Name}: {_shell.T("setup.sound.heard")}";
            }
            ui.PushId(seat.Index);
            ui.Meter(_guitarHeard[seat.Index] == seat.Gear.Name ? _guitarLabel[seat.Index] : seat.Gear.Name,
                level <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(level) + 60) / 60, 0, 1), warn: 0.8f, bad: 0.97f);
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
    private readonly float[] _peaks = new float[Fretbuzz.Engine.EngineAbi.MaxInputs];
    private readonly string?[] _guitarHeard = new string?[Fretbuzz.Engine.EngineAbi.MaxInputs];
    private readonly string[] _guitarLabel = new string[Fretbuzz.Engine.EngineAbi.MaxInputs];

    // ---- 2: latency ----------------------------------------------------------------------------------------------

    private void DrawLatency(Ui.Ui ui)
    {
        var test = _latency.Test;
        if (test == LatencyTest.None)
        {
            Text(ui, "setup.latency.1");
            Text(ui, "setup.latency.2");
            ui.Space(4);
            if (!Running) { Note(ui, _shell.T(_only is null ? "setup.needsaudio" : "setup.needsaudio.settings"), ui.Theme.Warn); return; }
            var with = App.Settings.Machine.CalibrateWithGuitar && App.Settings.Seats.Count > 0 ? 0 : 1;
            ui.BeginDisabled(App.Settings.Seats.Count == 0);
            if (ui.Choice(_shell.T("setup.latency.with"), ref with, _tapWith)) _audio.Now(App.Settings.Machine with { CalibrateWithGuitar = with == 0 });
            ui.EndDisabled();
            if (ui.Button(_shell.T("setup.latency.audio"))) StartTest(LatencyTest.Audio);
            if (ui.Button(_shell.T("setup.latency.video"))) StartTest(LatencyTest.Video);
            if (ui.Button(_shell.T("setup.latency.check"))) StartTest(LatencyTest.Check);

            if (_latency.Result is { } r)
                _latencyNote = $"{_shell.T(r.Test == LatencyTest.Audio ? "setup.latency.audio.done" : "setup.latency.video.done")}: {r.Ms:0} ms (±{r.SpreadMs:0} ms)"
                    + (r.Unsteady ? $". {_shell.T("setup.latency.unsteady")}" : "");
            else if (_latency.Failure != LatencyFailure.None) _latencyNote = _shell.T(_latency.Failure == LatencyFailure.ClicksEnded ? "setup.latency.ended" : "setup.latency.nostream");
            Note(ui, _latencyNote, _latency.Failure != LatencyFailure.None || _latency.Result is { Unsteady: true } ? ui.Theme.Warn : ui.Theme.Good);

            var av = App.Settings.Machine.CurrentAv;
            var reported = (int)Math.Round(App.Session.ReportedLatency * 1000);
            if ((av.AudioMs, av.VideoMs, reported) != _offsetsOf)
            {
                _offsetsOf = (av.AudioMs, av.VideoMs, reported);
                _offsets = $"{_shell.T("setup.latency.now")}: {_shell.T("setup.latency.sound")} {av.AudioMs:0} ms, {_shell.T("setup.latency.picture")} {av.VideoMs:0} ms"
                    + $" · {_shell.T("setup.latency.reported")} {reported} ms";
            }
            ui.Label(_offsets, TextStyle.Small, dim: true);
            // By hand, for fine-tuning after the check.
            float audio = av.AudioMs, video = av.VideoMs;
            var edited = ui.Slider(_shell.T("setup.latency.sound.ms"), ref audio, -100, 400, 1, "0", " ms");
            edited |= ui.Slider(_shell.T("setup.latency.picture.ms"), ref video, -100, 300, 1, "0", " ms");
            if (edited) _audio.Now(App.Settings.Machine.WithAv(new AvOffsets { AudioMs = audio, VideoMs = video, Input = "manual" }));
            ui.BeginDisabled(av.AudioMs == 0 && av.VideoMs == 0);
            if (ui.Button(_shell.T("setup.latency.reset"))) _audio.Now(App.Settings.Machine.WithAv(new AvOffsets()));
            ui.EndDisabled();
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
    private void DrawLane(Ui.Ui ui, LatencyTest test)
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

    // ---- 3: guitar -----------------------------------------------------------------------------------------------

    private void DrawGuitar(Ui.Ui ui)
    {
        var run = _guitar;
        if (run.Feedback != _feedbackOf)
        {
            _feedbackOf = run.Feedback;
            _guitarNote = Describe(run.Feedback);
        }
        switch (run.Step)
        {
            case GuitarCalibrationStep.Idle:
                Text(ui, "setup.guitar.1");
                Text(ui, "setup.guitar.2");
                ui.Space(4);
                if (!Running) { Note(ui, _shell.T(_only is null ? "setup.needsaudio" : "setup.needsaudio.settings"), ui.Theme.Warn); return; }
                if (_guitar.Seat >= App.Settings.Seats.Count) { Note(ui, _shell.T("seats.none.how"), ui.Theme.Warn); return; }
                if (ui.Button(_shell.T("setup.guitar.start")))
                {
                    _pickOf = (-1, GuitarCalibrationStep.Idle);
                    run.Start(_guitarName.ToString());
                }
                Note(ui, _guitarNote, run.Feedback.IsProblem ? ui.Theme.Warn : ui.Theme.Good);
                break;
            case GuitarCalibrationStep.Silence:
                ui.Label(_shell.T("setup.guitar.mute"));
                ui.Meter("", (float)run.SilenceProgress, warn: 2, bad: 2);
                if (ui.Button(_shell.T("setup.stop"))) run.Cancel();
                break;
            case GuitarCalibrationStep.Plucks:
                if (_pickOf != (run.Target, run.Step))
                {
                    _pickOf = (run.Target, run.Step);
                    var (s, fret) = run.Targets[run.Target];
                    var tuning = run.Tuning;
                    var where = fret == 0 ? _shell.T("setup.guitar.open") : $"{_shell.T("setup.guitar.fret")} {fret}";
                    _pick = $"{run.Target + 1} / {run.Targets.Count}:  {_shell.T("setup.guitar.string")} {tuning.StringCount - s} ({Notes.Name(tuning.Strings[s], signs: true)}) {where}  →  {Notes.Name(tuning.Strings[s] + fret, signs: true)}";
                }
                ui.Label(_shell.T("setup.guitar.pick"));
                ui.Label(_pick, TextStyle.Heading);
                DrawPluckNeck(ui, run);
                ui.Meter(_shell.T("settings.level"), (float)Math.Clamp((run.LevelDb + 60) / 60, 0, 1), warn: 0.8f, bad: 0.98f);
                Note(ui, _guitarNote, run.Feedback.IsProblem ? ui.Theme.Warn : ui.Theme.Good);
                ui.BeginRow([0, 0]);
                if (ui.Button(_shell.T("setup.guitar.skip"))) run.Skip();
                if (ui.Button(_shell.T("setup.stop"))) run.Cancel();
                ui.EndRow();
                break;
            default:
                if (_pickOf.Step != GuitarCalibrationStep.Done)
                {
                    _pickOf = (0, GuitarCalibrationStep.Done);
                    var p = run.Profile;
                    _pick = $"{p.Plucks.Count} / {run.Targets.Count} · {p.TuningOffsetCents:+0;-0} cents · {_shell.T("setup.guitar.noise")} {20 * Math.Log10(Math.Max(1e-9, p.NoiseRms)):0} dBFS";
                    // Open strings more than 10 cents away from where the whole guitar sits; plucks barely above the noise.
                    var strings = run.Tuning.StringCount;
                    var off = p.Plucks.Where(x => x.Fret == 0 && Math.Abs(x.Cents - p.TuningOffsetCents) > 10).Select(x => (strings - x.String).ToString()).ToArray();
                    _guitarWarn = off.Length > 0 ? $"{_shell.T("setup.guitar.outoftune")} {string.Join(", ", off)}"
                        : p.SignalToNoiseDb < 25 ? _shell.T("setup.guitar.quiet") : "";
                }
                ui.Label(_shell.T("setup.guitar.done"));
                ui.Label(_pick, TextStyle.Small, dim: true);
                Note(ui, _guitarWarn, ui.Theme.Warn);
                if (run.Profile.Plucks.Count < run.Targets.Count / 2) Note(ui, _shell.T("setup.guitar.few"), ui.Theme.Warn);
                ui.TextField(_shell.T("setup.guitar.name.label"), _guitarName);
                ui.BeginRow([0, 0]);
                ui.BeginDisabled(_guitarName.Length == 0);
                var save = ui.Button(_shell.T("setup.guitar.save"));
                ui.EndDisabled();
                if (save)
                {
                    run.Save(_guitarName.ToString());
                    _guitarNote = _shell.T("setup.guitar.saved");
                    _feedbackOf = run.Feedback;
                }
                if (ui.Button(_shell.T("setup.guitar.discard"))) run.Discard();
                ui.EndRow();
                break;
        }
    }

    /// <summary>
    /// Where to pick, on the tuner's neck: the string breathes, a dot on the fret to hold (a ring off the nut for the
    /// open string), and a tick on every string that is done.
    /// </summary>
    private static readonly string FrettedLabel = GuitarCalibrationRun.Fretted.ToString();
    private Tuning? _neckTuning;
    private string[] _neckNames = [];

    private void DrawPluckNeck(Ui.Ui ui, GuitarCalibrationRun run)
    {
        var tuning = run.Tuning;
        var n = tuning.StringCount;
        if (run.Target >= run.Targets.Count) return;
        if (!ReferenceEquals(tuning, _neckTuning))
        {
            _neckTuning = tuning;
            _neckNames = [.. tuning.Strings.Select(m => Notes.Name(m, tuning.PrefersFlats, signs: true))];
        }
        var (target, fret) = run.Targets[run.Target];
        var view = App.Settings.ProfileOf(run.Seat).View;
        var theme = ui.Theme;
        var neck = ui.Fretboard(ui.Reserve(Ui.Ui.FretboardHeight(n)).Inset(4, 6), n, GuitarCalibrationRun.Fretted + 2, view.LeftHanded, view.LowStringOnTop);
        var breath = 0.5f + 0.5f * MathF.Sin((float)(Environment.TickCount64 % 1600 / 1600.0 * 2 * Math.PI));
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == target) ui.FretboardString(neck, i, c, 1, breath * 0.6f);
            else ui.FretboardString(neck, i, c with { W = 0.45f });
        }
        for (var i = 0; i < n; i++)
        {
            // Both of a string's picks (open, then fretted) come before the next string's.
            var done = run.Target >= 2 * i + 2;
            ui.FretboardPeg(neck, i, _neckNames[i], theme.Strings.Color(i, n), i == target, done ? "✓" : default, theme.Good);
        }
        ui.FretboardDot(neck, target, fret, theme.Strings.Color(target, n), fret > 0 ? FrettedLabel : default);
    }

    /// <summary>The calibration's last finding in words.</summary>
    private static string Describe(GuitarFeedback f) => f.Kind switch
    {
        GuitarFeedbackKind.NoTap => "Couldn't listen to the input.",
        GuitarFeedbackKind.NoiseHigh => $"The input is noisy ({f.Db:0} dBFS while muted): check the cable and gain, or that the strings were muted. Continuing.",
        GuitarFeedbackKind.NoiseOk => $"Noise floor {f.Db:0} dBFS.",
        GuitarFeedbackKind.NoPitch => "No clear pitch. Pick a little harder and let it ring.",
        GuitarFeedbackKind.WrongNote => $"That sounded like {Notes.Name(f.HeardMidi, signs: true)}, expected {Notes.Name(f.Midi, signs: true)}. Try again.",
        GuitarFeedbackKind.PluckClipped => $"{Notes.Name(f.Midi, signs: true)}: {f.Cents:+0;-0} cents. It clipped ({f.Db:0.0} dBFS): lower the input gain or the guitar's volume.",
        GuitarFeedbackKind.PluckOk => $"{Notes.Name(f.Midi, signs: true)}: {f.Cents:+0;-0} cents, {f.Db:0} dBFS.",
        _ => "",
    };

    // ---- 4: songs ------------------------------------------------------------------------------------------------

    private void DrawSongs(Ui.Ui ui)
    {
        var library = App.Songs;
        Text(ui, "setup.songs.1");
        ui.Space(4);
        var machine = App.Settings.Machine;
        if (_foldersVersion != machine.SongFolders.Count)
        {
            _foldersVersion = machine.SongFolders.Count;
            _folders = [AppPaths.DefaultSongsFolder, .. SongSources.RocksmithFolders().Select(f => $"{f}  (Rocksmith 2014)")];
            var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out _);
            _keys = keys is not null ? _shell.T("setup.songs.keys.found") : $"{_shell.T("setup.songs.keys.missing")} {RocksmithKeys.DefaultPath}";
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
            var at = i;
            _audio.Now(machine with { SongFolders = [.. machine.SongFolders.Where((_, k) => k != at)] });
            App.Songs.Rescan();
            break;
        }
        ui.BeginRow([0, 120]);
        ui.TextField(_shell.T("setup.songs.add"), _folder);
        if (ui.Button(_shell.T("setup.songs.add.button")) && _folder.Length > 0) AddFolder();
        ui.EndRow();
        Note(ui, _folderNote, ui.Theme.Warn);
        ui.Label(_keys, TextStyle.Small, dim: true);

        var (done, total) = library.Progress;
        var now = (_shell.Songs.Count, done, total, library.Scanning);
        if (now != _songsOf)
        {
            _songsOf = now;
            _songs = library.Scanning ? $"{_shell.T("songs.scanning")} {done} / {total}" : $"{_shell.Songs.Count} {_shell.T("songs.count")}";
        }
        ui.Label(_songs, TextStyle.Heading);
        ui.BeginDisabled(library.Scanning);
        if (ui.Button(_shell.T("songs.rescan"))) library.Rescan();
        ui.EndDisabled();
    }

    private void AddFolder()
    {
        var typed = _folder.ToString().Trim().Replace("~", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(typed));
        if (!Directory.Exists(folder))
        {
            _folderNote = $"{folder}: {_shell.T("setup.songs.nofolder")}";
            return;
        }
        var machine = App.Settings.Machine;
        _audio.Now(machine with { SongFolders = [.. machine.SongFolders.Append(folder).Distinct()] });
        _folder.Set("");
        _folderNote = "";
        App.Songs.Rescan();
    }
}
