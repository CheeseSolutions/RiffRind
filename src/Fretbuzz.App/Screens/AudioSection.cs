using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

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
    private string _outputSeen = "\0", _inputSeen = "\0";
    private string[] _outputIds = [], _outputNames = [], _inputIds = [], _inputNames = [], _channels = [];

    private string _status = "";
    private (bool Running, bool Configured, int Rate, int Frames, int Latency, string? Error) _statusOf = (false, false, -1, 0, 0, null);
    private float _peak;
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
        var engine = shell.App.Engine.Engine;
        _backends = [.. Enum.GetValues<BackendKind>().Where(engine.IsBackendAvailable)];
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
    private PlayerProfile P => App.Settings.Player;
    private int Player => App.Settings.ActivePlayer;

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
        _draft = next with
        {
            Backend = d.Backend, OutputDevice = d.OutputDevice, Frames = d.Frames, AllowSharedMode = d.AllowSharedMode,
            Inputs = [.. next.Inputs.Select((x, i) => i < d.Inputs.Count ? x with { Device = d.Inputs[i].Device, Channel = d.Inputs[i].Channel } : x)],
        };
    }

    private MachineSettings Stored => App.Settings.Machine;

    /// <summary>Applies what is waiting now (the screen is being left).</summary>
    public void Flush()
    {
        if (_draft is null) return;
        App.Settings.Set(_draft);
        _draft = null;
    }

    /// <summary>
    /// Draws the rows into the current column: the state, on/off, devices, buffer, input level and gain, and with
    /// <paramref name="levels"/> the volumes and mute. Call every frame the section shows.
    /// </summary>
    public void Draw(Ui.Ui ui, bool levels = true)
    {
        if (_draft is not null && (_settle -= _shell.Dt) <= 0) Flush();
        RefreshDevices();
        var engine = App.Engine;
        var m = Shown;
        var input = m.Inputs[Player];
        DrawStatus(ui);

        var on = engine.Started;
        ui.BeginDisabled(!m.IsConfigured && !on);
        if (ui.Toggle(_shell.T("settings.audio.on"), ref on))
        {
            Flush();
            if (on) engine.Start(); else engine.Stop();
            Now(Stored with { AutoStart = on });
        }
        ui.EndDisabled();

        if (_backends.Length > 1)
        {
            var backend = Array.IndexOf(_backends, m.Backend);
            if (ui.Choice(_shell.T("settings.backend"), ref backend, _backendNames))
                Later(m with { Backend = _backends[backend], Inputs = [.. m.Inputs.Select(i => i with { Device = "", Channel = 0 })], OutputDevice = "" });
        }
        var output = Math.Max(0, Array.IndexOf(_outputIds, m.OutputDevice));
        if (ui.Choice(_shell.T("settings.output"), ref output, _outputNames)) Later(m with { OutputDevice = _outputIds[output] });
        var device = Math.Max(0, Array.IndexOf(_inputIds, input.Device));
        if (ui.Choice(_shell.T("settings.input"), ref device, _inputNames)) Later(m.WithInput(Player, input with { Device = _inputIds[device], Channel = 0 }));
        if (_channels.Length > 1)
        {
            var channel = Math.Clamp(input.Channel, 0, _channels.Length - 1);
            if (ui.Choice(_shell.T("settings.channel"), ref channel, _channels)) Later(m.WithInput(Player, input with { Channel = channel }));
        }
        var buffer = Array.IndexOf(Buffers, m.Frames);
        if (ui.Choice(_shell.T("settings.buffer"), ref buffer, BufferNames)) Later(m with { Frames = Buffers[buffer] });
        if (m.Backend == BackendKind.Wasapi)
        {
            var shared = m.AllowSharedMode;
            if (ui.Toggle(_shell.T("settings.shared"), ref shared)) Later(m with { AllowSharedMode = shared });
        }
        if (ui.Button(_shell.T("settings.devices.refresh"))) engine.RefreshDevices();
        DrawHealth(ui);

        // The level as the engine sees it, -60 to 0 dBFS.
        ref readonly var status = ref engine.Status;
        _peak = Math.Max(Player < status.InputCount ? status.Inputs[Player].Peak : 0, _peak * 0.92f);
        var level = _peak <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_peak) + 60) / 60, 0, 1);
        ui.Meter(_shell.T("settings.level"), level, warn: 0.8f, bad: 0.97f);
        var gain = input.GainDb;
        if (ui.Slider(_shell.T("settings.gain"), ref gain, -24, 36, 0.5f, "0.0", " dB")) Now(Stored.WithInput(Player, Stored.Inputs[Player] with { GainDb = gain }));
        if (!levels) return;
        var volume = m.OutputVolumeDb;
        if (ui.Slider(_shell.T("settings.volume"), ref volume, -60, 12, 0.5f, "0.0", " dB")) Now(Stored with { OutputVolumeDb = volume });
        var songVolume = P.SongVolumeDb;
        if (ui.Slider(_shell.T("settings.songvolume"), ref songVolume, -40, 6, 1, "0", " dB"))
        {
            App.Settings.Set(P with { SongVolumeDb = songVolume });
            App.Session.VolumeDb = songVolume;
        }
        var mute = m.Mute;
        if (ui.Toggle(_shell.T("settings.mute"), ref mute)) Now(Stored with { Mute = mute });
        _outPeak = Math.Max(engine.IsRunning ? status.OutputPeak : 0, _outPeak * 0.92f);
        ui.Meter(_shell.T("settings.outlevel"), _outPeak <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_outPeak) + 60) / 60, 0, 1), warn: 0.8f, bad: 0.97f);
    }

    private void DrawStatus(Ui.Ui ui)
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
                ? $"{_shell.T("settings.status.running")} · {s.SampleRate / 1000:0.#} kHz · {s.Frames} frames" + (latency >= 0 ? $" · {latency / 10.0:0.0} ms {_shell.T("settings.status.roundtrip")}" : "")
                : engine.Error is { } error ? $"{_shell.T("toast.audio.failed")}: {error}"
                : !Shown.IsConfigured ? _shell.T("settings.status.unconfigured") : _shell.T("settings.status.stopped");
        }
        var color = engine.IsRunning ? ui.Theme.Good : engine.Error is not null ? ui.Theme.Bad : !Shown.IsConfigured ? ui.Theme.Warn : ui.Theme.TextDim;
        ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.6f), _status, color, TextStyle.Small);
    }

    /// <summary>Crackles the engine noticed since it started, and a way to count again.</summary>
    private void DrawHealth(Ui.Ui ui)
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
            _suggestLabel = $"{_shell.T("settings.glitches.raise")} {larger}##raise";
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
            _glitches = glitches == 0 ? _shell.T("settings.glitches.none") : $"{glitches} {_shell.T("settings.glitches")}";
        }
        ui.BeginRow([0, 120]);
        ui.TextIn(ui.Reserve(), _glitches, glitches == 0 ? ui.Theme.TextDim : ui.Theme.Warn, TextStyle.Small);
        ui.BeginDisabled(glitches == 0);
        if (ui.Button(_shell.T("settings.glitches.reset"))) engine.Engine.ResetStats();
        ui.EndDisabled();
        ui.EndRow();
    }

    /// <summary>Rebuilds the device choices when the engine listed devices again or another one was chosen.</summary>
    private void RefreshDevices()
    {
        var devices = App.Engine.Devices;
        var m = Shown;
        var input = m.Inputs[Player];
        if (ReferenceEquals(devices, _devicesSeen) && m.OutputDevice == _outputSeen && input.Device == _inputSeen) return;
        _devicesSeen = devices;
        _outputSeen = m.OutputDevice;
        _inputSeen = input.Device;
        (_outputIds, _outputNames) = Choices(devices, DeviceDirection.Output, m.OutputDevice);
        (_inputIds, _inputNames) = Choices(devices, DeviceDirection.Input, input.Device);
        _channels = App.Engine.FindDevice(input.Device, DeviceDirection.Input)?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
    }


    private (string[] Ids, string[] Names) Choices(IReadOnlyList<DeviceInfo> devices, DeviceDirection direction, string selected)
    {
        List<string> ids = [""], names = [_shell.T("settings.notset")];
        foreach (var d in devices)
        {
            if (d.Direction != direction) continue;
            ids.Add(d.Id);
            names.Add(d.Description);
        }
        if (selected.Length > 0 && !ids.Contains(selected))
        {
            ids.Add(selected);
            names.Add($"{selected} {_shell.T("settings.missing")}");
        }
        return ([.. ids], [.. names]);
    }
}
