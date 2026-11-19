using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// The developer UI, shown over the app with F1 (ADR 0012): device/buffer selection, gain, meters and engine health,
/// and the tabs for everything that has no screen of its own yet (pedalboard, tuner, calibration, recording). It
/// draws what <see cref="AppHost"/> runs and owns no application state of its own. UI thread.
/// </summary>
internal sealed class DebugOverlay : IDisposable
{
    private static readonly int[] BufferSizes = [32, 64, 128, 256, 512];
    private const double GlitchWindowSeconds = 10;

    private readonly AppHost _app;

    // Meter ballistics (UI side): peak hold with decay, clip indicator hold.
    private readonly float[] _inPeakDisplay = new float[EngineAbi.MaxInputs];
    private readonly double[] _clipUntil = new double[EngineAbi.MaxInputs];
    private readonly long[] _lastClips = new long[EngineAbi.MaxInputs];
    private float _outPeakDisplay;
    private readonly Queue<(double Time, long Glitches)> _glitchHistory = new();
    private readonly TunerPanel _tuner;
    private readonly PedalboardPanel _pedalboard;
    private readonly RecordBar _record;
    private readonly SongsPanel _songs;
    private PlayPanel? _play;
    private CalibrationPanel? _calibration;
    private double _lastFrame = Now;

    private string? _selectTab;

    public DebugOverlay(AppHost app, string? startTab = null)
    {
        _selectTab = startTab;
        _app = app;
        _tuner = new TunerPanel(app);
        _pedalboard = new PedalboardPanel(app);
        _record = new RecordBar(app);
        _songs = new SongsPanel(app, () => _selectTab = "play");
        app.Engine.Stopping += _ => _glitchHistory.Clear();
    }

    private static double Now => Environment.TickCount64 / 1000.0;
    private MachineSettings M => _app.Settings.Machine;
    private ref readonly EngineStatus Status => ref _app.Engine.Status;
    private IEngine Engine => _app.Engine.Engine;
    private void Set(MachineSettings next) => _app.Settings.Set(next);

    /// <param name="renderer">The window's graphics context (the Play tab draws with it).</param>
    /// <param name="font">The app's font (shared; the caller disposes it).</param>
    /// <param name="seek">--seek: where the Play tab starts (seconds).</param>
    public void Initialize(Fretbuzz.Render.Renderer renderer, Fretbuzz.Render.Font font, Fretbuzz.Render.KeyTimes keys, double? seek = null)
    {
        _calibration = new CalibrationPanel(_app, keys);
        _play = new PlayPanel(renderer, font, _app, _songs, new PlayDetection(Engine, _app.Session, () => _app.Engine.Status, () => _app.Settings.Play), seek);
        var style = ImGui.GetStyle();
        style.WindowRounding = 0;
        style.FrameRounding = 3;
    }

    /// <summary>The overlay was closed: stop what only runs while a tab shows (the tuner's tap and mute, detection).</summary>
    public void Hidden()
    {
        _tuner.SetVisible(false, Status.SampleRate);
        _play?.Hide();
    }

