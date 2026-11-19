using System.Numerics;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Analysis.Timing;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Music;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// Calibrates a guitar for note detection (M9 stage 3), in the Calibration tab: two seconds of muted strings (the
/// input's noise floor), then each string open and at the 5th fret (tuning against the tuner's tuning, level,
/// partial profile). Saved as a <see cref="GuitarProfile"/>; the Play tab uses the active one. UI thread; the tap
/// is read once per frame.
/// </summary>
internal sealed class GuitarCalibration : IDisposable
{
    private const int Fretted = GuitarCalibrationRun.Fretted;
    private static readonly Vector4 Yellow = new(1, 0.8f, 0.3f, 1), Green = new(0.4f, 0.9f, 0.5f, 1), Red = new(1f, 0.4f, 0.35f, 1);

    private readonly AppHost _app;
    private readonly GuitarCalibrationRun _run;
    private PlayerProfile P => _app.Settings.Player;
    private void Set(PlayerProfile next) => _app.Settings.Set(next);
    private Tuning _tuning => _run.Tuning;
    private string _saved = "";
    private string _name = "My guitar";

    public GuitarCalibration(AppHost app)
    {
        _app = app;
        _run = new GuitarCalibrationRun(app.Engine, app.Settings);
    }

    public bool Active => _run.Active;

    /// <summary>The run's last finding in words.</summary>
    internal static string Describe(GuitarFeedback f) => f.Kind switch
    {
        GuitarFeedbackKind.NoTap => "Couldn't tap the input.",
        GuitarFeedbackKind.NoiseHigh => $"The input is noisy ({f.Db:0} dBFS while muted): check the cable and gain, or that the strings were muted. Continuing.",
        GuitarFeedbackKind.NoiseOk => $"Noise floor {f.Db:0} dBFS.",
        GuitarFeedbackKind.NoPitch => "No clear pitch. Pick a little harder and let it ring.",
        GuitarFeedbackKind.WrongNote => $"That sounded like {Notes.Name(f.HeardMidi)}, expected {Notes.Name(f.Midi)}. Try again.",
        GuitarFeedbackKind.PluckClipped => $"{Notes.Name(f.Midi)}: {f.Cents:+0;-0} cents. It clipped ({f.Db:0.0} dBFS): lower the input gain or the guitar's volume.",
        GuitarFeedbackKind.PluckOk => $"{Notes.Name(f.Midi)}: {f.Cents:+0;-0} cents, {f.Db:0} dBFS.",
        _ => "",
    };

    public void Draw(bool engineRunning)
    {
        var s = P;
        ImGui.SeparatorText("Guitar for note detection");
        var message = _saved.Length > 0 ? _saved : Describe(_run.Feedback);
        var messageColor = _saved.Length > 0 ? Green : _run.Feedback.IsProblem ? Red : Green;
        if (_run.Step == GuitarCalibrationStep.Idle)
        {
            ImGui.TextWrapped("About 30 seconds: mute the strings for two seconds, then pick each string open and at the 5th fret. " +
                              "Detection then knows your input's noise, how your guitar sits against its tuning, and how each string sounds.");
            var tuning = P.Tuning;
            ImGui.TextDisabled($"Input {_app.Settings.ActivePlayer + 1}, tuning {tuning.Name} ({tuning.Describe()}), as set on the Tuner screen. Tune first.");
            if (!engineRunning) ImGui.TextColored(Yellow, "Start the audio on the Audio tab first.");
            ImGui.BeginDisabled(!engineRunning);
            if (ImGui.Button("Calibrate guitar", new Vector2(150, 0)))
            {
                _saved = "";
                _run.Start(_name);
            }
            ImGui.EndDisabled();
            if (message.Length > 0) ImGui.TextColored(messageColor, message);
            DrawProfiles(s);
            return;
        }

        if (_run.Step != GuitarCalibrationStep.Done)
        {
            if (ImGui.Button("Cancel", new Vector2(150, 0))) { _run.Cancel(); return; }
            _run.Update();
        }
        switch (_run.Step)
        {
            case GuitarCalibrationStep.Silence:
                ImGui.TextColored(Yellow, "Mute all strings with your hand and don't play...");
                ImGui.ProgressBar((float)_run.SilenceProgress, new Vector2(300, 0));
                break;
            case GuitarCalibrationStep.Plucks:
                var (str, fret) = _run.Targets[_run.Target];
                var midi = _tuning.Strings[str] + fret;
                ImGui.TextColored(Yellow, $"Pick string {StringLabel(str)} {(fret == 0 ? "open" : $"at fret {fret}")} ({Notes.Name(midi)}), and let it ring.");
                ImGui.SameLine();
                ImGui.TextDisabled($"{_run.Target + 1} / {_run.Targets.Count}");
                ImGui.ProgressBar((float)Math.Clamp((_run.LevelDb + 60) / 60, 0, 1), new Vector2(300, 0), $"{_run.LevelDb:0} dBFS");
                ImGui.SameLine();
                if (ImGui.Button("Skip")) _run.Skip();
                break;
        }
        if (message.Length > 0) ImGui.TextColored(messageColor, message);
        if (_run.Step == GuitarCalibrationStep.Done) DrawSummary();
    }

