using System.Numerics;
using Fretbuzz.Dsp;
using Fretbuzz.Engine;
using ImGuiNET;

namespace Fretbuzz.App;

/// <summary>
/// The effect chain of each input: add, remove, reorder, bypass, edit parameters, load and save presets.
/// Structural edits rebuild the engine's chain (unchanged blocks keep their state); knob moves and bypass
/// go straight to the running block.
/// </summary>
internal sealed class PedalboardPanel
{
    private readonly IEngine _engine;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly PresetStore _presets = new(PresetStore.DefaultDirectory);
    private int _input;
    private string _presetName = "";
    private string? _message;

    public PedalboardPanel(IEngine engine, Func<Settings> settings, Action<Settings> change)
    {
        _engine = engine;
        _settings = settings;
        _change = change;
        _message = _presets.Refresh();
    }

    private Settings S => _settings();

    /// <summary>Sends every input's chain to the engine (start-up).</summary>
    public void ApplyAll()
    {
        for (var k = 0; k < Fretbuzz.Audio.EngineAbi.MaxInputs; k++) Apply(k, k < S.Inputs.Count ? S.Inputs[k].Effects : new ChainSpec());
    }

    private void Apply(int input, ChainSpec chain)
    {
        var error = _engine.SetChain(input, chain.ToJson());
        if (error is not null) _message = error;
    }

    /// <summary>Stores a structurally changed chain and rebuilds it in the engine.</summary>
    private void Replace(ChainSpec chain)
    {
        _message = null;
        _change(S.WithInput(_input, S.Inputs[_input] with { Chain = chain }));
        Apply(_input, chain);
    }

    /// <summary>Stores a changed value without rebuilding (the engine got it directly).</summary>
    private void Store(ChainSpec chain) => _change(S.WithInput(_input, S.Inputs[_input] with { Chain = chain }));

    private static ChainSpec Clone(ChainSpec chain) => new()
    {
        Blocks = [.. chain.Blocks.Select(b => b with { Params = new Dictionary<string, float>(b.Params) })],
    };

    /// <summary>The block's index in the engine's chain, which skips unknown types.</summary>
    private static int EngineIndex(ChainSpec chain, int index) =>
        chain.Blocks.Take(index).Count(b => EffectCatalog.Find(b.Type) is not null);

    private static string NewId(ChainSpec chain, string type)
    {
        for (var n = 1; ; n++)
        {
            var id = $"{type}{n}";
            if (chain.Blocks.All(b => b.Id != id)) return id;
        }
    }