    /// <summary>Draws the overlay over the whole window. The caller has updated the <see cref="AppHost"/> this frame.</summary>
    public void Draw(Vector2 size)
    {
        ref readonly var status = ref Status;
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(size);
        ImGui.Begin("Fretbuzz", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        var now = Now;
        var dt = now - _lastFrame;
        _lastFrame = now;
        var tunerVisible = false;
        var playVisible = false;
        _record.Draw(status);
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
                _tuner.Draw(_app.Engine.IsRunning, dt);
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
            _selectTab = null;
        }
        _tuner.SetVisible(tunerVisible, Status.SampleRate);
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
        ImGui.TextDisabled($"Engine: {Engine.Mode}{(_app.Engine.Note is null ? " (isolated runtime)" : $" - {_app.Engine.Note}")}");

        var backend = M.Backend;
        if (ImGui.BeginCombo("Backend", BackendLabel(backend)))
        {
            foreach (var kind in Enum.GetValues<BackendKind>())
            {
                var available = Engine.IsBackendAvailable(kind);
                if (!available && !IsRelevantOnThisOs(kind)) continue;
                if (ImGui.Selectable(BackendLabel(kind) + (available ? "" : " (not available)"), kind == backend, available ? 0 : ImGuiSelectableFlags.Disabled))
                {
                    Set(M with { Backend = kind, Inputs = [new InputDevice()], OutputDevice = "" }); // the session stops and lists the new devices
                }
            }
            ImGui.EndCombo();
        }

        DeviceCombo("Output", DeviceDirection.Output, M.OutputDevice, id => M with { OutputDevice = id });

        if (backend == BackendKind.Wasapi)
        {
            var shared = M.AllowSharedMode;
            if (ImGui.Checkbox("Allow shared mode", ref shared)) Set(M with { AllowSharedMode = shared });
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Exclusive mode gives the lowest latency. Shared mode is a fallback for devices that refuse it\n(in use by another app, or exclusive control disabled); it adds about 10-20 ms.");
        }

        if (ImGui.BeginCombo("Buffer", BufferLabel(M.Frames)))
        {
            foreach (var frames in BufferSizes)
                if (ImGui.Selectable(BufferLabel(frames), frames == M.Frames)) Set(M with { Frames = frames });
            ImGui.EndCombo();
        }

        if (_app.Engine.Started)
        {
            if (ImGui.Button("Stop")) _app.Engine.Stop();
        }
        else if (ImGui.Button("Start")) _app.Engine.Start();
        ImGui.SameLine();
        if (ImGui.Button("Refresh devices")) _app.Engine.RefreshDevices();
        ImGui.SameLine();
        var autoStart = M.AutoStart;
        if (ImGui.Checkbox("Start on launch", ref autoStart)) Set(M with { AutoStart = autoStart });

        if ((_app.Engine.Error ?? _app.Settings.SaveError ?? _app.Settings.LoadMessage) is { } error) ImGui.TextColored(new Vector4(1, 0.4f, 0.4f, 1), error);
        if (_app.Engine.IsRunning && Status.OutputConnected == 0)
            ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Output device not connected.");
    }

    private static bool IsRelevantOnThisOs(BackendKind kind) => kind switch
    {
        BackendKind.PipeWire or BackendKind.Jack => OperatingSystem.IsLinux(),
        BackendKind.Wasapi or BackendKind.Asio => OperatingSystem.IsWindows(),
        BackendKind.CoreAudio => OperatingSystem.IsMacOS(),
        _ => false,
    };

    private void DeviceCombo(string label, DeviceDirection direction, string selected, Func<string, MachineSettings> change)
    {
        var current = _app.Engine.FindDevice(selected, direction);
        var preview = current?.Description ?? (selected.Length > 0 ? $"{selected} (missing)" : "Select...");
        if (!ImGui.BeginCombo(label, preview)) return;
        foreach (var device in _app.Engine.Devices)
        {
            if (device.Direction != direction) continue;
            var id = device.Id;
            ImGui.PushID(id);
            if (ImGui.Selectable(device.Description, id == selected)) Set(change(id));
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{id}\nChannels: {device.Channels}");
            ImGui.PopID();
        }
        ImGui.EndCombo();
    }

