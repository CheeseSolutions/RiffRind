using System.Numerics;
using Fretbuzz.Analysis.Timing;
using Fretbuzz.Audio;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Songs.Playback;
using ImGuiNET;
using SDL;

namespace Fretbuzz.App;

/// <summary>
/// The Calibration tab (M8 stage 5): measures how late the song is heard (audio test: strum or press Space on
/// clicks) and how late a frame is seen (video test: strum or press Space when a block hits the line), per
/// output device, and checks the result (clicks and the block together). Both tests must use the same input:
/// its own delay then cancels out of the views' sync.
/// </summary>
internal sealed class CalibrationPanel : IDisposable
{
    private enum Phase { Idle, Audio, Video, Check }

    private const double Period = 0.6, First = 1.0, Taps = 16;
    private static readonly Vector4 Yellow = new(1, 0.8f, 0.3f, 1), Green = new(0.4f, 0.9f, 0.5f, 1);

    private readonly IEngine _engine;
    private readonly SongSession _session;
    private readonly KeyTimes _keys;
    private readonly Func<EngineStatus> _status;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly List<long> _onsets = [], _times = [];
    private readonly float[] _buffer = new float[8192];

    private Phase _phase;
    private TapAligner? _aligner;
    private SongPlayer? _clicks;
    private long _videoStartNs;
    private NativeFloatRing _tap;
    private OnsetDetector? _detector;
    private double _lastTapAgo = double.MaxValue;
    private long _lastTapNs;
    private string? _message;
    private readonly GuitarCalibration _guitar;

    public CalibrationPanel(IEngine engine, SongSession session, KeyTimes keys, Func<EngineStatus> status, Func<Settings> settings, Action<Settings> change)
    {
        _engine = engine;
        _session = session;
        _keys = keys;
        _status = status;
        _settings = settings;
        _change = change;
        _guitar = new GuitarCalibration(engine, status, settings, change);
    }

    private bool EngineRunning => _status() is { State: (int)EngineState.Running, SampleRate: > 0 };