    public void Draw()
    {
        _input = Math.Clamp(_input, 0, S.Inputs.Count - 1);
        if (S.Inputs.Count > 1)
        {
            ImGui.SetNextItemWidth(160);
            if (ImGui.BeginCombo("Input", $"Input {_input + 1}"))
            {
                for (var k = 0; k < S.Inputs.Count; k++)
                    if (ImGui.Selectable($"Input {k + 1}", k == _input)) _input = k;
                ImGui.EndCombo();
            }
        }

        var chain = S.Inputs[_input].Effects;
        DrawPresets(chain);
        if (_message is not null) ImGui.TextColored(new Vector4(1, 0.7f, 0.2f, 1), _message);

        ImGui.SeparatorText("Chain");
        if (chain.Blocks.Count == 0) ImGui.TextDisabled("Empty: the input passes through unchanged. Add an effect below.");
        for (var i = 0; i < chain.Blocks.Count; i++)
        {
            ImGui.PushID(chain.Blocks[i].Id + "#" + i);
            var done = DrawBlock(chain, i);
            ImGui.PopID();
            if (done) break; // the chain changed structurally; draw the new one next frame
        }

        ImGui.Spacing();
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("##add", "Add effect..."))
        {
            foreach (var group in EffectCatalog.All.GroupBy(e => e.Category))
            {
                ImGui.SeparatorText(group.Key);
                foreach (var info in group)
                    if (ImGui.Selectable(info.Name))
                    {
                        var next = Clone(chain);
                        next.Blocks.Add(new BlockSpec { Id = NewId(chain, info.Type), Type = info.Type });
                        Replace(next);
                    }
            }
            ImGui.EndCombo();
        }
    }

    /// <summary>Returns true when the chain was changed structurally.</summary>
    private bool DrawBlock(ChainSpec chain, int index)
    {
        var block = chain.Blocks[index];
        var info = EffectCatalog.Find(block.Type);
        if (info is null)
        {
            ImGui.TextDisabled($"Unknown effect \"{block.Type}\" (ignored)");
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove")) { var n = Clone(chain); n.Blocks.RemoveAt(index); Replace(n); return true; }
            return false;
        }

        var enabled = block.Enabled;
        if (ImGui.Checkbox("##on", ref enabled))
        {
            _engine.SetBlockEnabled(_input, EngineIndex(chain, index), enabled);
            var next = Clone(chain);
            next.Blocks[index] = next.Blocks[index] with { Enabled = enabled };
            Store(next);
        }
        ImGui.SameLine();
        var open = ImGui.CollapsingHeader($"{index + 1}. {info.Name}###header", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.AllowOverlap);
        var right = ImGui.GetWindowContentRegionMax().X;
        ImGui.SameLine(right - 90);
        if (ImGui.ArrowButton("up", ImGuiDir.Up) && index > 0) { Move(chain, index, index - 1); return true; }
        ImGui.SameLine();
        if (ImGui.ArrowButton("down", ImGuiDir.Down) && index < chain.Blocks.Count - 1) { Move(chain, index, index + 1); return true; }
        ImGui.SameLine();
        if (ImGui.SmallButton("X")) { var n = Clone(chain); n.Blocks.RemoveAt(index); Replace(n); return true; }
        if (!open) return false;

        ImGui.Indent();
        if (!enabled) ImGui.BeginDisabled();
        for (var p = 0; p < info.Params.Length; p++)
        {
            var param = info.Params[p];
            var value = block.Params.TryGetValue(param.Id, out var v) ? param.Clamp(v) : param.Default;
            if (!DrawParam(param, ref value)) continue;
            _engine.SetBlockParam(_input, EngineIndex(chain, index), p, value);
            var next = Clone(chain);
            next.Blocks[index].Params[param.Id] = value;
            Store(next);
        }
        if (!enabled) ImGui.EndDisabled();
        if (ImGui.SmallButton("Defaults"))
        {
            var next = Clone(chain);
            next.Blocks[index].Params.Clear();
            for (var p = 0; p < info.Params.Length; p++) _engine.SetBlockParam(_input, EngineIndex(chain, index), p, info.Params[p].Default);
            Store(next);
        }
        ImGui.Unindent();
        return false;
    }

    private void Move(ChainSpec chain, int from, int to)
    {
        var next = Clone(chain);
        var block = next.Blocks[from];
        next.Blocks.RemoveAt(from);
        next.Blocks.Insert(to, block);
        Replace(next);
    }

    private static bool DrawParam(ParamInfo param, ref float value)
    {
        ImGui.SetNextItemWidth(260);
        switch (param.Curve)
        {
            case ParamCurve.Toggle:
            {
                var on = value >= 0.5f;
                if (!ImGui.Checkbox(param.Name, ref on)) return false;
                value = on ? 1 : 0;
                return true;
            }
            case ParamCurve.Choice:
            {
                var current = (int)MathF.Round(value);
                var changed = false;
                if (ImGui.BeginCombo(param.Name, param.Choices![Math.Clamp(current, 0, param.Choices.Length - 1)]))
                {
                    for (var c = 0; c < param.Choices.Length; c++)
                        if (ImGui.Selectable(param.Choices[c], c == current)) { value = c; changed = true; }
                    ImGui.EndCombo();
                }
                return changed;
            }
            default:
            {
                var format = (param.Max - param.Min) >= 100 ? "%.0f" : (param.Max - param.Min) >= 10 ? "%.1f" : "%.2f";
                if (param.Unit.Length > 0) format += param.Unit == "%" ? " %%" : " " + param.Unit;
                var flags = param.Curve == ParamCurve.Log ? ImGuiSliderFlags.Logarithmic : ImGuiSliderFlags.None;
                return ImGui.SliderFloat(param.Name, ref value, param.Min, param.Max, format, flags | ImGuiSliderFlags.AlwaysClamp);
            }
        }
    }

    private void DrawPresets(ChainSpec chain)
    {
        ImGui.SetNextItemWidth(220);
        if (ImGui.BeginCombo("Preset", "Load preset..."))
        {
            ImGui.SeparatorText("Factory");
            foreach (var preset in PresetStore.Factory)
                if (ImGui.Selectable(preset.Name)) Load(preset);
            if (_presets.User.Count > 0)
            {
                ImGui.SeparatorText("Yours");
                foreach (var preset in _presets.User)
                    if (ImGui.Selectable(preset.Name)) Load(preset);
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(160);
        ImGui.InputTextWithHint("##name", "preset name", ref _presetName, 64);
        ImGui.SameLine();
        var name = _presetName.Trim();
        if (name.Length == 0) ImGui.BeginDisabled();
        if (ImGui.Button("Save"))
        {
            try
            {
                _presets.Save(new Preset(name, Clone(chain)));
                _message = $"Saved \"{name}\".";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _message = $"Could not save: {e.Message}"; }
        }
        var exists = _presets.User.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        ImGui.SameLine();
        if (!exists && name.Length > 0) ImGui.BeginDisabled();
        if (ImGui.Button("Delete"))
        {
            try
            {
                _presets.Delete(name);
                _message = $"Deleted \"{name}\".";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _message = $"Could not delete: {e.Message}"; }
        }
        if (!exists && name.Length > 0) ImGui.EndDisabled();
        if (name.Length == 0) ImGui.EndDisabled();
    }

    private void Load(Preset preset)
    {
        _presetName = preset.Name;
        Replace(Clone(preset.Chain));
        _message = $"Loaded \"{preset.Name}\".";
    }
}
