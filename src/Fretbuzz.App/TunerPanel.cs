using System.Numerics;
using Fretbuzz.Analysis;
using Fretbuzz.Audio;
using Fretbuzz.Engine;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// M2 tuner: needle and strobe views, tuning presets and custom tunings, adjustable reference A.
/// The analysis runs on <see cref="TunerAnalyzer"/>'s thread only while the panel is visible.
/// </summary>
internal sealed class TunerPanel : IDisposable
{
    private const float InTuneCents = 1f;
    private static readonly Vector4 Green = new(0.35f, 0.9f, 0.45f, 1), Yellow = new(0.95f, 0.8f, 0.25f, 1),
        Red = new(0.95f, 0.35f, 0.3f, 1), Dim = new(1, 1, 1, 0.35f);

    private readonly IEngine _engine;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly TunerAnalyzer _analyzer = new();
    private volatile int _sampleRate = 48000;
    private bool _active;
    private NativeFloatRing _tap;
    private int _tapInput = -1;

    private int? _lockedString;          // null: pick the nearest string automatically
    private double _strobePhase;
    private CustomTuningEditor? _editor;

    public TunerPanel(IEngine engine, Func<Settings> settings, Action<Settings> change)
    {
        _engine = engine;
        _settings = settings;
        _change = change;
    }

    private Settings S => _settings();

    public static IReadOnlyList<Tuning> AllTunings(Settings s) =>
        [.. TuningPresets.All, .. s.CustomTunings.Select(c => c.ToTuning()).OfType<Tuning>()];

    private Tuning CurrentTuning => AllTunings(S).FirstOrDefault(t => t.Id == S.TuningId) ?? TuningPresets.Default;

    /// <summary>Call every frame with whether the tuner tab is showing.</summary>
    public void SetVisible(bool visible, int sampleRate)
    {
        if (sampleRate > 0) _sampleRate = sampleRate;
        if (visible && _active && _tapInput != S.TunerInput) Listen(false); // input changed: re-tap
        if (visible == _active) return;
        Listen(visible);
        _engine.SetParam(ParamId.Mute, 0, visible && S.TunerMutesOutput || S.Mute ? 1 : 0);
    }

    /// <summary>Starts or stops the analysis on a private tap of the selected input (raw, before gain).</summary>
    private void Listen(bool on)
    {
        _active = on;
        _analyzer.Stop();
        _engine.DestroyTap(_tap);
        _tap = default;
        _tapInput = -1;
        if (!on) return;
        _tapInput = S.TunerInput;
        _tap = _engine.CreateTap(TapSpec.Of(65536, TapSource.Input(_tapInput)));
        if (!_tap.IsNull) _analyzer.Start(_tap, () => _sampleRate);
    }

    public void Draw(bool engineRunning, double dt)
    {
        DrawControls();
        ImGui.Spacing();
        if (!engineRunning)
        {
            ImGui.TextColored(Yellow, "The engine is stopped. Start it on the Audio tab to use the tuner.");
            return;
        }

        var reading = _analyzer.Latest;
        var tuning = CurrentTuning;
        var a4 = S.ReferenceA;

        // Target: the nearest string of the tuning (or the locked one), or the nearest note in chromatic mode.
        int targetMidi;
        int? stringIndex = null;
        double cents = 0;
        if (reading.HasPitch)
        {
            if (S.Chromatic)
            {
                targetMidi = (int)Math.Round(Notes.Midi(reading.Frequency, a4));
            }
            else
            {
                var index = _lockedString is { } locked && locked < tuning.StringCount ? locked : tuning.Nearest(reading.Frequency, a4).StringIndex;
                stringIndex = index;
                targetMidi = tuning.Strings[index];
            }
            cents = Notes.Cents(reading.Frequency, Notes.Frequency(targetMidi, a4));
        }
        else targetMidi = -1;

        DrawReadout(reading, targetMidi, stringIndex, tuning, cents);
        DrawNeedle(reading.HasPitch && !reading.Held, cents);
        ImGui.Spacing();
        DrawStrobe(reading.HasPitch && !reading.Held && reading.Refined, cents, dt);
        ImGui.Spacing();
        if (!S.Chromatic) DrawStrings(tuning, stringIndex, reading.HasPitch);
    }

