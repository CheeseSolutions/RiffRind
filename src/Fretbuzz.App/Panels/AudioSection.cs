using Fretbuzz.Play.Playback;
using Fretbuzz.Synth;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels;

/// <summary>
/// The audio rows of the settings and of the first-run setup: on/off and state, audio system, output, guitar input
/// and channel, buffer, input level and gain, volumes. A change that restarts the audio (devices, buffer) waits
/// until the choice has stood for a moment, so stepping through a list doesn't restart the engine at every step;
/// everything else applies at once.
/// </summary>
internal sealed class AudioSection
{
    private static readonly int[] Buffers = [32, 64, 128, 256, 512];
    private static readonly string[] BufferNames = [.. Buffers.Select(b => b.ToString())];
    private const float SettleSeconds = 0.7f;

    private readonly ShellContext _shell;
    private readonly BackendKind[] _backends;
    private readonly string[] _backendNames;

    // Audio changes waiting to be applied.
    private MachineSettings? _draft;
    private float _settle;

    // The device lists as the choices show them (index 0: not set).
    private IReadOnlyList<DeviceInfo>? _devicesSeen;
    private string _outputSeen = "\0";
    private string[] _outputIds = [], _outputNames = [];

    private string _status = "";
    private (bool Running, bool Configured, int Rate, int Frames, int Latency, string? Error) _statusOf = (false, false, -1, 0, 0, null);
    private string _glitches = "";
    private long _glitchesOf = -1;
    private float _outPeak;
    // Crackles that keep coming: the count when the current ten seconds began, and the buffer size then offered.
    private const float GlitchWindowSeconds = 10;
    private const int GlitchesToSuggest = 3, LargestSuggested = 256;
    private float _glitchWindow;
    private long _glitchesAtWindow = -1;
    private int _suggested;
    private string _suggestLabel = "";

    public AudioSection(ShellContext shell)
    {
        _shell = shell;
        _backends = [.. Enum.GetValues<BackendKind>().Where(shell.App.Engine.IsBackendAvailable)];
        _backendNames = [.. _backends.Select(BackendLabel)];
    }

    private static string BackendLabel(BackendKind kind) => kind switch
    {
        BackendKind.PipeWire => "PipeWire",
        BackendKind.Jack => "JACK (fallback)",
        BackendKind.Wasapi => "WASAPI exclusive",
        BackendKind.Asio => "ASIO",
        BackendKind.CoreAudio => "CoreAudio",
        _ => kind.ToString(),
    };

    private AppHost App => _shell.App;
    /// <summary>The machine settings as the section shows them: with the audio changes that are still waiting.</summary>
    public MachineSettings Shown => _draft ?? App.Settings.Machine;

    /// <summary>A change that restarts the audio: applied once it has stood for a moment.</summary>
    private void Later(MachineSettings next)
    {
        _draft = next;
        _settle = SettleSeconds;
    }

    /// <summary>
    /// A change that applies at once. <paramref name="next"/> is made from the stored settings; the audio changes that
    /// are still waiting stay waiting.
    /// </summary>
    public void Now(MachineSettings next)
    {
        App.Settings.Set(next);
        if (_draft is not { } d) return;
        _draft = next with { Backend = d.Backend, OutputDevice = d.OutputDevice, Frames = d.Frames, AllowSharedMode = d.AllowSharedMode };
    }

    private MachineSettings Stored => App.Settings.Machine;

    /// <summary>Applies what is waiting now (the screen is being left).</summary>
    public void Flush()
    {
        StopTest();
        if (_draft is null) return;
        Apply();
    }

    private void Apply()
    {
        if (_draft is not { } draft) return;
        // Another output: the test sound says by itself whether it is the right one (where that is asked for).
        if (TestOnChange && draft.OutputDevice.Length > 0 && draft.OutputDevice != App.Settings.Machine.OutputDevice && App.Session.Song is null) _testWhenRunning = AfterRestartSeconds;
        App.Settings.Set(draft);
        _draft = null;
        _heard = null;
        _asked = false; // (the answer was about the output before)
    }

    // ---- "Is this the right output?" -----------------------------------------------------------------------------

