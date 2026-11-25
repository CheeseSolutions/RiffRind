using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// A CLAP/VST3 block's parameters as a list, for plugins without a window of their own or with too many controls to
/// be a pedal (opened from its box on the Studio's pedalboard). Long lists show what the search finds.
/// </summary>
internal sealed class PluginParamsScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly ToneEditor _edit;
    private readonly string _block;
    private readonly string _openEditor, _closeEditor;
    private readonly TextBuffer _filter = new(64);
    private NativeInstance? _seen;
    private NativeParamInfo[]? _paramsSeen;
    private string _filterSeen = "\0";
    private readonly List<NativeParamInfo> _shown = [];
    private readonly Dictionary<int, string[]> _choices = [];
    private double[] _values = [];
    private string?[] _texts = [];
    private int _visible;

    /// <param name="tone">The tone in the library.</param>
    /// <param name="block">The block's id in the tone's chain.</param>
    public PluginParamsScreen(ShellContext shell, string tone, string block)
    {
        _shell = shell;
        var app = shell.App;
        _edit = new ToneEditor(app.Tones, app.Engine.Engine, app.Paths) { Name = tone };
        _block = block;
        _openEditor = $"{shell.T("tone.editor.open")}##editor";
        _closeEditor = $"{shell.T("tone.editor.close")}##editor";
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true;
        App.Tones.Audition(_edit.Name);
        var chain = _edit.Chain;
        var index = chain.Blocks.FindIndex(b => b.Id == _block);
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        var block = index >= 0 ? chain.Blocks[index] : null;
        var instance = block is null ? null : _edit.NativeOf(block);
        ui.Label(block is null ? "" : _edit.TitleOf(block), TextStyle.Title);
        if (instance is null)
        {
            ui.Label(T(App.Tones.Chains.Native.Catalog.Scanning ? "tone.native.scanning" : "tone.plugin.missing"), dim: true);
            ui.EndPanel();
            ui.HintBar(Hints);
            if (active && ui.Back()) _shell.Screens.Pop();
            return;
        }
        var native = App.Tones.Chains.Native;
        ui.Label(instance.Vendor, TextStyle.Small, dim: true);
        if (instance.Fault is { } fault) ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), fault, ui.Theme.Bad, TextStyle.Small);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(!instance.HasGui);
        if (ui.Button(instance.GuiOpen ? _closeEditor : _openEditor))
        {
            if (instance.GuiOpen) native.CloseEditor(instance);
            else App.Tones.Message = native.OpenEditor(instance);
        }
        ui.EndDisabled();
        if (ui.Button(T("tone.block.defaults"))) _edit.ResetParams(index);
        ui.EndRow();
        if (_visible > 16 && ReferenceEquals(instance, _seen)) ui.TextField(T("songs.search"), _filter);
        Refresh(instance);
        ui.BeginScroll("params", ui.Remaining);
        ui.FocusByDefault();
        for (var k = 0; k < _shown.Count; k++)
        {
            ui.PushId(_shown[k].Index);
            DrawParam(ui, native, instance, k);
            ui.PopId();
        }
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void Refresh(NativeInstance instance)
    {
        var filterSame = _filter.Span.SequenceEqual(_filterSeen);
        if (ReferenceEquals(instance, _seen) && ReferenceEquals(instance.Params, _paramsSeen) && filterSame) return;
        if (!ReferenceEquals(instance, _seen)) _filter.Set("");
        _seen = instance;
        _paramsSeen = instance.Params;
        _filterSeen = _filter.ToString();
        _choices.Clear();
        _shown.Clear();
        _visible = 0;
        foreach (var p in instance.Params)
        {
            if (p.Hidden) continue;
            _visible++;
            // A long list shows what the search finds, 40 at most.
            if (_shown.Count < 40 && (_filterSeen.Length == 0 || p.Name.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase))) _shown.Add(p);
        }
        _values = new double[_shown.Count];
        _texts = new string?[_shown.Count];
    }

    private void DrawParam(Ui.Ui ui, NativeHost native, NativeInstance instance, int k)
    {
        var p = _shown[k];
        var value = native.GetParam(instance, p.Index);
        if (_texts[k] is null || value != _values[k])
        {
            _values[k] = value;
            _texts[k] = native.ParamText(instance, p.Index, value);
        }
        var text = _texts[k]!;
        if (p.ReadOnly)
        {
            var row = ui.Reserve(ui.Theme.SmallSize * 1.6f);
            ui.TextIn(row with { W = row.W * 0.5f }, p.Name, ui.Theme.TextDim, TextStyle.Small);
            ui.TextIn(new RectF(row.X + row.W * 0.5f, row.Y, row.W * 0.5f, row.H), text, ui.Theme.TextDim, TextStyle.Small, Align.Right);
            return;
        }
        var range = p.Max - p.Min;
        if (range <= 0) return;
        var steps = p.Stepped ? (int)Math.Round(range) : p.Steps;
        if (steps is > 0 and <= 32)
        {
            if (!_choices.TryGetValue(p.Index, out var options))
            {
                options = new string[steps + 1];
                for (var c = 0; c <= steps; c++) options[c] = native.ParamText(instance, p.Index, p.Min + c * range / steps);
                _choices[p.Index] = options;
            }
            var choice = Math.Clamp((int)Math.Round((value - p.Min) / range * steps), 0, steps);
            if (ui.Choice(p.Name, ref choice, options)) native.SetParam(instance, p.Index, p.Min + choice * range / steps);
            return;
        }
        var v = (float)value;
        if (ui.Slider(p.Name, ref v, (float)p.Min, (float)p.Max, (float)range / 1000, (float)range / 50, text)) native.SetParam(instance, p.Index, v);
    }
}
