using System.Numerics;
using Fretbuzz.Analysis;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Analysis.Timing;
using Fretbuzz.Audio;
using Fretbuzz.Engine;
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
    private enum Step { Idle, Silence, Plucks, Done }

    private const double SilenceSettle = 0.5, SilenceSeconds = 2;
    private const int Fretted = 5;
    private static readonly Vector4 Yellow = new(1, 0.8f, 0.3f, 1), Green = new(0.4f, 0.9f, 0.5f, 1), Red = new(1f, 0.4f, 0.35f, 1);

    private readonly IEngine _engine;
    private readonly Func<EngineStatus> _status;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly float[] _chunk = new float[4096];
    private readonly List<long> _onsets = [];

    private Step _step;
    private NativeFloatRing _tap;
    private int _rate, _input;
    private Tuning _tuning = TuningPresets.Default;
    private (int String, int Fret)[] _targets = [];
    private int _target;
    // The stream since the step started: absolute tap indices from _base.
    private float[] _stream = [];
    private long _base, _written;
    private readonly List<double> _blocks = [];
    private double _blockSum;
    private int _blockFill;
    private OnsetDetector? _detector;
    private long _pendingOnset = -1;
    private PluckAnalyzer? _analyzer;
    private GuitarProfile _profile = new();
    private string _message = "";
    private Vector4 _messageColor = Yellow;
    private string _name = "My guitar";
    private double _lastLevel;

    public GuitarCalibration(IEngine engine, Func<EngineStatus> status, Func<Settings> settings, Action<Settings> change)
    {
        _engine = engine;
        _status = status;
        _settings = settings;
        _change = change;
    }

    public bool Active => _step is Step.Silence or Step.Plucks;

    public void Draw(bool engineRunning)
    {
        var s = _settings();
        ImGui.SeparatorText("Guitar for note detection");
        if (_step == Step.Idle)
        {
            ImGui.TextWrapped("About 30 seconds: mute the strings for two seconds, then pick each string open and at the 5th fret. " +
                              "Detection then knows your input's noise, how your guitar sits against its tuning, and how each string sounds.");
            var tuning = CurrentTuning(s);
            ImGui.TextDisabled($"Input {s.TunerInput + 1}, tuning {tuning.Name} ({tuning.Describe()}), as set in the Tuner tab. Tune first.");
            if (!engineRunning) ImGui.TextColored(Yellow, "Start the audio on the Audio tab first.");
            ImGui.BeginDisabled(!engineRunning);
            if (ImGui.Button("Calibrate guitar", new Vector2(150, 0))) Start();
            ImGui.EndDisabled();
            DrawProfiles(s);
            return;
        }

        if (_step != Step.Done)
        {
            if (ImGui.Button("Cancel", new Vector2(150, 0))) { Stop(); _step = Step.Idle; return; }
            Poll();
        }
        switch (_step)
        {
            case Step.Silence:
                ImGui.TextColored(Yellow, "Mute all strings with your hand and don't play...");
                ImGui.ProgressBar((float)Math.Clamp((_written / (double)_rate - SilenceSettle) / SilenceSeconds, 0, 1), new Vector2(300, 0));
                break;
            case Step.Plucks:
                var (str, fret) = _targets[_target];
                var midi = _tuning.Strings[str] + fret;
                ImGui.TextColored(Yellow, $"Pick string {StringLabel(str)} {(fret == 0 ? "open" : $"at fret {fret}")} ({Notes.Name(midi)}), and let it ring.");
                ImGui.SameLine();
                ImGui.TextDisabled($"{_target + 1} / {_targets.Length}");
                ImGui.ProgressBar((float)Math.Clamp((_lastLevel + 60) / 60, 0, 1), new Vector2(300, 0), $"{_lastLevel:0} dBFS");
                ImGui.SameLine();
                if (ImGui.Button("Skip")) Advance();
                break;
        }
        if (_message.Length > 0) ImGui.TextColored(_messageColor, _message);
        if (_step == Step.Done) DrawSummary();
    }

    private string StringLabel(int s) => $"{_tuning.StringCount - s} ({Notes.Name(_tuning.Strings[s])})";

    private static Tuning CurrentTuning(Settings s) => TunerPanel.AllTunings(s).FirstOrDefault(t => t.Id == s.TuningId) ?? TuningPresets.Default;

    private void Start()
    {
        var s = _settings();
        Stop();
        _rate = (int)_status().SampleRate;
        _input = Math.Clamp(s.TunerInput, 0, s.Inputs.Count - 1);
        _tuning = CurrentTuning(s);
        _tap = _engine.CreateTap(TapSpec.Of(65536, TapSource.Input(_input)));
        if (_tap.IsNull) { _message = "Couldn't tap the input."; _messageColor = Red; return; }
        _tap.SkipTo(0);
        _targets = [.. Enumerable.Range(0, _tuning.StringCount).SelectMany(str => new[] { (str, 0), (str, Fretted) })];
        _target = 0;
        _stream = new float[_rate * 3];
        _base = _tap.ReadPosition;
        _written = 0;
        _blocks.Clear();
        _blockSum = 0;
        _blockFill = 0;
        _analyzer = new PluckAnalyzer(_rate);
        _profile = new GuitarProfile { Name = _name, Input = _input, Tuning = [.. _tuning.Strings], Measured = DateTime.Now };
        _message = "";
        _step = Step.Silence;
    }

    private void Stop()
    {
        if (!_tap.IsNull) _engine.DestroyTap(_tap);
        _tap = default;
        _detector = null;
    }

    private float At(long index) => _stream[(index - _base) % _stream.Length];

    /// <summary>Reads what arrived this frame and advances the steps.</summary>
    private void Poll()
    {
        if (_tap.IsNull) return;
        while (true)
        {
            var first = _tap.ReadPosition;
            var n = _tap.Read(_chunk);
            if (n == 0) break;
            var chunk = _chunk.AsSpan(0, n);
            double peak = 0;
            for (var i = 0; i < n; i++)
            {
                _stream[(first + i - _base) % _stream.Length] = chunk[i];
                peak = Math.Max(peak, Math.Abs(chunk[i]));
            }
            _written = first + n - _base;
            _lastLevel = Math.Max(20 * Math.Log10(Math.Max(1e-6, peak)), _lastLevel - 1.5);
            if (_step == Step.Silence) Silence(chunk);
            else if (_step == Step.Plucks && _detector is not null)
            {
                _onsets.Clear();
                _detector.Process(chunk, first, _onsets);
                if (_pendingOnset < 0 && _onsets.Count > 0) _pendingOnset = _onsets[0];
            }
        }
        if (_step == Step.Plucks && _pendingOnset >= 0 && _analyzer is not null && _base + _written >= _pendingOnset + _analyzer.Length) AnalyzePluck();
    }

    private void Silence(ReadOnlySpan<float> chunk)
    {
        var block = _rate / 100;
        var settle = (long)(SilenceSettle * _rate);
        var start = _written - chunk.Length;
        for (var i = 0; i < chunk.Length; i++)
        {
            if (start + i < settle) continue;
            _blockSum += chunk[i] * (double)chunk[i];
            if (++_blockFill < block) continue;
            _blocks.Add(Math.Sqrt(_blockSum / block));
            _blockSum = 0;
            _blockFill = 0;
        }
        if (_written < settle + (long)(SilenceSeconds * _rate)) return;
        _blocks.Sort();
        var noise = _blocks.Count > 0 ? _blocks[_blocks.Count / 2] : 1e-5;
        _profile.NoiseRms = noise;
        var db = 20 * Math.Log10(Math.Max(1e-9, noise));
        if (db > -40)
        {
            _message = $"The input is noisy ({db:0} dBFS while muted): check the cable and gain, or that the strings were muted. Continuing.";
            _messageColor = Red;
        }
        else
        {
            _message = $"Noise floor {db:0} dBFS.";
            _messageColor = Green;
        }
        // An onset must stand well clear of the noise; single plucks are quieter than the strums the A/V test expects.
        _detector = new OnsetDetector(_rate) { Refractory = 0.5, MinimumLevel = (float)Math.Max(0.002, noise * 10) };
        _pendingOnset = -1;
        _step = Step.Plucks;
    }

    private void AnalyzePluck()
    {
        var onset = _pendingOnset;
        _pendingOnset = -1;
        var length = _analyzer!.Length;
        if (_base + _written - onset > _stream.Length) return;   // fell behind: wait for the next pluck
        var samples = new float[length];
        for (var i = 0; i < length; i++) samples[i] = At(onset + i);
        var (str, fret) = _targets[_target];
        var midi = _tuning.Strings[str] + fret;
        var r = _analyzer.Analyze(samples, str, fret, midi);
        if (!r.Matches)
        {
            _message = double.IsNaN(r.HeardMidi)
                ? "No clear pitch. Pick a little harder and let it ring."
                : $"That sounded like {Notes.Name((int)Math.Round(r.HeardMidi))}, expected {Notes.Name(midi)}. Try again.";
            _messageColor = Red;
            return;
        }
        _profile.Plucks.Add(r.Sample);
        var clip = r.Sample.PeakDb > -1;
        _message = clip
            ? $"{Notes.Name(midi)}: {r.Sample.Cents:+0;-0} cents. It clipped ({r.Sample.PeakDb:0.0} dBFS): lower the input gain or the guitar's volume."
            : $"{Notes.Name(midi)}: {r.Sample.Cents:+0;-0} cents, {r.Sample.LevelDb:0} dBFS.";
        _messageColor = clip ? Red : Green;
        Advance();
    }

    private void Advance()
    {
        _pendingOnset = -1;
        if (++_target < _targets.Length) return;
        Stop();
        _step = Step.Done;
    }

    private void DrawSummary()
    {
        var p = _profile;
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
        if (outOfTune.Length > 0) ImGui.TextColored(Red, $"Out of tune with the rest: string {string.Join(", ", outOfTune)}. Tune in the Tuner tab and calibrate again.");
        if (p.SignalToNoiseDb < 25) ImGui.TextColored(Red, "The plucks are close to the noise: raise the guitar's volume or the input gain.");
        if (p.Plucks.Count < _targets.Length / 2) ImGui.TextColored(Red, "Over half the plucks were skipped: the profile won't help much.");

        ImGui.SetNextItemWidth(200);
        ImGui.InputText("name", ref _name, 64);
        ImGui.SameLine();
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(_name));
        if (ImGui.Button("Save"))
        {
            _profile.Name = _name.Trim();
            _change(_settings().WithGuitar(_profile));
            _message = $"Saved \"{_profile.Name}\"; the Play tab uses it.";
            _messageColor = Green;
            _step = Step.Idle;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Discard")) { _step = Step.Idle; _message = ""; }
    }

    private void DrawProfiles(Settings s)
    {
        if (_message.Length > 0) ImGui.TextColored(_messageColor, _message);
        if (s.Guitars.Count == 0) { ImGui.TextDisabled("No guitar calibrated: detection estimates the noise floor and assumes the guitar is in tune."); return; }
        var active = s.Guitar;
        ImGui.SetNextItemWidth(200);
        if (ImGui.BeginCombo("active guitar", active?.Name ?? ""))
        {
            foreach (var g in s.Guitars)
                if (ImGui.Selectable(g.Name, ReferenceEquals(g, active))) _change(s with { ActiveGuitar = g.Name });
            ImGui.EndCombo();
        }
        if (active is null) return;
        ImGui.SameLine();
        if (ImGui.SmallButton("delete")) _change(s with { Guitars = [.. s.Guitars.Where(g => g.Name != active.Name)], ActiveGuitar = "" });
        ImGui.TextDisabled($"Measured {active.Measured:yyyy-MM-dd HH:mm} on input {active.Input + 1}: {active.TuningOffsetCents:+0;-0} cents, noise {20 * Math.Log10(Math.Max(1e-9, active.NoiseRms)):0} dBFS, {active.Plucks.Count} plucks." +
                           (active.Input != s.TunerInput ? " (Another input is selected: not used.)" : ""));
    }

    public void Dispose() => Stop();
}