    private string StringLabel(int s) => $"{_tuning.StringCount - s} ({Notes.Name(_tuning.Strings[s])})";

    private void DrawSummary()
    {
        var p = _run.Profile;
        var offset = p.TuningOffsetCents;
        ImGui.Spacing();
        if (ImGui.BeginTable("guitar", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn("string");
            ImGui.TableSetupColumn("open");
            ImGui.TableSetupColumn($"fret {Fretted}");
            ImGui.TableSetupColumn("level");
            ImGui.TableHeadersRow();
            for (var str = _tuning.StringCount - 1; str >= 0; str--)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(StringLabel(str));
                foreach (var fret in new[] { 0, Fretted })
                {
                    ImGui.TableNextColumn();
                    var pluck = p.Plucks.FirstOrDefault(x => x.String == str && x.Fret == fret);
                    if (pluck is null) { ImGui.TextDisabled("skipped"); continue; }
                    var off = Math.Abs(pluck.Cents - offset) > 10;
                    ImGui.TextColored(off ? Red : Green, $"{pluck.Cents:+0;-0} cents");
                }
                ImGui.TableNextColumn();
                var levels = p.Plucks.Where(x => x.String == str).Select(x => x.LevelDb).ToArray();
                ImGui.TextUnformatted(levels.Length > 0 ? $"{levels.Average():0} dBFS" : "");
            }
            ImGui.EndTable();
        }
        ImGui.Text($"Whole guitar: {offset:+0;-0} cents from the tuning (detection follows it). Noise floor {20 * Math.Log10(Math.Max(1e-9, p.NoiseRms)):0} dBFS, plucks {p.SignalToNoiseDb:0} dB above it.");
        var outOfTune = p.Plucks.Where(x => x.Fret == 0 && Math.Abs(x.Cents - offset) > 10).Select(x => StringLabel(x.String)).ToArray();
        if (outOfTune.Length > 0) ImGui.TextColored(Red, $"Out of tune with the rest: string {string.Join(", ", outOfTune)}. Tune on the Tuner screen and calibrate again.");
        if (p.SignalToNoiseDb < 25) ImGui.TextColored(Red, "The plucks are close to the noise: raise the guitar's volume or the input gain.");
        if (p.Plucks.Count < _run.Targets.Count / 2) ImGui.TextColored(Red, "Over half the plucks were skipped: the profile won't help much.");

        ImGui.SetNextItemWidth(200);
        ImGui.InputText("name", ref _name, 64);
        ImGui.SameLine();
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(_name));
        if (ImGui.Button("Save"))
        {
            _run.Save(_name);
            _saved = $"Saved \"{_name.Trim()}\"; the Play tab uses it.";
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Discard")) _run.Discard();
    }

    private void DrawProfiles(PlayerProfile s)
    {
        if (s.Guitars.Count == 0) { ImGui.TextDisabled("No guitar calibrated: detection estimates the noise floor and assumes the guitar is in tune."); return; }
        var active = s.Guitar;
        ImGui.SetNextItemWidth(200);
        if (ImGui.BeginCombo("active guitar", active?.Name ?? ""))
        {
            foreach (var g in s.Guitars)
                if (ImGui.Selectable(g.Name, ReferenceEquals(g, active))) Set(s with { ActiveGuitar = g.Name });
            ImGui.EndCombo();
        }
        if (active is null) return;
        ImGui.SameLine();
        if (ImGui.SmallButton("delete")) Set(s with { Guitars = [.. s.Guitars.Where(g => g.Name != active.Name)], ActiveGuitar = "" });
        ImGui.TextDisabled($"Measured {active.Measured:yyyy-MM-dd HH:mm} on input {active.Input + 1}: {active.TuningOffsetCents:+0;-0} cents, noise {20 * Math.Log10(Math.Max(1e-9, active.NoiseRms)):0} dBFS, {active.Plucks.Count} plucks." +
                           (active.Input != _app.Settings.ActivePlayer ? " (Another input is selected: not used.)" : ""));
    }

    public void Dispose() => _run.Dispose();
}
