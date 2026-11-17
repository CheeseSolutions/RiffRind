using System.Numerics;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Plugins.Native;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// M1's dev UI: device/buffer selection, gain, meters and engine health. Runs on the UI thread and
/// talks to the engine only through <see cref="IEngine"/>.
/// </summary>
internal sealed class PassThroughUi : IDisposable
{
    private static readonly int[] BufferSizes = [32, 64, 128, 256, 512];
    private const double DeviceRefreshSeconds = 2;
    private const double GlitchWindowSeconds = 10;

    private readonly IEngine _engine;
    private readonly string _settingsPath;
    private readonly string? _engineNote;
    private Settings _settings;
    private bool _settingsDirty;
    private double _saveAt;

    private IReadOnlyList<DeviceInfo> _devices = [];
    private double _devicesAt = double.NegativeInfinity;
    private bool _running;
    private string? _error;
    private EngineStatus _status;

    // Meter ballistics (UI side): peak hold with decay, clip indicator hold.
    private readonly float[] _inPeakDisplay = new float[EngineAbi.MaxInputs];
    private readonly double[] _clipUntil = new double[EngineAbi.MaxInputs];
    private readonly long[] _lastClips = new long[EngineAbi.MaxInputs];
    private float _outPeakDisplay;
    private readonly Queue<(double Time, long Glitches)> _glitchHistory = new();
    private readonly TunerPanel _tuner;
    private readonly PedalboardPanel _pedalboard;
    private readonly RecordBar _record;
    private readonly Fretbuzz.Plugins.PluginLibrary _pluginLibrary;
    private readonly Fretbuzz.Plugins.PluginHost _plugins;
    private readonly NativePluginCatalog _nativeCatalog;
    private readonly SongsPanel _songs;
    private readonly SongSession _session;
    private PlayPanel? _play;
    private CalibrationPanel? _calibration;
    private Fretbuzz.Render.Font? _font;
    private volatile bool _rescanDone;
    private double _lastFrame = Now;

    private string? _selectTab;

