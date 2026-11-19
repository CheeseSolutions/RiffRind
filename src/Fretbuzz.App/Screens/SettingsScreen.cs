using Fretbuzz.Analysis.Detection;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The settings a player needs to get going: audio devices and levels, display, how songs are shown. Everything
/// applies at once, except what restarts the audio (devices, buffer), which waits until the choice has stood for a
/// moment, so stepping through a list doesn't restart the engine at every step.
/// </summary>
internal sealed class SettingsScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly int[] Buffers = [32, 64, 128, 256, 512];
    private static readonly string[] BufferNames = [.. Buffers.Select(b => b.ToString())];
    private static readonly float[] Scales = [0.75f, 1, 1.25f, 1.5f, 1.75f, 2];
    private static readonly string[] ScaleNames = [.. Scales.Select(s => $"{s * 100:0} %")];
    private static readonly string[] ViewNames = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    private static readonly string[] StrictnessNames = ["Lenient", "Normal", "Strict"];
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

    public SettingsScreen(ShellContext shell)
    {
        _shell = shell;
        var engine = shell.App.Engine.Engine;
        _backends = [.. Enum.GetValues<BackendKind>().Where(engine.IsBackendAvailable)];
        _backendNames = [.. _backends.Select(DebugOverlay.BackendLabel)];
    }

    private AppHost App => _shell.App;
    /// <summary>The machine settings as this screen shows them: with the audio changes that are still waiting.</summary>
    private MachineSettings M => _draft ?? App.Settings.Machine;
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
    private void Now(MachineSettings next)
    {
        App.Settings.Set(next);
        if (_draft is not { } d) return;
        _draft = next with
        {
            Backend = d.Backend, OutputDevice = d.OutputDevice, Frames = d.Frames,
            Inputs = [.. next.Inputs.Select((x, i) => i < d.Inputs.Count ? x with { Device = d.Inputs[i].Device, Channel = d.Inputs[i].Channel } : x)],
        };
    }

    private MachineSettings Stored => App.Settings.Machine;

    private void Flush()
    {
        if (_draft is null) return;
        App.Settings.Set(_draft);
        _draft = null;
    }

    public void Leave() => Flush();

    public void Draw(Ui.Ui ui, bool active)
    {
        if (_draft is not null && (_settle -= _shell.Dt) <= 0) Flush();
        RefreshDevices();
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_shell.T("settings.title"), TextStyle.Title);
        ui.BeginScroll("settings", ui.Remaining);
        DrawAudio(ui);
        DrawDisplay(ui);
        DrawPlaying(ui);
        ui.Space(8);
        ui.Label(_shell.T("settings.more"), TextStyle.Small, dim: true);
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void DrawAudio(Ui.Ui ui)
    {
        var engine = App.Engine;
        var m = M;
        var input = m.Inputs[Player];
        ui.Label(_shell.T("settings.audio"), TextStyle.Heading);
        DrawStatus(ui);

        ui.FocusByDefault();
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

        // The level as the engine sees it, -60 to 0 dBFS.
        ref readonly var status = ref engine.Status;
        _peak = Math.Max(Player < status.InputCount ? status.Inputs[Player].Peak : 0, _peak * 0.92f);
        var level = _peak <= 1e-6f ? 0 : Math.Clamp((20 * MathF.Log10(_peak) + 60) / 60, 0, 1);
        ui.Meter(_shell.T("settings.level"), level, warn: 0.8f, bad: 0.97f);
        var gain = input.GainDb;
        if (ui.Slider(_shell.T("settings.gain"), ref gain, -24, 36, 0.5f, "0.0", " dB")) Now(Stored.WithInput(Player, Stored.Inputs[Player] with { GainDb = gain }));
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
    }

    private void DrawStatus(Ui.Ui ui)
    {
        var engine = App.Engine;
        ref readonly var s = ref engine.Status;
        var latency = s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0 && s.SampleRate > 0
            ? (int)MathF.Round((s.CaptureLatencyFrames + s.PlaybackLatencyFrames) * 10000f / (float)s.SampleRate) : -1;
        var now = (engine.IsRunning, M.IsConfigured, (int)s.SampleRate, s.Frames, latency, engine.Error);
        if (now != _statusOf)
        {
            _statusOf = now;
            _status = engine.IsRunning
                ? $"{_shell.T("settings.status.running")} · {s.SampleRate / 1000:0.#} kHz · {s.Frames} frames" + (latency >= 0 ? $" · {latency / 10.0:0.0} ms {_shell.T("settings.status.roundtrip")}" : "")
                : engine.Error is { } error ? $"{_shell.T("toast.audio.failed")}: {error}"
                : !M.IsConfigured ? _shell.T("settings.status.unconfigured") : _shell.T("settings.status.stopped");
        }
        var color = engine.IsRunning ? ui.Theme.Good : engine.Error is not null ? ui.Theme.Bad : !M.IsConfigured ? ui.Theme.Warn : ui.Theme.TextDim;
        ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.6f), _status, color, TextStyle.Small);
    }

    private void DrawDisplay(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.display"), TextStyle.Heading);
        var m = M;
        var scale = 0;
        for (var i = 1; i < Scales.Length; i++) if (Math.Abs(Scales[i] - m.UiScale) < Math.Abs(Scales[scale] - m.UiScale)) scale = i;
        if (ui.Choice(_shell.T("settings.scale"), ref scale, ScaleNames)) Now(Stored with { UiScale = Scales[scale] });
        var fullscreen = m.Fullscreen;
        if (ui.Toggle(_shell.T("settings.fullscreen"), ref fullscreen)) Now(Stored with { Fullscreen = fullscreen });
        var guitar = P.GuitarNavigation;
        if (ui.Toggle(_shell.T("settings.guitarnav"), ref guitar)) App.Settings.Set(P with { GuitarNavigation = guitar });
        var colorBlind = P.ColorBlindStrings;
        if (ui.Toggle(_shell.T("settings.colorblind"), ref colorBlind)) App.Settings.Set(P with { ColorBlindStrings = colorBlind });
    }

    private void DrawPlaying(Ui.Ui ui)
    {
        ui.Space(8);
        ui.Label(_shell.T("settings.playing"), TextStyle.Heading);
        var view = P.View;
        void Set(ViewSettings next) => App.Settings.Set(P with { View = next });
        var mode = (int)view.Mode;
        if (ui.Choice(_shell.T("settings.view"), ref mode, ViewNames)) Set(view with { Mode = (ViewMode)mode });
        var speed = view.NoteSpeed;
        if (ui.Slider(_shell.T("settings.notespeed"), ref speed, 4, 20, 0.5f, "0.0")) Set(view with { NoteSpeed = speed });
        var tabSpeed = view.TabSpeed;
        if (ui.Slider(_shell.T("settings.tabspeed"), ref tabSpeed, 80, 600, 10, "0")) Set(view with { TabSpeed = tabSpeed });
        var left = view.LeftHanded;
        if (ui.Toggle(_shell.T("settings.lefthanded"), ref left)) Set(view with { LeftHanded = left });
        var lowTop = view.LowStringOnTop;
        if (ui.Toggle(_shell.T("settings.lowtop"), ref lowTop)) Set(view with { LowStringOnTop = lowTop });
        var numbers = view.ShowFretNumbersOnNotes;
        if (ui.Toggle(_shell.T("settings.fretnumbers"), ref numbers)) Set(view with { ShowFretNumbersOnNotes = numbers });
        var detection = P.Detection;
        if (ui.Toggle(_shell.T("settings.detection"), ref detection)) App.Settings.Set(P with { Detection = detection });
        ui.BeginDisabled(!detection);
        var strictness = (int)P.Strictness;
        if (ui.Choice(_shell.T("settings.strictness"), ref strictness, StrictnessNames)) App.Settings.Set(P with { Strictness = (Strictness)strictness });
        ui.EndDisabled();
    }

    /// <summary>Rebuilds the device choices when the engine listed devices again or another one was chosen.</summary>
    private void RefreshDevices()
    {
        var devices = App.Engine.Devices;
        var m = M;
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