    private void DrawControls()
    {
        var tuning = CurrentTuning;
        ImGui.SetNextItemWidth(320);
        if (ImGui.BeginCombo("Tuning", $"{tuning.Name} ({tuning.Describe(tuning.PrefersFlats)})"))
        {
            foreach (var group in AllTunings(S).GroupBy(t => t.IsCustom ? "Custom" : t.Instrument.ToString()))
            {
                ImGui.SeparatorText(group.Key);
                foreach (var t in group)
                {
                    ImGui.PushID(t.Id);
                    if (ImGui.Selectable($"{t.Name}  ({t.Describe(t.PrefersFlats)})", t.Id == tuning.Id))
                    {
                        _lockedString = null;
                        _change(S with { TuningId = t.Id });
                    }
                    ImGui.PopID();
                }
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.Button("New custom...")) _editor = new CustomTuningEditor(tuning);
        if (tuning.IsCustom)
        {
            ImGui.SameLine();
            if (ImGui.Button("Edit")) _editor = new CustomTuningEditor(tuning, editing: true);
            ImGui.SameLine();
            if (ImGui.Button("Delete"))
                _change(S with { CustomTunings = [.. S.CustomTunings.Where(c => c.Name != tuning.Name)], TuningId = TuningPresets.Default.Id });
        }

        var chromatic = S.Chromatic;
        if (ImGui.Checkbox("Chromatic", ref chromatic)) _change(S with { Chromatic = chromatic });
        ImGui.SameLine();
        var mute = S.TunerMutesOutput;
        if (ImGui.Checkbox("Mute output while tuning", ref mute))
        {
            _change(S with { TunerMutesOutput = mute });
            _engine.SetParam(ParamId.Mute, 0, mute || S.Mute ? 1 : 0);
        }
        if (S.Inputs.Count > 1)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110);
            if (ImGui.BeginCombo("Input", $"Input {S.TunerInput + 1}"))
            {
                for (var k = 0; k < S.Inputs.Count; k++)
                    if (ImGui.Selectable($"Input {k + 1}", k == S.TunerInput)) _change(S with { TunerInput = k });
                ImGui.EndCombo();
            }
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(170);
        var a4 = S.ReferenceA;
        if (ImGui.SliderFloat("A4", ref a4, 430f, 450f, "%.1f Hz")) _change(S with { ReferenceA = MathF.Round(a4, 1) });
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Reference pitch. Ctrl+click to type a value.");
        ImGui.SameLine();
        if (ImGui.SmallButton("440")) _change(S with { ReferenceA = 440f });

        if (_editor is not null && !_editor.Draw(S, out var result))
        {
            if (result is { } saved)
            {
                var others = S.CustomTunings.Where(c => c.Name != saved.Name && c.Name != _editor.OriginalName);
                _change(S with { CustomTunings = [.. others, saved], TuningId = saved.ToTuning()!.Id });
                _lockedString = null;
            }
            _editor = null;
        }
    }

    private void DrawReadout(TunerReading reading, int targetMidi, int? stringIndex, Tuning tuning, double cents)
    {
        var flats = !S.Chromatic && tuning.PrefersFlats;
        var color = !reading.HasPitch || reading.Held ? Dim : Math.Abs(cents) <= InTuneCents ? Green : Math.Abs(cents) <= 5 ? Yellow : Red;

        ImGui.SetWindowFontScale(4f);
        ImGui.TextColored(color, reading.HasPitch ? Notes.PitchClass(targetMidi, flats) : "--");
        ImGui.SetWindowFontScale(1f);
        ImGui.SameLine();
        ImGui.BeginGroup();
        if (reading.HasPitch)
        {
            var target = Notes.Name(targetMidi, flats) + (stringIndex is { } i ? $"  -  string {tuning.StringCount - i} of {tuning.StringCount}" : "");
            ImGui.TextColored(color, target);
            ImGui.SetWindowFontScale(2f);
            ImGui.TextColored(color, $"{cents:+0.0;-0.0;0.0} cents");
            ImGui.SetWindowFontScale(1f);
            ImGui.TextDisabled($"{reading.Frequency:F2} Hz{(reading.Refined ? "" : "  (settling)")}{(reading.Held ? "  (held)" : "")}");
        }
        else
        {
            ImGui.TextDisabled("Play a single string.");
            var rms = reading.Rms;
            if (rms > 0 && rms < 0.003) ImGui.TextDisabled("Signal is very quiet: check the cable and the guitar's volume knob.");
        }
        ImGui.EndGroup();
    }

