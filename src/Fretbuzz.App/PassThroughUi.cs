using System.Numerics;
using Fretbuzz.Audio;
using Fretbuzz.Engine;
using ImGuiNET;
using Silk.NET.Maths;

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
    private float _inPeakDisplay, _outPeakDisplay;
    private double _clipUntil;
    private long _lastClips;
    private readonly Queue<(double Time, long Glitches)> _glitchHistory = new();
    private readonly TunerPanel _tuner;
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
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    public void Initialize()
    {
        var style = ImGui.GetStyle();
        style.WindowRounding = 0;
        style.FrameRounding = 3;
        ApplyParams();
        RefreshDevices();
        if (_settings.AutoStart && _settings.InputDevice.Length > 0 && _settings.OutputDevice.Length > 0) Start();
    }

    private void ApplyParams()
    {
        _engine.SetParam(ParamId.InputGainDb, _settings.InputGainDb);
        _engine.SetParam(ParamId.OutputVolumeDb, _settings.OutputVolumeDb);
        _engine.SetParam(ParamId.Mute, _settings.Mute ? 1 : 0);
    }

    private void RefreshDevices()
    {
        _devices = _engine.ListDevices(_settings.Backend);
        _devicesAt = Now;
    }

    private void Start()
    {
        _error = _engine.Start(_settings.ToEngineConfig());
        _running = _error is null;
        _glitchHistory.Clear();
    }

    private void Stop()
    {
        _engine.Stop();
        _running = false;
    }

    /// <summary>Records a settings change: saved shortly after, and the engine restarts if it was running.</summary>
    private void Change(Settings next, bool restart)
    {
        if (next == _settings) return;
        _settings = next;
        _settingsDirty = true;
        _saveAt = Now + 0.5;
        if (restart && _running) Start();
    }

    public void Draw(Vector2D<int> size)
    {
        if (Now - _devicesAt > DeviceRefreshSeconds) RefreshDevices();
        _status = _engine.GetStatus();
        if (_settingsDirty && Now >= _saveAt) SaveSettings();

        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(new Vector2(size.X, size.Y));
        ImGui.Begin("Fretbuzz", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        var now = Now;
        var dt = now - _lastFrame;
        _lastFrame = now;
        var tunerVisible = false;
        if (ImGui.BeginTabBar("tabs"))
        {
            ImGuiTabItemFlags Select(string name) => string.Equals(_selectTab, name, StringComparison.OrdinalIgnoreCase) ? ImGuiTabItemFlags.SetSelected : 0;
            if (BeginTab("Audio", Select("audio")))
            {
                DrawAudioSection();
                ImGui.Separator();
                DrawLevelsSection();
                ImGui.Separator();
                DrawHealthSection();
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
                if (ImGui.Selectable(BackendLabel(kind) + (available ? "" : " (not available)"), kind == backend, available ? 0 : ImGuiSelectableFlags.Disabled))
                {
                    Change(_settings with { Backend = kind, InputDevice = "", OutputDevice = "", InputChannel = 0 }, restart: false);
                    Stop();
                    RefreshDevices();
                }
            }
            ImGui.EndCombo();
        }

        DeviceCombo("Input", DeviceDirection.Input, _settings.InputDevice, id => _settings with { InputDevice = id, InputChannel = 0 });

        var input = Find(_settings.InputDevice, DeviceDirection.Input);
        var channels = input?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (channels.Length > 1)
        {
            var label = _settings.InputChannel < channels.Length ? channels[_settings.InputChannel] : "?";
            if (ImGui.BeginCombo("Input channel", label))
            {
                for (var i = 0; i < channels.Length; i++)
                    if (ImGui.Selectable(channels[i], i == _settings.InputChannel)) Change(_settings with { InputChannel = i }, restart: true);
                ImGui.EndCombo();
            }
        }

        DeviceCombo("Output", DeviceDirection.Output, _settings.OutputDevice, id => _settings with { OutputDevice = id });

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
        if (_running && _status.State == (int)EngineState.Running)
        {
            if (_status.InputConnected == 0) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Input device not connected (unplugged?). It will be reconnected when it comes back.");
            if (_status.OutputConnected == 0) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Output device not connected.");
        }
    }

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

    private void DrawLevelsSection()
    {
        ImGui.SeparatorText("Levels");
        var gain = _settings.InputGainDb;
        if (ImGui.SliderFloat("Input gain", ref gain, -24f, 36f, "%.1f dB"))
        {
            _engine.SetParam(ParamId.InputGainDb, gain);
            Change(_settings with { InputGainDb = gain }, restart: false);
        }
        var volume = _settings.OutputVolumeDb;
        if (ImGui.SliderFloat("Output volume", ref volume, -60f, 12f, "%.1f dB"))
        {
            _engine.SetParam(ParamId.OutputVolumeDb, volume);
            Change(_settings with { OutputVolumeDb = volume }, restart: false);
        }
        var mute = _settings.Mute;
        if (ImGui.Checkbox("Mute output", ref mute))
        {
            _engine.SetParam(ParamId.Mute, mute ? 1 : 0);
            Change(_settings with { Mute = mute }, restart: false);
        }

        if (_status.InputClips != _lastClips)
        {
            if (_status.InputClips > _lastClips) _clipUntil = Now + 2;
            _lastClips = _status.InputClips;
        }
        _inPeakDisplay = Math.Max(_status.InputPeak, _inPeakDisplay * 0.92f);
        _outPeakDisplay = Math.Max(_status.OutputPeak, _outPeakDisplay * 0.92f);
        Meter("Input", _inPeakDisplay, _status.InputRms, Now < _clipUntil);
        Meter("Output", _outPeakDisplay, _status.OutputRms, clip: false);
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
        ImGui.TextDisabled($"Cycles {s.Cycles:N0}   input clips {s.InputClips}   engine GCs {s.EngineGcCount}   bytes allocated in callback {s.BytesAllocatedInCallback}");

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

    public void Dispose()
    {
        _tuner.Dispose();
        if (_settingsDirty) SaveSettings();
        _engine.Stop();
        _engine.Dispose();
    }
}