    public PassThroughUi(IEngine engine, string settingsPath, string? engineNote, string? startTab = null)
    {
        _selectTab = startTab;
        _engine = engine;
        _settingsPath = settingsPath;
        _engineNote = engineNote;
        _settings = Settings.Load(settingsPath);
        _tuner = new TunerPanel(engine, () => _settings, next => Change(next, restart: false));
        _pluginLibrary = new Fretbuzz.Plugins.PluginLibrary(Fretbuzz.Plugins.PluginLibrary.DefaultFolder);
        _plugins = new Fretbuzz.Plugins.PluginHost(engine, _pluginLibrary);
        _nativeCatalog = new NativePluginCatalog(Path.Combine(Settings.ConfigDirectory, "native-plugins.json"));
        _nativeCatalog.Rescan(); // new and changed files only; the cache makes this quick
        _pedalboard = new PedalboardPanel(engine, () => _settings, next => Change(next, restart: false), () => _status, _plugins, _nativeCatalog);
        _nativeCatalog.Scanned += () => _rescanDone = true;
        _record = new RecordBar(engine, () => _settings, next => Change(next, restart: false));
        _session = new SongSession(engine, () => _status, () => _settings);
        _songs = new SongsPanel(_session, () => _settings, next => Change(next, restart: false), () => _selectTab = "play");
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    /// <param name="gl">The window's GL context (the Play tab draws with it).</param>
    /// <param name="seek">--seek: where the Play tab starts (seconds).</param>
    public void Initialize(Silk.NET.OpenGL.GL gl, Fretbuzz.Render.KeyTimes keys, double? seek = null)
    {
        _calibration = new CalibrationPanel(_engine, _session, keys, () => _status, () => _settings, next => Change(next, restart: false));
        _font = new Fretbuzz.Render.Font(gl);
        _play = new PlayPanel(gl, _font, _session, _songs, new PlayDetection(_engine, _session, () => _status, () => _settings), () => _settings, next => Change(next, restart: false), seek);
        var style = ImGui.GetStyle();
        style.WindowRounding = 0;
        style.FrameRounding = 3;
        ApplyParams();
        _pedalboard.ApplyAll();
        RefreshDevices();
        if (_settings.AutoStart && _settings.IsConfigured) Start();
    }

    private void ApplyParams()
    {
        for (var k = 0; k < _settings.Inputs.Count; k++) _engine.SetParam(ParamId.InputGainDb, k, _settings.Inputs[k].GainDb);
        _engine.SetParam(ParamId.OutputVolumeDb, 0, _settings.OutputVolumeDb);
        _engine.SetParam(ParamId.Mute, 0, _settings.Mute ? 1 : 0);
    }

    private void RefreshDevices()
    {
        _devices = _engine.ListDevices(_settings.Backend);
        _devicesAt = Now;
    }

    private void Start()
    {
        _record.StopTake("the audio settings changed");
        _error = _engine.Start(_settings.ToEngineConfig());
        _running = _error is null;
        _glitchHistory.Clear();
    }

    private void Stop()
    {
        _record.StopTake(null);
        _engine.Stop();
        _running = false;
    }

    /// <summary>Records a settings change: saved shortly after, and the engine restarts if it was running.</summary>
    private void Change(Settings next, bool restart)
    {
        if (next == _settings) return;
        var inputsChanged = next.Inputs.Count != _settings.Inputs.Count;
        _settings = next;
        if (inputsChanged) _pedalboard.ApplyAll(); // a new input starts with its own (empty) chain
        _settingsDirty = true;
        _saveAt = Now + 0.5;
        if (restart && _running) Start();
    }

    /// <summary>The per-frame work that doesn't draw (also runs while the window is minimized).</summary>
    public void Idle()
    {
        if (Now - _devicesAt > DeviceRefreshSeconds) RefreshDevices();
        _status = _engine.GetStatus();
        _plugins.Update(_status.SampleRate); // hot reload, rate changes
        _pedalboard.Native.Update(_status.SampleRate); // native plugins' main-thread work, state saving
        if (_rescanDone)
        {
            _rescanDone = false;
            _pedalboard.ApplyAll(); // blocks waiting for a plugin the scan just found
        }
        if (_settingsDirty && Now >= _saveAt) SaveSettings();
    }

    public void Draw(Vector2 size)
    {
        Idle();
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(size);
        ImGui.Begin("Fretbuzz", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        var now = Now;
        var dt = now - _lastFrame;
        _lastFrame = now;
        var tunerVisible = false;
        var playVisible = false;
        _record.Draw(_status);
        if (ImGui.BeginTabBar("tabs"))
        {
            ImGuiTabItemFlags Select(string name) => string.Equals(_selectTab, name, StringComparison.OrdinalIgnoreCase) ? ImGuiTabItemFlags.SetSelected : 0;
            if (BeginTab("Audio", Select("audio")))
            {
                DrawAudioSection();
                DrawInputsSection();
                DrawOutputSection();
                DrawHealthSection();
                ImGui.EndTabItem();
            }
            if (BeginTab("Pedalboard", Select("pedalboard")))
            {
                _pedalboard.Draw();
                ImGui.EndTabItem();
            }
            if (BeginTab("Songs", Select("songs")))
            {
                _songs.Draw();
                ImGui.EndTabItem();
            }
            if (BeginTab("Play", Select("play")))
            {
                playVisible = true;
                _play?.Draw();
                ImGui.EndTabItem();
            }
            if (BeginTab("Calibration", Select("calibration")))
            {
                _calibration?.Draw();
                ImGui.EndTabItem();
            }
            if (BeginTab("Tuner", Select("tuner")))
            {
                tunerVisible = true;
                _tuner.Draw(_running && _status.State == (int)EngineState.Running, dt);
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
            _selectTab = null;
        }
        _tuner.SetVisible(tunerVisible, _status.SampleRate);
        if (!playVisible) _play?.Hide();

        ImGui.End();
    }

    /// <summary>BeginTabItem with flags but without a close button (ImGui.NET only offers that overload with p_open).</summary>
    private static unsafe bool BeginTab(string label, ImGuiTabItemFlags flags)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(label + "\0");
        fixed (byte* p = bytes) return ImGuiNative.igBeginTabItem(p, null, flags) != 0;
    }

    private void DrawAudioSection()
    {
        ImGui.SeparatorText("Audio");
        ImGui.TextDisabled($"Engine: {_engine.Mode}{(_engineNote is null ? " (isolated runtime)" : $" - {_engineNote}")}");

        var backend = _settings.Backend;
        if (ImGui.BeginCombo("Backend", BackendLabel(backend)))
        {
            foreach (var kind in Enum.GetValues<BackendKind>())
            {
                var available = _engine.IsBackendAvailable(kind);
                if (!available && !IsRelevantOnThisOs(kind)) continue;
                if (ImGui.Selectable(BackendLabel(kind) + (available ? "" : " (not available)"), kind == backend, available ? 0 : ImGuiSelectableFlags.Disabled))
                {
                    Change(_settings with { Backend = kind, Inputs = [new InputSettings()], OutputDevice = "" }, restart: false);
                    Stop();
                    RefreshDevices();
                }
            }
            ImGui.EndCombo();
        }

        DeviceCombo("Output", DeviceDirection.Output, _settings.OutputDevice, id => _settings with { OutputDevice = id });

        if (backend == BackendKind.Wasapi)
        {
            var shared = _settings.AllowSharedMode;
            if (ImGui.Checkbox("Allow shared mode", ref shared)) Change(_settings with { AllowSharedMode = shared }, restart: true);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Exclusive mode gives the lowest latency. Shared mode is a fallback for devices that refuse it\n(in use by another app, or exclusive control disabled); it adds about 10-20 ms.");
        }

        if (ImGui.BeginCombo("Buffer", BufferLabel(_settings.Frames)))
        {
            foreach (var frames in BufferSizes)
                if (ImGui.Selectable(BufferLabel(frames), frames == _settings.Frames)) Change(_settings with { Frames = frames }, restart: true);
            ImGui.EndCombo();
        }

        if (_running)
        {
            if (ImGui.Button("Stop")) Stop();
        }
        else if (ImGui.Button("Start")) Start();
        ImGui.SameLine();
        if (ImGui.Button("Refresh devices")) RefreshDevices();
        ImGui.SameLine();
        var autoStart = _settings.AutoStart;
        if (ImGui.Checkbox("Start on launch", ref autoStart)) Change(_settings with { AutoStart = autoStart }, restart: false);

        if (_error is not null) ImGui.TextColored(new Vector4(1, 0.4f, 0.4f, 1), _error);
        if (_running && _status.State == (int)EngineState.Running && _status.OutputConnected == 0)
            ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Output device not connected.");
    }

    private static bool IsRelevantOnThisOs(BackendKind kind) => kind switch
    {
        BackendKind.PipeWire or BackendKind.Jack => OperatingSystem.IsLinux(),
        BackendKind.Wasapi or BackendKind.Asio => OperatingSystem.IsWindows(),
        BackendKind.CoreAudio => OperatingSystem.IsMacOS(),
        _ => false,
    };

    private void DeviceCombo(string label, DeviceDirection direction, string selected, Func<string, Settings> change)
    {
        var current = Find(selected, direction);
        var preview = current?.Description ?? (selected.Length > 0 ? $"{selected} (missing)" : "Select...");
        if (!ImGui.BeginCombo(label, preview)) return;
        foreach (var device in _devices)
        {
            if (device.Direction != (int)direction) continue;
            var id = device.Id;
            ImGui.PushID(id);
            if (ImGui.Selectable(device.Description, id == selected)) Change(change(id), restart: true);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{id}\nChannels: {device.Channels}");
            ImGui.PopID();
        }
        ImGui.EndCombo();
    }

    private DeviceInfo? Find(string id, DeviceDirection direction)
    {
        foreach (var d in _devices)
            if (d.Id == id && d.Direction == (int)direction) return d;
        return null;
    }

    /// <summary>One row per input (player): device, channel, gain, meter. All inputs are mixed for now.</summary>
    private void DrawInputsSection()
    {
        ImGui.SeparatorText("Inputs");
        var running = _running && _status.State == (int)EngineState.Running;
        for (var k = 0; k < _settings.Inputs.Count; k++)
        {
            var index = k;
            var input = _settings.Inputs[k];
            ImGui.PushID(k);
            ImGui.Text($"Input {k + 1}");
            if (_settings.Inputs.Count > 1)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove"))
                {
                    var inputs = _settings.Inputs.Where((_, i) => i != index).ToList();
                    Change(_settings with { Inputs = inputs, TunerInput = Math.Min(_settings.TunerInput, inputs.Count - 1) }, restart: true);
                    ApplyParams();
                    ImGui.PopID();
                    break;
                }
            }
            DeviceCombo("Device", DeviceDirection.Input, input.Device, id => _settings.WithInput(index, input with { Device = id, Channel = 0 }));

            var channels = Find(input.Device, DeviceDirection.Input)?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (channels.Length > 1)
            {
                var label = input.Channel < channels.Length ? channels[input.Channel] : "?";
                if (ImGui.BeginCombo("Channel", label))
                {
                    for (var c = 0; c < channels.Length; c++)
                        if (ImGui.Selectable(channels[c], c == input.Channel)) Change(_settings.WithInput(index, input with { Channel = c }), restart: true);
                    ImGui.EndCombo();
                }
            }

            var gain = input.GainDb;
            if (ImGui.SliderFloat("Gain", ref gain, -24f, 36f, "%.1f dB"))
            {
                _engine.SetParam(ParamId.InputGainDb, k, gain);
                Change(_settings.WithInput(k, input with { GainDb = gain }), restart: false);
            }

            ref readonly var st = ref _status.Inputs[k];
            if (st.Clips > _lastClips[k]) _clipUntil[k] = Now + 2;
            _lastClips[k] = st.Clips;
            _inPeakDisplay[k] = Math.Max(st.Peak, _inPeakDisplay[k] * 0.92f);
            Meter("Level", _inPeakDisplay[k], st.Rms, Now < _clipUntil[k]);
            if (running && st.Connected == 0)
                ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Not connected (unplugged?). It will be reconnected when it comes back.");
            ImGui.PopID();
            ImGui.Spacing();
        }
        if (_settings.Inputs.Count < EngineAbi.MaxInputs && ImGui.Button("Add input"))
            Change(_settings with { Inputs = [.. _settings.Inputs, new InputSettings()] }, restart: false);
    }

    private void DrawOutputSection()
    {
        ImGui.SeparatorText("Output");
        var volume = _settings.OutputVolumeDb;
        if (ImGui.SliderFloat("Volume", ref volume, -60f, 12f, "%.1f dB"))
        {
            _engine.SetParam(ParamId.OutputVolumeDb, 0, volume);
            Change(_settings with { OutputVolumeDb = volume }, restart: false);
        }
        var mute = _settings.Mute;
        if (ImGui.Checkbox("Mute", ref mute))
        {
            _engine.SetParam(ParamId.Mute, 0, mute ? 1 : 0);
            Change(_settings with { Mute = mute }, restart: false);
        }
        _outPeakDisplay = Math.Max(_status.OutputPeak, _outPeakDisplay * 0.92f);
        Meter("Level", _outPeakDisplay, _status.OutputRms, clip: false);
    }

    private static float ToDb(float linear) => linear <= 1e-6f ? -120f : 20f * MathF.Log10(linear);

    /// <summary>Horizontal meter from -60 to 0 dBFS: RMS bar, peak tick, red box when clipping.</summary>
    private static void Meter(string label, float peak, float rms, bool clip)
    {
        const float minDb = -60f;
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X - 190;
        var height = 18f;
        float X(float db) => pos.X + width * Math.Clamp((db - minDb) / -minDb, 0f, 1f);

        draw.AddRectFilled(pos, pos + new Vector2(width, height), ImGui.GetColorU32(new Vector4(0.15f, 0.15f, 0.17f, 1)));
        var rmsDb = ToDb(rms);
        var color = rmsDb > -6 ? new Vector4(0.9f, 0.3f, 0.2f, 1) : rmsDb > -18 ? new Vector4(0.9f, 0.8f, 0.2f, 1) : new Vector4(0.3f, 0.8f, 0.4f, 1);
        draw.AddRectFilled(pos, new Vector2(X(rmsDb), pos.Y + height), ImGui.GetColorU32(color));
        var peakX = X(ToDb(peak));
        draw.AddLine(new Vector2(peakX, pos.Y), new Vector2(peakX, pos.Y + height), ImGui.GetColorU32(new Vector4(1, 1, 1, 0.9f)), 2);
        for (var db = -48; db <= 0; db += 12)
            draw.AddLine(new Vector2(X(db), pos.Y + height - 4), new Vector2(X(db), pos.Y + height), ImGui.GetColorU32(new Vector4(1, 1, 1, 0.3f)));

        ImGui.Dummy(new Vector2(width, height));
        ImGui.SameLine();
        var peakText = peak <= 1e-6f ? "  -inf" : $"{ToDb(peak),6:F1}";
        ImGui.Text($"{label} {peakText} dBFS");
        if (clip)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(1, 0.2f, 0.2f, 1), "CLIP");
        }
    }

    private void DrawHealthSection()
    {
        ImGui.SeparatorText("Engine");
        var s = _status;
        if (s.State != (int)EngineState.Running)
        {
            ImGui.TextDisabled(s.State == (int)EngineState.Error ? "Error" : "Stopped");
            return;
        }

        var rate = s.SampleRate > 0 ? s.SampleRate : 48000;
        double Ms(double frames) => frames * 1000.0 / rate;
        ImGui.Text($"Buffer: {s.Frames} frames @ {rate} Hz = {Ms(s.Frames):F2} ms per cycle");
        if (s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0)
        {
            var total = s.CaptureLatencyFrames + s.PlaybackLatencyFrames;
            ImGui.Text($"Software round trip: {Ms(total):F2} ms  (capture {Ms(s.CaptureLatencyFrames):F2} + playback {Ms(s.PlaybackLatencyFrames):F2})");
            ImGui.TextDisabled("Converters, USB and the output device add to this (~3 ms on the reference machine, see S6).");
        }
        else ImGui.TextDisabled("Software round trip: waiting for the backend to report latency...");

        var periodUs = s.Frames * 1e6 / rate;
        ImGui.Text($"Callback: p99 {s.CallbackP99Us} µs, max {s.CallbackMaxUs} µs   Worst finish: {s.EndOffsetMaxUs} µs into a {periodUs:F0} µs cycle");

        var glitches = s.LateCallbacks + s.SkippedCycles + s.BackendXruns;
        var warn = new Vector4(1, 0.7f, 0.2f, 1);
        var ok = new Vector4(0.6f, 0.9f, 0.6f, 1);
        ImGui.TextColored(glitches == 0 ? ok : warn,
            $"Glitches: {glitches}  (late callbacks {s.LateCallbacks}, skipped cycles {s.SkippedCycles}, backend xruns {s.BackendXruns})");
        ImGui.SameLine();
        if (ImGui.SmallButton("Reset")) _engine.ResetStats();
        ImGui.TextDisabled($"Cycles {s.Cycles:N0}   input clips {Enumerable.Range(0, s.InputCount).Sum(k => s.Inputs[k].Clips)}   engine GCs {s.EngineGcCount}   bytes allocated in callback {s.BytesAllocatedInCallback}");

        // Repeated glitches at a small buffer: suggest the next size up (S1: the device can glitch under load at 64).
        var now = Now;
        _glitchHistory.Enqueue((now, glitches));
        while (_glitchHistory.Count > 0 && now - _glitchHistory.Peek().Time > GlitchWindowSeconds) _glitchHistory.Dequeue();
        var recent = glitches - _glitchHistory.Peek().Glitches;
        var larger = BufferSizes.FirstOrDefault(f => f > _settings.Frames);
        if (recent >= 3 && larger > 0 && larger <= 256)
        {
            ImGui.TextColored(warn, $"{recent} glitches in the last {GlitchWindowSeconds:F0} s.");
            ImGui.SameLine();
            if (ImGui.Button($"Switch to {larger} frames")) Change(_settings with { Frames = larger }, restart: true);
        }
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

    private static string BufferLabel(int frames) => $"{frames} frames ({frames * 1000.0 / 48000:F2} ms @ 48 kHz)";

    private void SaveSettings()
    {
        try
        {
            _settings.Save(_settingsPath);
            _settingsDirty = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _error = $"Could not save settings: {e.Message}";
            _saveAt = Now + 10;
        }
    }

    /// <summary>Frees the GL objects; call while the window's context still exists (Dispose runs after it's gone).</summary>
    public void ReleaseGraphics()
    {
        _play?.Dispose();
        _play = null;
        _font?.Dispose();
        _font = null;
    }

    public void Dispose()
    {
        ReleaseGraphics();
        _calibration?.Dispose();
        _session.Dispose();
        _record.Dispose();
        _tuner.Dispose();
        _pedalboard.Native.FlushStates();
        if (_settingsDirty) SaveSettings();
        _engine.Stop();
        _pedalboard.Native.Dispose();
        _plugins.Dispose();
        _pluginLibrary.Dispose();
        _engine.Dispose();
    }
}