    /// <summary>Play the test sound by itself once the audio runs on a newly chosen output (the first-run setup).</summary>
    public bool TestOnChange { get; set; }
    private SongPlayer? _test;
    private float _testWhenRunning = -1;
    /// <summary>The answer to "did you hear it?": null while it wasn't asked or answered.</summary>
    private bool? _heard;
    private bool _asked;

    /// <summary>The test sound can't play over a song that is open (it uses the song's way into the engine).</summary>
    private bool CanTest => App.Engine.IsRunning && App.Session.Song is null;

    private void StartTest()
    {
        StopTest();
        if (!CanTest) return;
        _test = App.Session.StartAudio(() => new TestSound(), TestSound.Seconds);
        if (_test is null) return;
        _test.Volume = 1; // the song volume is for songs: this is to be heard
        _test.Play();
        _asked = true;
        _heard = null;
    }

    private void StopTest()
    {
        if (_test is null) return;
        _test = null;
        App.Session.Close();
    }

    /// <summary>
    /// The rows that answer "is this the right output?": a button that plays a short chime, the output's level,
    /// and after the chime the question whether it was heard, with what to check when it wasn't.
    /// </summary>
    public void DrawSoundCheck(Gui ui)
    {
        UpdateTest();
        ui.BeginDisabled(!CanTest || _test is not null);
        if (ui.Button(_shell.T(_test is not null ? "sound.test.playing" : "sound.test"))) AskForTest();
        ui.EndDisabled();
        DrawOutputLevel(ui);
        DrawHeard(ui);
    }

    /// <summary>The test ends by itself; one asked for while the audio was restarting starts once it runs.</summary>
    private void UpdateTest()
    {
        if (_test is { } playing && (playing.Ended || playing.Error is not null)) StopTest();
        if (_testWhenRunning >= 0 && App.Engine.IsRunning && _draft is null && (_testWhenRunning -= _shell.Dt) < 0)
        {
            _testWhenRunning = -1;
            StartTest();
        }
    }

    /// <summary>Plays the test now, or once a change that is still waiting has restarted the audio (it would cut the sound off).</summary>
    private void AskForTest()
    {
        if (_draft is null) StartTest();
        else _testWhenRunning = AfterRestartSeconds;
    }

    /// <summary>How long after the audio runs on a new output the test sound starts by itself.</summary>
    private const float AfterRestartSeconds = 0.6f;

    /// <summary>
    /// The test as a row among the device's settings, right where the output is chosen. While a song is open the
    /// row says why there is no test (it uses the song's way into the engine).
    /// </summary>
    private void DrawTestRow(Gui ui)
    {
        UpdateTest();
        var song = App.Session.Song is not null && _test is null;
        ui.BeginDisabled(!CanTest || _test is not null);
        if (ui.ActionRow(_shell.T(song ? "sound.test.song" : "sound.test.row"), _shell.T(_test is not null || _testWhenRunning >= 0 ? "sound.test.playing.short" : "sound.test.play"))) AskForTest();
        ui.EndDisabled();
        DrawOutputLevel(ui);
    }