    public void Draw()
    {
        var settings = _settings();
        var av = settings.CurrentAv;
        ImGui.TextWrapped("The song is heard later than the engine plays it (speaker, wireless link), and a frame is seen later " +
                          "than it's drawn (display). Measure both for this output; the views then line up with what you hear.");
        ImGui.TextDisabled($"Output: {(settings.OutputDevice.Length > 0 ? settings.OutputDevice : "(default)")} ({settings.Backend})");
        ImGui.Spacing();

        if (_phase == Phase.Idle)
        {
            var guitar = settings.CalibrateWithGuitar;
            if (ImGui.RadioButton("Strum the guitar (most precise)", guitar)) _change(settings with { CalibrateWithGuitar = true });
            ImGui.SameLine();
            if (ImGui.RadioButton("Press Space", !guitar)) _change(settings with { CalibrateWithGuitar = false });
            if (guitar)
            {
                ImGui.SameLine();
                ImGui.TextDisabled($"(input {settings.TunerInput + 1}, the tuner's; your guitar is muted during the tests)");
            }
            ImGui.Spacing();
            if (!EngineRunning) ImGui.TextColored(Yellow, "Start the audio on the Audio tab first.");
            ImGui.BeginDisabled(!EngineRunning || _guitar.Active);
            if (ImGui.Button("1. Audio test", new Vector2(150, 0))) Start(Phase.Audio);
            ImGui.SameLine();
            ImGui.TextDisabled("Clicks play; strum (or press Space) exactly on each click.");
            if (ImGui.Button("2. Video test", new Vector2(150, 0))) Start(Phase.Video);
            ImGui.SameLine();
            ImGui.TextDisabled("Silent; strum (or press Space) when a block hits the line.");
            if (ImGui.Button("3. Check", new Vector2(150, 0))) Start(Phase.Check);
            ImGui.SameLine();
            ImGui.TextDisabled("Clicks and blocks together: they should land at the same moment.");
            ImGui.EndDisabled();
            if (_message is not null) ImGui.TextColored(Green, _message);
        }
        else
        {
            if (ImGui.Button("Stop", new Vector2(150, 0))) Stop(null);
            ImGui.SameLine();
            ImGui.TextUnformatted(_phase switch
            {
                Phase.Audio => $"Audio test: strum on every click ({_aligner?.Count ?? 0} / {Taps})",
                Phase.Video => $"Video test: strum when a block hits the line ({_aligner?.Count ?? 0} / {Taps})",
                _ => "Check: does each click land with its block? Fine-tune below if not.",
            });
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Offsets for this output");
        var audio = av.AudioMs;
        var video = av.VideoMs;
        ImGui.SetNextItemWidth(260);
        var edited = ImGui.SliderFloat("audio (ms, added to the reported output latency)", ref audio, -100, 400, "%.0f ms");
        ImGui.SetNextItemWidth(260);
        edited |= ImGui.SliderFloat("video (ms, how far ahead the views draw)", ref video, -100, 300, "%.0f ms");
        if (edited) _change(settings.WithAv(new AvOffsets { AudioMs = audio, VideoMs = video, Input = "manual" }));
        ImGui.TextDisabled($"Reported output latency {_session.ReportedLatency * 1000:0.0} ms; measured with: {(av.Input.Length > 0 ? av.Input : "nothing yet")}");
        if (ImGui.Button("Reset to 0")) _change(settings.WithAv(new AvOffsets()));

        if (_phase != Phase.Idle)
        {
            Poll();
            if (_phase != Phase.Idle) DrawLane();   // Poll may have finished the test
        }

        ImGui.Spacing();
        ImGui.Spacing();
        if (_phase == Phase.Idle) _guitar.Draw(EngineRunning);
    }

    // ---------------- tests ----------------

    private void Start(Phase phase)
    {
        Stop(null);
        _message = null;
        _keys.Clear();
        _onsets.Clear();
        var settings = _settings();
        // The guitar must not be heard: you'd line up its sound with the click instead of your strum.
        for (var k = 0; k < settings.Inputs.Count; k++) _engine.SetParam(ParamId.InputGainDb, k, -150);
        if (settings.CalibrateWithGuitar)
        {
            _tap = _engine.CreateTap(TapSpec.Of(65536, TapSource.Input(Math.Clamp(settings.TunerInput, 0, settings.Inputs.Count - 1))));
            // One strum, one onset: pulses are 0.6 s apart, so a long refractory costs nothing.
            _detector = new OnsetDetector((int)_status().SampleRate) { Refractory = 0.3 };
        }
        if (phase is Phase.Audio or Phase.Check)
        {
            var seconds = phase == Phase.Check ? 120 : First + Period * (Taps + 12);
            _clicks = _session.StartClicks(() => new ClickTrack(First, Period, seconds), seconds);
            if (_clicks is null) { Stop("The engine has no song stream."); return; }
            _clicks.Play();
        }
        if (phase == Phase.Video) _videoStartNs = Monotonic.NowNs() + (long)(First * 1e9);
        _aligner = new TapAligner(phase == Phase.Video ? 0 : First, Period, skipPulses: 4);
        _phase = phase;
    }

    private void Stop(string? message)
    {
        var settings = _settings();
        for (var k = 0; k < settings.Inputs.Count; k++) _engine.SetParam(ParamId.InputGainDb, k, settings.Inputs[k].GainDb);
        if (!_tap.IsNull) _engine.DestroyTap(_tap);
        _tap = default;
        _detector = null;
        if (_clicks is not null) _session.EndClicks();
        _clicks = null;
        _aligner = null;
        _phase = Phase.Idle;
        _message = message;
    }

    /// <summary>Collects this frame's taps (as CLOCK_MONOTONIC times) and scores them.</summary>
    private void Poll()
    {
        _onsets.Clear();
        if (!_tap.IsNull && _detector is not null)
        {
            var status = _status();
            // An input frame reaches the engine one block plus the capture latency after it was played.
            var inputDelayNs = (long)((status.Frames + Math.Max(0, status.CaptureLatencyFrames)) / status.SampleRate * 1e9);
            var times = _times;
            times.Clear();
            while (true)
            {
                var first = _tap.ReadPosition;
                var n = _tap.Read(_buffer);
                if (n == 0) break;
                var found = _onsets.Count;
                _detector.Process(_buffer.AsSpan(0, n), first, _onsets);
                var time = _tap.ReadTime();
                for (var i = found; i < _onsets.Count; i++) times.Add(time.TimeOf(_onsets[i]) - inputDelayNs);
            }
            _onsets.Clear();
            foreach (var t in times) Tap(t);
        }
        while (_keys.TryTake(out var key, out var ns))
            if (!_settings().CalibrateWithGuitar && key is SDL_Keycode.SDLK_SPACE or SDL_Keycode.SDLK_RETURN) Tap(ns);
        _lastTapAgo = (Monotonic.NowNs() - _lastTapNs) / 1e9;

        if (_aligner is { Count: >= (int)Taps } a && _phase != Phase.Check) Finish(a);
        else if (_phase == Phase.Audio && _clicks is { Ended: true }) Stop("The clicks ended before enough strums were caught. Try again.");
    }

    private void Tap(long ns)
    {
        _lastTapNs = ns;
        if (_aligner is null) return;
        switch (_phase)
        {
            case Phase.Audio:
                // Where the song clock (with only the reported latency) says the listener is when you strummed.
                _aligner.Add(_clicks!.Position(ns, _session.ReportedLatency));
                break;
            case Phase.Video:
                _aligner.Add((ns - _videoStartNs) / 1e9);
                break;
        }
    }

    private void Finish(TapAligner a)
    {
        var settings = _settings();
        var av = settings.CurrentAv;
        var ms = (float)(a.Offset * 1000);
        var input = settings.CalibrateWithGuitar ? "guitar" : "keyboard";
        var next = _phase == Phase.Audio ? av with { AudioMs = ms, Input = input } : av with { VideoMs = ms, Input = input };
        var what = _phase == Phase.Audio ? "Audio" : "Video";
        _change(settings.WithAv(next));
        var spread = a.Spread * 1000;
        Stop($"{what}: {ms:0} ms (your strums varied by ±{spread:0} ms{(spread > 25 ? "; that's a lot, try again for a steadier result" : "")}). Saved.");
    }

    // ---------------- the lane ----------------

    /// <summary>A lane where blocks fall onto a line on every pulse (video test and check), or a pulse light (audio test).</summary>
    private void DrawLane()
    {
        ImGui.Spacing();
        var size = ImGui.GetContentRegionAvail();
        if (size.Y < 60) return;
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var width = Math.Min(size.X, 420);
        var x0 = origin.X + (size.X - width) / 2;
        var lineY = origin.Y + size.Y - 40;
        draw.AddRectFilled(new Vector2(x0, origin.Y), new Vector2(x0 + width, origin.Y + size.Y), ImGui.GetColorU32(new Vector4(0.06f, 0.06f, 0.08f, 1)));

        // Tap feedback.
        var flash = (float)Math.Clamp(1 - _lastTapAgo / 0.15, 0, 1);
        draw.AddCircleFilled(new Vector2(x0 + width - 24, origin.Y + 24), 12, ImGui.GetColorU32(new Vector4(0.3f + 0.7f * flash, 0.3f + 0.6f * flash, 0.35f, 1)));

        if (_phase == Phase.Audio)
        {
            draw.AddText(new Vector2(x0 + 16, origin.Y + 16), ImGui.GetColorU32(Vector4.One), "Listen and strum on each click (the first few are for finding the beat).");
            return;
        }

        // Time on the pulse grid: monotonic for the video test; the calibrated view time for the check.
        double now = _phase == Phase.Video ? (Monotonic.NowNs() - _videoStartNs) / 1e9 : _clicks!.Position(Monotonic.NowNs(), _session.OutputLatency) - First + _session.VideoLatency;
        const float Speed = 420; // pixels per second
        var hit = Math.Abs(now - Math.Round(now / Period) * Period) < 0.04 && now > -0.05;
        draw.AddRectFilled(new Vector2(x0, lineY - (hit ? 4 : 2)), new Vector2(x0 + width, lineY + (hit ? 4 : 2)),
            ImGui.GetColorU32(hit ? new Vector4(1, 1, 1, 1) : new Vector4(0.6f, 0.6f, 0.7f, 1)));
        var k0 = Math.Max(0, (int)Math.Floor(now / Period));
        for (var k = k0; k < k0 + 6; k++)
        {
            var dt = k * Period - now;
            var y = lineY - (float)dt * Speed;
            if (y < origin.Y - 30) break;
            if (dt < -0.15) continue;
            var c = k % 4 == 0 ? new Vector4(1, 0.75f, 0.3f, 1) : new Vector4(0.35f, 0.6f, 1, 1);
            draw.AddRectFilled(new Vector2(x0 + width * 0.3f, y - 14), new Vector2(x0 + width * 0.7f, y), ImGui.GetColorU32(c));
        }
    }

    public void Dispose()
    {
        Stop(null);
        _guitar.Dispose();
    }
}