    /// <summary>One row per input (player): device, channel, gain, meter. All inputs are mixed for now.</summary>
    private void DrawInputsSection()
    {
        ImGui.SeparatorText("Inputs");
        var running = _app.Engine.IsRunning;
        for (var k = 0; k < M.Inputs.Count; k++)
        {
            var index = k;
            var input = M.Inputs[k];
            ImGui.PushID(k);
            ImGui.Text($"Input {k + 1}");
            if (M.Inputs.Count > 1)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove"))
                {
                    var inputs = M.Inputs.Where((_, i) => i != index).ToList();
                    Set(M with { Inputs = inputs, ActivePlayer = Math.Min(M.ActivePlayer, inputs.Count - 1) });
                    _app.Engine.ApplyLevels();
                    ImGui.PopID();
                    break;
                }
            }
            DeviceCombo("Device", DeviceDirection.Input, input.Device, id => M.WithInput(index, input with { Device = id, Channel = 0 }));

            var channels = _app.Engine.FindDevice(input.Device, DeviceDirection.Input)?.Channels.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (channels.Length > 1)
            {
                var label = input.Channel < channels.Length ? channels[input.Channel] : "?";
                if (ImGui.BeginCombo("Channel", label))
                {
                    for (var c = 0; c < channels.Length; c++)
                        if (ImGui.Selectable(channels[c], c == input.Channel)) Set(M.WithInput(index, input with { Channel = c }));
                    ImGui.EndCombo();
                }
            }

            var gain = input.GainDb;
            if (ImGui.SliderFloat("Gain", ref gain, -24f, 36f, "%.1f dB"))
            {
                Engine.SetParam(ParamId.InputGainDb, k, gain);
                Set(M.WithInput(k, input with { GainDb = gain }));
            }

            ref readonly var st = ref Status.Inputs[k];
            if (st.Clips > _lastClips[k]) _clipUntil[k] = Now + 2;
            _lastClips[k] = st.Clips;
            _inPeakDisplay[k] = Math.Max(st.Peak, _inPeakDisplay[k] * 0.92f);
            Meter("Level", _inPeakDisplay[k], st.Rms, Now < _clipUntil[k]);
            if (running && st.Connected == 0)
                ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), "Not connected (unplugged?). It will be reconnected when it comes back.");
            ImGui.PopID();
            ImGui.Spacing();
        }
        if (M.Inputs.Count < EngineAbi.MaxInputs && ImGui.Button("Add input"))
            Set(M with { Inputs = [.. M.Inputs, new InputDevice()] });
    }

    private void DrawOutputSection()
    {
        ImGui.SeparatorText("Output");
        var volume = M.OutputVolumeDb;
        if (ImGui.SliderFloat("Volume", ref volume, -60f, 12f, "%.1f dB"))
        {
            Engine.SetParam(ParamId.OutputVolumeDb, 0, volume);
            Set(M with { OutputVolumeDb = volume });
        }
        var mute = M.Mute;
        if (ImGui.Checkbox("Mute", ref mute))
        {
            Engine.SetParam(ParamId.Mute, 0, mute ? 1 : 0);
            Set(M with { Mute = mute });
        }
        _outPeakDisplay = Math.Max(Status.OutputPeak, _outPeakDisplay * 0.92f);
        Meter("Level", _outPeakDisplay, Status.OutputRms, clip: false);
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
        var s = Status;
        if (s.State != EngineState.Running)
        {
            ImGui.TextDisabled(s.State == EngineState.Error ? "Error" : "Stopped");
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
        if (ImGui.SmallButton("Reset")) Engine.ResetStats();
        ImGui.TextDisabled($"Cycles {s.Cycles:N0}   input clips {Enumerable.Range(0, s.InputCount).Sum(k => s.Inputs[k].Clips)}   engine GCs {s.EngineGcCount}   bytes allocated in callback {s.BytesAllocatedInCallback}");

        // Repeated glitches at a small buffer: suggest the next size up (S1: the device can glitch under load at 64).
        var now = Now;
        _glitchHistory.Enqueue((now, glitches));
        while (_glitchHistory.Count > 0 && now - _glitchHistory.Peek().Time > GlitchWindowSeconds) _glitchHistory.Dequeue();
        var recent = glitches - _glitchHistory.Peek().Glitches;
        var larger = BufferSizes.FirstOrDefault(f => f > M.Frames);
        if (recent >= 3 && larger > 0 && larger <= 256)
        {
            ImGui.TextColored(warn, $"{recent} glitches in the last {GlitchWindowSeconds:F0} s.");
            ImGui.SameLine();
            if (ImGui.Button($"Switch to {larger} frames")) Set(M with { Frames = larger });
        }
    }

    internal static string BackendLabel(BackendKind kind) => kind switch
    {
        BackendKind.PipeWire => "PipeWire",
        BackendKind.Jack => "JACK (fallback)",
        BackendKind.Wasapi => "WASAPI exclusive",
        BackendKind.Asio => "ASIO",
        BackendKind.CoreAudio => "CoreAudio",
        _ => kind.ToString(),
    };

    private static string BufferLabel(int frames) => $"{frames} frames ({frames * 1000.0 / 48000:F2} ms @ 48 kHz)";

    /// <summary>Frees the GL objects; call while the window's context still exists (Dispose runs after it's gone).</summary>
    public void ReleaseGraphics()
    {
        _play?.Dispose();
        _play = null;
    }

    /// <summary>Stops what the panels run (taps, takes). The <see cref="AppHost"/> is the caller's to dispose afterwards.</summary>
    public void Dispose()
    {
        ReleaseGraphics();
        _calibration?.Dispose();
        _record.Dispose();
        _tuner.Dispose();
    }
}
