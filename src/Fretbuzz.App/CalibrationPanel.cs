using System.Numerics;
using Fretbuzz.Analysis.Timing;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Game.Playback;
using Fretbuzz.Render;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// The Calibration tab (M8 stage 5): measures how late the song is heard (audio test: strum or press Space on
/// clicks) and how late a frame is seen (video test: strum or press Space when a block hits the line), per
/// output device, and checks the result (clicks and the block together). Both tests must use the same input:
/// its own delay then cancels out of the views' sync.
/// </summary>
internal sealed class CalibrationPanel : IDisposable
{
    private const double Period = LatencyCalibration.Period, First = LatencyCalibration.First;
    private const int Taps = LatencyCalibration.Taps;
    private static readonly Vector4 Yellow = new(1, 0.8f, 0.3f, 1), Green = new(0.4f, 0.9f, 0.5f, 1);

    private readonly KeyTimes _keys;
    private readonly AppHost _app;
    private readonly LatencyCalibration _test;
    private MachineSettings M => _app.Settings.Machine;
    private PlayerProfile P => _app.Settings.Player;
    private void Set(MachineSettings next) => _app.Settings.Set(next);
    private void Set(PlayerProfile next) => _app.Settings.Set(next);
    private SongSession _session => _app.Session;
    private readonly GuitarCalibration _guitar;

    public CalibrationPanel(AppHost app, KeyTimes keys)
    {
        _app = app;
        _keys = keys;
        _test = new LatencyCalibration(app.Engine, app.Settings, app.Session);
        _guitar = new GuitarCalibration(app);
    }

    private bool EngineRunning => _app.Engine.Status is { State: EngineState.Running, SampleRate: > 0 };

    /// <summary>What the last test found, in words.</summary>
    private string? Message => _test.Failure switch
    {
        LatencyFailure.NoSongStream => "The engine has no song stream.",
        LatencyFailure.ClicksEnded => "The clicks ended before enough strums were caught. Try again.",
        _ when _test.Result is { } r =>
            $"{(r.Test == LatencyTest.Audio ? "Audio" : "Video")}: {r.Ms:0} ms (your strums varied by ±{r.SpreadMs:0} ms{(r.Unsteady ? "; that's a lot, try again for a steadier result" : "")}). Saved.",
        _ => null,
    };

    public void Draw()
    {
        var settings = M;
        var av = settings.CurrentAv;
        ImGui.TextWrapped("The song is heard later than the engine plays it (speaker, wireless link), and a frame is seen later " +
                          "than it's drawn (display). Measure both for this output; the views then line up with what you hear.");
        ImGui.TextDisabled($"Output: {(settings.OutputDevice.Length > 0 ? settings.OutputDevice : "(default)")} ({settings.Backend})");
        ImGui.Spacing();

        if (_test.Test == LatencyTest.None)
        {
            var guitar = P.CalibrateWithGuitar;
            if (ImGui.RadioButton("Strum the guitar (most precise)", guitar)) Set(P with { CalibrateWithGuitar = true });
            ImGui.SameLine();
            if (ImGui.RadioButton("Press Space", !guitar)) Set(P with { CalibrateWithGuitar = false });
            if (guitar)
            {
                ImGui.SameLine();
                ImGui.TextDisabled($"(input {_app.Settings.ActivePlayer + 1}, the tuner's; your guitar is muted during the tests)");
            }
            ImGui.Spacing();
            if (!EngineRunning) ImGui.TextColored(Yellow, "Start the audio on the Audio tab first.");
            ImGui.BeginDisabled(!EngineRunning || _guitar.Active);
            if (ImGui.Button("1. Audio test", new Vector2(150, 0))) Start(LatencyTest.Audio);
            ImGui.SameLine();
            ImGui.TextDisabled("Clicks play; strum (or press Space) exactly on each click.");
            if (ImGui.Button("2. Video test", new Vector2(150, 0))) Start(LatencyTest.Video);
            ImGui.SameLine();
            ImGui.TextDisabled("Silent; strum (or press Space) when a block hits the line.");
            if (ImGui.Button("3. Check", new Vector2(150, 0))) Start(LatencyTest.Check);
            ImGui.SameLine();
            ImGui.TextDisabled("Clicks and blocks together: they should land at the same moment.");
            ImGui.EndDisabled();
            if (Message is { } message) ImGui.TextColored(Green, message);
        }
        else
        {
            if (ImGui.Button("Stop", new Vector2(150, 0))) _test.Stop();
            ImGui.SameLine();
            ImGui.TextUnformatted(_test.Test switch
            {
                LatencyTest.Audio => $"Audio test: strum on every click ({_test.Count} / {Taps})",
                LatencyTest.Video => $"Video test: strum when a block hits the line ({_test.Count} / {Taps})",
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
        if (edited) Set(settings.WithAv(new AvOffsets { AudioMs = audio, VideoMs = video, Input = "manual" }));
        ImGui.TextDisabled($"Reported output latency {_session.ReportedLatency * 1000:0.0} ms; measured with: {(av.Input.Length > 0 ? av.Input : "nothing yet")}");
        if (ImGui.Button("Reset to 0")) Set(settings.WithAv(new AvOffsets()));

        if (_test.Test != LatencyTest.None)
        {
            Poll();
            if (_test.Test != LatencyTest.None) DrawLane();   // Poll may have finished the test
        }

        ImGui.Spacing();
        ImGui.Spacing();
        if (_test.Test == LatencyTest.None) _guitar.Draw(EngineRunning);
    }

    private void Start(LatencyTest test)
    {
        _keys.Clear();
        _test.Start(test);
    }

    /// <summary>Hands this frame's key presses to the test (as CLOCK_MONOTONIC times) and lets it score its taps.</summary>
    private void Poll()
    {
        while (_keys.TryTake(out var key, out var ns))
            if (key is Key.Space or Key.Enter) _test.KeyTap(ns);
        _test.Update();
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
        var flash = (float)Math.Clamp(1 - _test.LastTapAgo / 0.15, 0, 1);
        draw.AddCircleFilled(new Vector2(x0 + width - 24, origin.Y + 24), 12, ImGui.GetColorU32(new Vector4(0.3f + 0.7f * flash, 0.3f + 0.6f * flash, 0.35f, 1)));

        if (_test.Test == LatencyTest.Audio)
        {
            draw.AddText(new Vector2(x0 + 16, origin.Y + 16), ImGui.GetColorU32(Vector4.One), "Listen and strum on each click (the first few are for finding the beat).");
            return;
        }

        // Time on the pulse grid: monotonic for the video test; the calibrated view time for the check.
        var now = _test.PulseTime;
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
        _test.Dispose();
        _guitar.Dispose();
    }
}