    /// <summary>Needle on a ±50 cent scale. Green zone ±1 cent.</summary>
    private static void DrawNeedle(bool active, double cents)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 56;
        float X(double c) => pos.X + (float)(width * (Math.Clamp(c, -50, 50) + 50) / 100);
        uint U(Vector4 v) => ImGui.GetColorU32(v);

        draw.AddRectFilled(pos, pos + new Vector2(width, height), U(new Vector4(0.13f, 0.13f, 0.15f, 1)), 4);
        draw.AddRectFilled(new Vector2(X(-InTuneCents), pos.Y), new Vector2(X(InTuneCents), pos.Y + height), U(Green with { W = 0.25f }));
        for (var c = -50; c <= 50; c += 5)
        {
            var len = c % 25 == 0 ? 18 : c % 10 == 0 ? 12 : 7;
            draw.AddLine(new Vector2(X(c), pos.Y + height - len), new Vector2(X(c), pos.Y + height), U(Dim), c == 0 ? 2 : 1);
            if (c % 25 == 0)
            {
                var label = c == 0 ? "0" : $"{c:+0;-0}";
                var textWidth = ImGui.CalcTextSize(label).X;
                var x = Math.Clamp(X(c) - textWidth / 2, pos.X + 4, pos.X + width - textWidth - 4);
                draw.AddText(new Vector2(x, pos.Y + 4), U(Dim), label);
            }
        }
        if (active)
        {
            var color = Math.Abs(cents) <= InTuneCents ? Green : Math.Abs(cents) <= 5 ? Yellow : Red;
            var x = X(cents);
            draw.AddLine(new Vector2(x, pos.Y + 2), new Vector2(x, pos.Y + height - 2), U(color), 4);
            if (Math.Abs(cents) > 50) draw.AddText(new Vector2(cents < 0 ? pos.X + 6 : pos.X + width - 60, pos.Y + height - 34), U(color), cents < 0 ? "<< flat" : "sharp >>");
        }
        ImGui.Dummy(new Vector2(width, height));
    }

    /// <summary>
    /// Strobe: stripes drift right when sharp and left when flat, at a speed proportional to the error,
    /// and stand still when in tune. Fine tuning to a fraction of a cent is done by stopping the drift.
    /// </summary>
    private void DrawStrobe(bool active, double cents, double dt)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        const float height = 40, stripe = 24;
        if (active) _strobePhase = (_strobePhase + Math.Clamp(cents, -50, 50) * 12 * dt) % (2 * stripe);
        if (_strobePhase < 0) _strobePhase += 2 * stripe;

        draw.PushClipRect(pos, pos + new Vector2(width, height), true);
        draw.AddRectFilled(pos, pos + new Vector2(width, height), ImGui.GetColorU32(new Vector4(0.13f, 0.13f, 0.15f, 1)), 4);
        var color = active ? (Math.Abs(cents) <= InTuneCents ? Green : Yellow) : Dim with { W = 0.15f };
        for (var x = pos.X - 2 * stripe + (float)_strobePhase; x < pos.X + width; x += 2 * stripe)
            draw.AddRectFilled(new Vector2(x, pos.Y), new Vector2(x + stripe, pos.Y + height), ImGui.GetColorU32(color with { W = color.W * 0.8f }));
        draw.PopClipRect();
        ImGui.Dummy(new Vector2(width, height));
        ImGui.TextDisabled(active ? "Strobe: tune until the stripes stand still." : "Strobe starts once the note is steady.");
    }

    /// <summary>String buttons, lowest string on the left. Click to lock the target string; click again for auto.</summary>
    private void DrawStrings(Tuning tuning, int? detected, bool hasPitch)
    {
        ImGui.Text(_lockedString is null ? "Strings (auto):" : "Strings (locked, click again for auto):");
        for (var i = 0; i < tuning.StringCount; i++)
        {
            if (i > 0) ImGui.SameLine();
            var highlighted = _lockedString == i || (_lockedString is null && hasPitch && detected == i);
            if (highlighted) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.25f, 0.55f, 0.35f, 1));
            if (ImGui.Button($"{Notes.Name(tuning.Strings[i], tuning.PrefersFlats)}##s{i}", new Vector2(64, 36)))
                _lockedString = _lockedString == i ? null : i;
            if (highlighted) ImGui.PopStyleColor();
        }
    }

    public void Dispose() => Listen(false);
}

