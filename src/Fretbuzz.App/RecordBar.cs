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
    private void Set(MachineSettings next) => _app.Settings.Set(next);
    private TakeRecording Take => _app.Recording;
    private string? _folderEdit;

    public RecordBar(AppHost app) => _app = app;

    public bool IsRecording => Take.IsRecording;
    private string Folder => M.RecordingFolder;

    public void Draw(in EngineStatus status)
    {
        var running = status.State == EngineState.Running && status.SampleRate > 0;
        if (IsRecording)
        {
            var r = Take;
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.15f, 0.15f, 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.2f, 0.2f, 1));
            var stop = ImGui.Button("  Stop  ");
            ImGui.PopStyleColor(2);
            if (stop)
            {
                Take.Stop(); // the tap is gone now: draw the stopped state next frame
                ImGui.Separator();
                return;
            }
            ImGui.SameLine();
            var blink = Environment.TickCount64 / 500 % 2 == 0;
            ImGui.TextColored(new Vector4(1, 0.3f, 0.3f, blink ? 1 : 0.4f), "REC");
            ImGui.SameLine();
            ImGui.Text(TakeRecording.Time(r.Seconds));
            if (r.DroppedFrames > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1, 0.6f, 0.2f, 1), $"{r.DroppedFrames} frames dropped (disk too slow)");
            }
            if (r.WriteError is { } error)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(1, 0.4f, 0.3f, 1), $"Write error: {error}");
            }
        }
        else
        {
            ImGui.BeginDisabled(!running);
            if (ImGui.Button(" Record ")) Take.Start();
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
            if (ImGui.Button("Open folder")) Take.Message = Shell.OpenFolder(Folder);
        }

        if (Take.Message is { } message) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), message);
        else if (Take.Last is { } last && !IsRecording)
            ImGui.TextDisabled($"Last take: {TakeRecording.Time(last.Seconds)} → {string.Join(", ", last.Files.Select(Path.GetFileName))}" +
                (last.DroppedFrames > 0 ? $" ({last.DroppedFrames} frames dropped)" : ""));
        ImGui.Separator();
    }

    public void Dispose() { }
}
