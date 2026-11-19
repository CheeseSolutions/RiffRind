using Fretbuzz.AppCore;
using System.Numerics;
using Fretbuzz.Analysis.Recording;
using Fretbuzz.Engine;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// Recording (M5b), above the tabs so it works from any of them: DI and/or processed output into sample-aligned WAV
/// files. The files are written by <see cref="TakeRecorder"/>'s thread from an engine tap.
/// </summary>
internal sealed class RecordBar : IDisposable
{
    private static readonly string[] ModeNames = ["DI + processed", "DI only", "Processed only"];
    private readonly AppHost _app;
    private MachineSettings M => _app.Settings.Machine;
    private IEngine Engine => _app.Engine.Engine;
    private void Set(MachineSettings next) => _app.Settings.Set(next);
    private TakeRecorder? _recorder;
    private EngineTap? _tap;
    private TakeResult? _last;
    private string? _message;
    private string? _folderEdit;

    public RecordBar(AppHost app)
    {
        _app = app;
        app.Engine.Stopping += StopTake; // the tap goes with the engine's stream
    }

    public bool IsRecording => _recorder is not null;
    private string Folder => M.RecordingFolder;

    public void Draw(in EngineStatus status)
    {
        var running = status.State == EngineState.Running && status.SampleRate > 0;
        if (IsRecording && !running) StopTake("the engine stopped");

        if (IsRecording)
        {
            var r = _recorder!;
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.15f, 0.15f, 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.2f, 0.2f, 1));
            var stop = ImGui.Button("  Stop  ");
            ImGui.PopStyleColor(2);
            if (stop)
            {
                StopTake(null); // the tap is gone now: draw the stopped state next frame
                ImGui.Separator();
                return;
            }
            ImGui.SameLine();
            var blink = Environment.TickCount64 / 500 % 2 == 0;
            ImGui.TextColored(new Vector4(1, 0.3f, 0.3f, blink ? 1 : 0.4f), "REC");
            ImGui.SameLine();
            ImGui.Text(Time(r.Seconds));
            if (r.DroppedFrames > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1, 0.6f, 0.2f, 1), $"{r.DroppedFrames} frames dropped (disk too slow)");
            }
            if (r.Error is { } error)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), $"Write error: {error}");
            }
        }
        else
        {
            ImGui.BeginDisabled(!running);
            if (ImGui.Button(" Record ")) StartTake(status);
            ImGui.EndDisabled();
            if (!running && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("Start the engine first (Audio tab).");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(150);
            var mode = (int)M.RecordMode;
            if (ImGui.Combo("##mode", ref mode, ModeNames, ModeNames.Length))
                Set(M with { RecordMode = (RecordMode)mode });
            ImGui.SameLine();
            var folder = _folderEdit ?? Folder;
            ImGui.SetNextItemWidth(Math.Max(200, ImGui.GetContentRegionAvail().X - 110));
            if (ImGui.InputText("##folder", ref folder, 1024)) _folderEdit = folder;
            if (ImGui.IsItemDeactivatedAfterEdit() && _folderEdit is not null)
            {
                var trimmed = _folderEdit.Trim().Trim('"');
                Set(M with { RecordFolder = trimmed.Length == 0 ? "" : Path.GetFullPath(trimmed) });
                _folderEdit = null;
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Where takes are saved");
            ImGui.SameLine();
            if (ImGui.Button("Open folder")) _message = Shell.OpenFolder(Folder);
        }

        if (_message is not null) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), _message);
        else if (_last is { } last && !IsRecording)
            ImGui.TextDisabled($"Last take: {Time(last.Seconds)} → {string.Join(", ", last.Files.Select(Path.GetFileName))}" +
                (last.DroppedFrames > 0 ? $" ({last.DroppedFrames} frames dropped)" : ""));
        ImGui.Separator();
    }

    private static string Time(double seconds) => $"{(int)seconds / 60}:{seconds % 60:00.0}";

    private void StartTake(in EngineStatus status)
    {
        var s = M;
        var plan = TakePlan.Create(Folder, s.RecordMode, Math.Min(s.Inputs.Count, EngineAbi.MaxInputs), status.SampleRate, DateTime.Now);
        _message = null;
        _last = null;
        var tap = Engine.OpenTap(plan.Tap);
        if (tap is null) { _message = "Could not start recording: too many taps are in use."; return; }
        try
        {
            _recorder = new TakeRecorder(tap.Ring, plan.TapChannels, plan.Files, status.SampleRate);
            _tap = tap;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            tap.Dispose();
            _message = $"Could not start recording: {e.Message}";
        }
    }

    /// <summary>Ends the take (if any): the files are closed and stay usable. <paramref name="reason"/> is shown.</summary>
    public void StopTake(string? reason)
    {
        if (_recorder is null) return;
        _last = _recorder.Stop();
        _recorder = null;
        _tap?.Dispose();
        _tap = null;
        if (_last.Error is not null) _message = $"Recording failed: {_last.Error}. The files hold what was written before.";
        else if (reason is not null) _message = $"Recording stopped: {reason}. Saved {Time(_last.Seconds)}.";
    }

    public void Dispose() => StopTake(null);
}