/// <summary>Modal editor for a custom tuning (any instrument, 4–8 strings).</summary>
internal sealed class CustomTuningEditor
{
    private static readonly int LowestNote = Notes.Parse("A0"), HighestNote = Notes.Parse("E5");
    private string _name;
    private Instrument _instrument;
    private readonly List<int> _strings;
    private bool _opened;

    public CustomTuningEditor(Tuning start, bool editing = false)
    {
        _name = editing ? start.Name : $"My {start.Name}";
        OriginalName = editing ? start.Name : null;
        _instrument = start.Instrument;
        _strings = [.. start.Strings];
    }

    public string? OriginalName { get; }

    /// <summary>Returns false when the editor closed; <paramref name="result"/> is set if the user saved.</summary>
    public bool Draw(Settings settings, out CustomTuningData? result)
    {
        result = null;
        const string id = "Custom tuning";
        if (!_opened) { ImGui.OpenPopup(id); _opened = true; }
        var open = true;
        if (!ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.AlwaysAutoResize)) return false;

        ImGui.InputText("Name", ref _name, 64);
        var instrument = (int)_instrument;
        if (ImGui.Combo("Instrument", ref instrument, "Guitar\0Bass\0")) _instrument = (Instrument)instrument;
        var count = _strings.Count;
        if (ImGui.SliderInt("Strings", ref count, 4, 8))
        {
            while (_strings.Count < count) _strings.Insert(0, Math.Max(LowestNote, _strings[0] - 5)); // new low string a fourth down
            while (_strings.Count > count) _strings.RemoveAt(0);
        }
        ImGui.TextDisabled("Lowest string first:");
        for (var i = 0; i < _strings.Count; i++)
        {
            ImGui.SetNextItemWidth(90);
            if (ImGui.BeginCombo($"String {_strings.Count - i}##n{i}", Notes.Name(_strings[i])))
            {
                for (var m = LowestNote; m <= HighestNote; m++)
                    if (ImGui.Selectable(Notes.Name(m), m == _strings[i])) _strings[i] = m;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton($"-##d{i}")) _strings[i] = Math.Max(LowestNote, _strings[i] - 1);
            ImGui.SameLine();
            if (ImGui.SmallButton($"+##u{i}")) _strings[i] = Math.Min(HighestNote, _strings[i] + 1);
        }

        var name = _name.Trim();
        var clash = name != OriginalName && settings.CustomTunings.Any(c => c.Name == name);
        var valid = name.Length > 0 && !clash;
        if (clash) ImGui.TextColored(new Vector4(1, 0.5f, 0.4f, 1), "A custom tuning with this name exists.");
        ImGui.BeginDisabled(!valid);
        if (ImGui.Button("Save"))
        {
            result = new CustomTuningData(name, _instrument, string.Join(' ', _strings.Select(n => Notes.Name(n))));
            open = false;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) open = false;
        if (!open) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return open;
    }
}