    /// <summary>After the chime: was it heard, and what to check when it wasn't.</summary>
    private void DrawHeard(Gui ui)
    {
        if (!_asked) return;
        if (_heard is null)
        {
            ui.BeginRow([0, 120, 120]);
            ui.TextIn(ui.Reserve(), _shell.T("sound.heard.ask"), ui.Theme.Text);
            if (ui.Button(_shell.T("sound.heard.yes"))) _heard = true;
            if (ui.Button(_shell.T("sound.heard.no"))) _heard = false;
            ui.EndRow();
        }
        else if (_heard == true) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), _shell.T("sound.heard.good"), ui.Theme.Good);
        else
        {
            ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), _shell.T("sound.heard.bad"), ui.Theme.Warn);
            ui.Label(_shell.T("sound.heard.bad.1"), TextStyle.Small, dim: true);
            ui.Label(_shell.T(Shown.Mute ? "sound.heard.bad.mute" : "sound.heard.bad.2"), TextStyle.Small, dim: true);
        }
    }

    /// <summary>What goes out to the speakers right now.</summary>
    private void DrawOutputLevel(Gui ui)
    {
        var engine = App.Engine;
        ui.LevelMeter(_shell.T("settings.outlevel"), ref _outPeak, engine.IsRunning ? engine.Status.OutputPeak : 0);
    }

    /// <summary>
    /// Draws the rows into the current column: the state, on/off, devices, buffer, input level and gain, and with
    /// <paramref name="levels"/> the volumes and mute. Call every frame the section shows.
    /// </summary>
    public void Draw(Gui ui, bool levels = true)
    {
        DrawOutput(ui, choice: false);
        DrawDetails(ui, output: true, test: levels);
        if (levels) DrawLevels(ui);
    }

    /// <summary>The state of the audio and, with <paramref name="choice"/>, where it is heard: what a first run needs.</summary>
    public void DrawOutput(Gui ui, bool choice = true)
    {
        if (_draft is not null && (_settle -= _shell.Dt) <= 0) Apply();
        RefreshDevices();
        DrawStatus(ui);
        if (choice) OutputChoice(ui);
    }

    private void OutputChoice(Gui ui)
    {
        var m = Shown;
        var output = Math.Max(0, Array.IndexOf(_outputIds, m.OutputDevice));
        if (ui.Choice(_shell.T("settings.output"), ref output, _outputNames)) Later(m with { OutputDevice = _outputIds[output] });
    }

    /// <summary>On/off, the audio system, the buffer, looking for devices again, crackles; with <paramref name="output"/> the output too.</summary>
    public void DrawDetails(Gui ui, bool output = false, bool test = false)
    {
        var engine = App.Engine;
        var m = Shown;
        var on = engine.Started;
        ui.BeginGroup(_shell.T("settings.group.device"));
        ui.BeginDisabled(!m.IsConfigured && !on);
        if (ui.Toggle(_shell.T("settings.audio.on"), ref on))
        {
            StopTest();
            Apply();
            if (on) engine.Start(); else engine.Stop();
            Now(Stored with { AutoStart = on });
        }
        ui.EndDisabled();

        if (_backends.Length > 1)
        {
            var backend = Array.IndexOf(_backends, m.Backend);
            if (ui.Choice(_shell.T("settings.backend"), ref backend, _backendNames))
                Later(m with { Backend = _backends[backend], OutputDevice = "" }); // its devices have other names
        }
        if (output) OutputChoice(ui);
        var buffer = Array.IndexOf(Buffers, m.Frames);
        if (ui.Choice(_shell.T("settings.buffer"), ref buffer, BufferNames)) Later(m with { Frames = Buffers[buffer] });
        if (m.Backend == BackendKind.Wasapi)
        {
            var shared = m.AllowSharedMode;
            if (ui.Toggle(_shell.T("settings.shared"), ref shared)) Later(m with { AllowSharedMode = shared });
        }
        if (test) DrawTestRow(ui);
        ui.EndGroup();
        if (test) DrawHeard(ui);
        ui.BeginActions();
        if (ui.Button(_shell.T("settings.devices.refresh"))) engine.RefreshDevices();
        ui.EndActions();
        DrawHealth(ui);
    }

    /// <summary>The volumes, mute and the sound check.</summary>
    private void DrawLevels(Gui ui)
    {
        var m = Shown;
        ui.BeginGroup(_shell.T("settings.group.levels"));
        var volume = m.OutputVolumeDb;
        if (ui.Slider(_shell.T("settings.volume"), ref volume, -60, 12, 0.5f, "0.0", " dB")) Now(Stored with { OutputVolumeDb = volume });
        var songVolume = m.SongVolumeDb;
        if (ui.Slider(_shell.T("settings.songvolume"), ref songVolume, -40, 6, 1, "0", " dB")) Now(Stored with { SongVolumeDb = songVolume });
        var mute = m.Mute;
        if (ui.Toggle(_shell.T("settings.mute"), ref mute)) Now(Stored with { Mute = mute });
        ui.EndGroup();
    }

    private void DrawStatus(Gui ui)
    {
        var engine = App.Engine;
        ref readonly var s = ref engine.Status;
        var latency = s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0 && s.SampleRate > 0
            ? (int)MathF.Round((s.CaptureLatencyFrames + s.PlaybackLatencyFrames) * 10000f / (float)s.SampleRate) : -1;
        var now = (engine.IsRunning, Shown.IsConfigured, (int)s.SampleRate, s.Frames, latency, engine.Error);
        if (now != _statusOf)
        {
            _statusOf = now;
            _status = engine.IsRunning
                ? _shell.T("settings.status.running", ("khz", s.SampleRate / 1000), ("frames", s.Frames)) + (latency >= 0 ? " · " + _shell.T("settings.status.roundtrip", ("ms", latency / 10.0)) : "")
                : engine.Error is { } error ? $"{_shell.T("toast.audio.failed")}: {error}"
                : !Shown.IsConfigured ? _shell.T("settings.status.unconfigured") : _shell.T("settings.status.stopped");
        }
        // The state as a row of its own with a light: green runs, red failed, amber waits for a choice.
        var color = engine.IsRunning ? ui.Theme.Good : engine.Error is not null ? ui.Theme.Bad : !Shown.IsConfigured ? ui.Theme.Warn : ui.Theme.TextDim;
        var row = ui.Reserve();
        ui.Draw.Rect(ui.Px(row), ui.Theme.Inset, ui.Theme.Radius * ui.Unit);
        ui.Draw.Rect(ui.Px(new RectF(row.X + ui.Theme.Padding, row.CenterY - 6, 12, 12)), color, 6 * ui.Unit);
        ui.TextIn(new RectF(row.X + ui.Theme.Padding + 22, row.Y, row.W - 2 * ui.Theme.Padding - 22, row.H), _status, color);
    }

    /// <summary>Crackles the engine noticed since it started, and a way to count again.</summary>
    private void DrawHealth(Gui ui)
    {
        var engine = App.Engine;
        if (!engine.IsRunning)
        {
            _glitchesAtWindow = -1;
            _suggested = 0;
            return;
        }
        ref readonly var s = ref engine.Status;
        var glitches = s.LateCallbacks + s.SkippedCycles + s.BackendXruns;

        // Several crackles within ten seconds at a small buffer: offer the next size up.
        if (_glitchesAtWindow < 0 || glitches < _glitchesAtWindow || (_glitchWindow += _shell.Dt) >= GlitchWindowSeconds)
        {
            _glitchWindow = 0;
            _glitchesAtWindow = glitches;
        }
        var frames = Shown.Frames;
        var larger = Array.Find(Buffers, b => b > frames);
        if (_suggested <= frames) _suggested = 0;
        if (glitches - _glitchesAtWindow >= GlitchesToSuggest && larger is > 0 and <= LargestSuggested && _suggested != larger)
        {
            _suggested = larger;
            _suggestLabel = _shell.T("settings.glitches.raise", ("frames", larger)) + "##raise";
        }
        if (_suggested > 0 && ui.Button(_suggestLabel))
        {
            Later(Shown with { Frames = _suggested });
            _suggested = 0;
            _glitchesAtWindow = -1;
        }
        if (glitches != _glitchesOf)
        {
            _glitchesOf = glitches;
            _glitches = glitches == 0 ? _shell.T("settings.glitches.none") : _shell.T("settings.glitches", ("n", glitches));
        }
        ui.BeginRow([0, 120]);
        ui.TextIn(ui.Reserve(), _glitches, glitches == 0 ? ui.Theme.TextDim : ui.Theme.Warn, TextStyle.Small);
        ui.BeginDisabled(glitches == 0);
        if (ui.Button(_shell.T("settings.glitches.reset"))) engine.ResetStats();
        ui.EndDisabled();
        ui.EndRow();
    }

    /// <summary>Rebuilds the device choices when the engine listed devices again or another one was chosen.</summary>
    private void RefreshDevices()
    {
        var devices = App.Engine.Devices;
        var m = Shown;
        if (ReferenceEquals(devices, _devicesSeen) && m.OutputDevice == _outputSeen) return;
        _devicesSeen = devices;
        _outputSeen = m.OutputDevice;
        (_outputIds, _outputNames) = Choices(devices, DeviceDirection.Output, m.OutputDevice);
    }

    private (string[] Ids, string[] Names) Choices(IReadOnlyList<DeviceInfo> devices, DeviceDirection direction, string selected)
        => Pickers.Devices(_shell, Pickers.Audio(devices, direction), selected);
}
