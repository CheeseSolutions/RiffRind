using System.Numerics;
using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Dsp.Effects;
using RiffRind.Plugins;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Panels;

/// <summary>
/// A tone's chain drawn as a pedalboard (docs/flows.md, Studio): the blocks in signal order from IN to OUT, joined by
/// cables, wrapping into rows. An effect is a pedal with knobs, selectors and a footswitch; an amp model and a cabinet
/// IR are heads with their file as a dropdown; a CLAP/VST3 plugin is a box that opens its own window (and its
/// parameter list). Above every pedal: move left, move right, back to defaults, remove.
/// </summary>
internal sealed class Pedalboard
{
    private const float KnobW = 74, KnobH = 84, SelectorH = 56, Strip = 30, Pad = 10, NameH = 34, SwitchH = 76;
    private const float Jack = 56, PedalGap = 56, RowGap = 44, MinWidth = 164, HeadWidth = 250;
    /// <summary>Where a C# plugin runs, in <see cref="BridgeMode"/>'s order.</summary>
    private readonly string[] _pluginModes;
    private bool Developer => _shell.App.Settings.Machine.DeveloperTools;

    private enum Kind { Effect, Head, Native, Missing }

    /// <summary>What a block shows, worked out when the chain changes.</summary>
    private sealed class Pedal
    {
        public Kind Kind;
        public string Title = "", File = "";
        public EffectInfo? Info;
        public int[] Knobs = [], Selectors = [];
        public string[]?[] Options = [];
        public int Columns = 1;
        /// <summary>What the enclosure is coloured by (<see cref="Theme.EffectColor"/>).</summary>
        public string Type = "";
        public string? Family;
        public float W, H, X, Y;
        public int Row;
    }

    private readonly ShellContext _shell;
    private readonly ToneEditor _edit;
    private readonly string[] _onOff;
    private readonly string _openEditor, _closeEditor, _params, _rename, _folder, _reset;
    private readonly TextBuffer _shownAs = new(96);
    private Pedal[] _pedals = [];
    private readonly List<float> _rows = [];
    private ChainSpec? _chainSeen;
    private float _retitle;
    private string? _renaming;
    private bool _renameFocus;

    public Pedalboard(ShellContext shell, ToneEditor edit)
    {
        _shell = shell;
        _edit = edit;
        _onOff = [shell.T("ui.off"), shell.T("ui.on")];
        _pluginModes = [shell.T("tone.plugin.mode.thread"), shell.T("tone.plugin.mode.callback")];
        _openEditor = $"{shell.T("tone.editor.short")}###editor";
        _closeEditor = $"{shell.T("tone.editor.close.short")}###editor";
        _params = $"{shell.T("tone.params")}##params";
        _rename = $"{shell.T("studio.rename")}##rename";
        _folder = $"{shell.T("tone.folder.short")}##folder";
        _reset = $"{shell.T("tone.block.reset")}##reset";
    }

    private AppHost App => _shell.App;
    private string T(string key, params (string Name, object Value)[] args) => _shell.T(key, args);

    /// <summary>Draws the board into the rest of the current column (it scrolls when the pedals don't fit).</summary>
    public void Draw(Gui ui)
    {
        // Ctrl+Z takes the last change to the board back, Ctrl+Y or Ctrl+Shift+Z does it again (a text field has its own).
        if (!ui.WantsText)
        {
            var back = ui.Input.KeyPressed(Key.Z, KeyPress.Command);
            var again = ui.Input.KeyPressed(Key.Y, KeyPress.Command) || ui.Input.KeyPressed(Key.Z, KeyPress.Command | KeyMods.Shift);
            if (back) ui.Toast(T(_edit.Undo() ? "tone.undo.done" : "tone.undo.none"), ToastKind.Info, 2);
            else if (again) ui.Toast(T(_edit.Redo() ? "tone.redo.done" : "tone.redo.none"), ToastKind.Info, 2);
        }
        var chain = _edit.Chain;
        if (!ReferenceEquals(chain, _chainSeen) || (_retitle += _shell.Dt) > 1) Retitle(chain);
        var theme = ui.Theme;
        ui.BeginScroll("board", ui.Remaining);
        var width = ui.Reserve(0).W; // the scroll area's width
        ui.Space(-theme.Gap);
        var height = Layout(width);
        var origin = ui.Reserve(height + 8);
        DrawCables(ui, origin, width);
        DrawInserts(ui, origin, width);
        for (var i = 0; i < _pedals.Length; i++)
        {
            var p = _pedals[i];
            var block = chain.Blocks[i];
            ui.PushId(block.Id);
            var at = new RectF(origin.X + p.X, origin.Y + p.Y, p.W, p.H);
            if (DrawStrip(ui, new RectF(at.X, at.Y, at.W, Strip - 6), chain, i))
            {
                ui.PopId();
                break; // the chain is another one now: the pedals come next frame
            }
            DrawPedal(ui, at with { Y = at.Y + Strip, H = at.H - Strip }, block, i, p);
            ui.PopId();
        }
        DrawPlugs(ui, origin);
        ui.EndScroll();
    }

    // ---- Layout ----------------------------------------------------------------------------------------------------

    private void Retitle(ChainSpec chain)
    {
        _chainSeen = chain;
        _retitle = 0;
        var n = chain.Blocks.Count;
        if (_pedals.Length != n) _pedals = [.. Enumerable.Range(0, n).Select(_ => new Pedal())];
        for (var i = 0; i < n; i++)
        {
            var block = chain.Blocks[i];
            var p = _pedals[i];
            var info = _edit.InfoOf(block);
            p.Info = info;
            p.Kind = block.Type == BlockTypes.Native ? (_edit.NativeOf(block) is null ? Kind.Missing : Kind.Native)
                : info is null ? Kind.Missing
                : info.Resource != ResourceKind.None ? Kind.Head : Kind.Effect;
            p.Title = _edit.TitleOf(block);
            p.File = info is { Resource: not ResourceKind.None }
                ? $"{(block.Resource is null ? T(info.Resource == ResourceKind.NamModel ? "tone.model.pick" : "tone.ir.pick") : App.Resources.Name(block.Resource))}  ▾###file"
                : "";
            p.Type = block.Type;
            p.Family = info?.Category;
            if (info is null)
            {
                p.Knobs = p.Selectors = [];
                p.Options = [];
                continue;
            }
            p.Knobs = [.. Enumerable.Range(0, info.Params.Length).Where(k => !info.Params[k].IsDiscrete)];
            p.Selectors = [.. Enumerable.Range(0, info.Params.Length).Where(k => info.Params[k].IsDiscrete)];
            p.Options = [.. info.Params.Select(q => q.Curve == ParamCurve.Toggle ? _onOff : q.Choices)];
            p.Columns = p.Knobs.Length switch { <= 3 => Math.Max(1, p.Knobs.Length), 4 => 2, 7 or 8 => 4, _ => 3 };
        }
    }

    /// <summary>The pedals in signal order.</summary>
    private int Count => _pedals.Length;
    private Pedal Item(int k) => _pedals[k];

    /// <summary>Each item's size, then its place: left to right, a new row when it would pass the edge. Returns the height.</summary>
    private float Layout(float width)
    {
        _rows.Clear();
        float x = Jack, y = 0, rowH = 0;
        for (var k = 0; k < Count; k++)
        {
            var p = Item(k);
            Measure(p);
            if (x > Jack && x + p.W + Jack > width)
            {
                _rows.Add(rowH);
                y += rowH + RowGap;
                x = Jack;
                rowH = 0;
            }
            p.X = x;
            p.Y = y;
            p.Row = _rows.Count;
            x += p.W + PedalGap;
            rowH = Math.Max(rowH, p.H);
        }
        _rows.Add(rowH);
        return y + rowH + (_pedals.Length == 0 ? 40 : 0);
    }

    private static void Measure(Pedal p)
    {
        var knobRows = (p.Knobs.Length + p.Columns - 1) / p.Columns;
        switch (p.Kind)
        {
            case Kind.Effect:
            case Kind.Head:
                {
                    var plugin = p.Info?.Type == BlockTypes.Plugin;
                    var w = Math.Max(p.Kind == Kind.Head ? HeadWidth : MinWidth, Math.Max(1, p.Columns) * KnobW + 2 * Pad);
                    var perRow = Math.Max(1, (int)((w - 2 * Pad) / KnobW));
                    var selectors = p.Selectors.Length + (plugin ? 1 : 0);
                    var h = Pad + knobRows * KnobH + (selectors + perRow - 1) / perRow * SelectorH + NameH + SwitchH;
                    if (p.Kind == Kind.Head) h += 2 * 34;
                    if (plugin) h += 3 * 20 + 34;
                    p.W = w;
                    p.H = Strip + h;
                    break;
                }
            case Kind.Native:
                p.W = 200;
                p.H = Strip + Pad + NameH + 20 + 2 * 38 + 20 + SwitchH;
                break;
            default:
                p.W = MinWidth;
                p.H = Strip + Pad + NameH + 3 * 20 + SwitchH;
                break;
        }
    }

    // ---- Cables ----------------------------------------------------------------------------------------------------

    private static float JackY(Pedal p) => p.Y + Strip + 46;

    /// <summary>The cables from the guitar through every pedal to the speaker.</summary>
    private void DrawCables(Gui ui, RectF o, float width)
    {
        // The signal comes in from the board's left edge and leaves by its right one.
        if (Count > 0)
        {
            Pedal first = Item(0), last = Item(Count - 1);
            Wire(ui, o.X, o.Y + JackY(first), o.X + first.X, o.Y + JackY(first));
            Wire(ui, o.X + last.X + last.W, o.Y + JackY(last), o.X + width, o.Y + JackY(last));
        }
        for (var k = 0; k + 1 < Count; k++)
        {
            var a = Item(k);
            var b = Item(k + 1);
            float ya = o.Y + JackY(a), yb = o.Y + JackY(b), ax = o.X + a.X + a.W, bx = o.X + b.X;
            if (a.Row == b.Row)
            {
                Wire(ui, ax, ya, bx, ya);
                continue;
            }
            // Round the end of the row and back to the start of the next one, between the rows.
            float right = o.X + width - 14, left = o.X + 14;
            var between = o.Y + a.Y + _rows[a.Row] + RowGap / 2;
            Wire(ui, ax, ya, right, ya);
            Wire(ui, right, ya, right, between);
            Wire(ui, left, between, right, between);
            Wire(ui, left, between, left, yb);
            Wire(ui, left, yb, bx, yb);
        }
        if (_pedals.Length == 0)
        {
            var small = ui.Theme.SmallSize * 1.3f;
            ui.TextIn(new RectF(o.X, o.Y + _rows[0] + 12, width, small * 1.4f), T("tone.board.empty"), ui.Theme.TextDim, TextStyle.Body, Align.Center);
        }
    }

    /// <summary>
    /// A plus on every cable: where the signal comes in, between two pedals (in the middle of the run back when the
    /// next one starts a new row) and where it leaves. It opens the effects; the one picked goes in right there.
    /// </summary>
    private void DrawInserts(Gui ui, RectF o, float width)
    {
        if (Count == 0)
        {
            Insert(ui, 0, o.X + width / 2, o.Y + _rows[0] - InsertSize);
            return;
        }
        for (var k = 0; k <= Count; k++)
        {
            float x, y;
            if (k == 0) (x, y) = (o.X + Item(0).X / 2, o.Y + JackY(Item(0)));
            else if (k == Count) (x, y) = (o.X + Item(k - 1).X + Item(k - 1).W + PedalGap / 2, o.Y + JackY(Item(k - 1)));
            else if (Item(k - 1).Row == Item(k).Row) (x, y) = (o.X + (Item(k - 1).X + Item(k - 1).W + Item(k).X) / 2, o.Y + JackY(Item(k)));
            else (x, y) = (o.X + width / 2, o.Y + Item(k - 1).Y + _rows[Item(k - 1).Row] + RowGap / 2);
            Insert(ui, k, x, y);
        }
    }

    private void Insert(Gui ui, int at, float x, float y)
    {
        ui.PushId(at);
        if (ui.IconButton(new RectF(x - InsertSize / 2, y - InsertSize / 2, InsertSize, InsertSize), Icon.Plus, "insert", tip: T("tip.pedal.insert"))) OpenAdd(at);
        ui.PopId();
    }
    private const float InsertSize = 24;

    /// <summary>A straight piece of cable from (x0, y0) to (x1, y1), across or down.</summary>
    private static void Wire(Gui ui, float x0, float y0, float x1, float y1)
    {
        const float thick = 6;
        var r = ui.Px(new RectF(Math.Min(x0, x1) - thick / 2, Math.Min(y0, y1) - thick / 2, Math.Abs(x1 - x0) + thick, Math.Abs(y1 - y0) + thick));
        ui.Draw.Shadow(r, ui.Theme.Shadow, thick / 2 * ui.Unit, 6 * ui.Unit, 0, 3 * ui.Unit);
        ui.Draw.Rect(r, ui.Theme.Cable, thick / 2 * ui.Unit);
    }

    /// <summary>The plugs where the cables go in and out, over the enclosures.</summary>
    private void DrawPlugs(Gui ui, RectF o)
    {
        for (var k = 0; k < Count; k++)
        {
            var p = Item(k);
            var y = o.Y + JackY(p);
            ui.Draw.Rect(ui.Px(new RectF(o.X + p.X - 10, y - 6, 12, 12)), ui.Theme.Plug, 2 * ui.Unit);
            ui.Draw.Rect(ui.Px(new RectF(o.X + p.X + p.W - 2, y - 6, 12, 12)), ui.Theme.Plug, 2 * ui.Unit);
        }
    }

    // ---- The ends of the chain -------------------------------------------------------------------------------------


    // ---- Pedals ----------------------------------------------------------------------------------------------------

    /// <summary>The buttons over a pedal; true when the chain changed.</summary>
    private bool DrawStrip(Gui ui, RectF r, ChainSpec chain, int index)
    {
        const float small = 30, gap = 4;
        var reset = 64f;
        var total = 3 * small + reset + 3 * gap;
        var x = r.X + (r.W - total) / 2;
        ui.BeginDisabled(index == 0);
        var left = ui.IconButton(new RectF(x, r.Y, small, r.H), Icon.ChevronLeft, "left", tip: T("tip.pedal.left"));
        ui.EndDisabled();
        x += small + gap;
        ui.BeginDisabled(index == chain.Blocks.Count - 1);
        var right = ui.IconButton(new RectF(x, r.Y, small, r.H), Icon.ChevronRight, "right", tip: T("tip.pedal.right"));
        ui.EndDisabled();
        x += small + gap;
        var hasParams = _pedals[index].Info is { Params.Length: > 0 } || _pedals[index].Kind == Kind.Native;
        ui.BeginDisabled(!hasParams);
        if (ui.Button(new RectF(x, r.Y, reset, r.H), _reset, TextStyle.Small)) _edit.ResetParams(index);
        ui.EndDisabled();
        x += reset + gap;
        var remove = ui.IconButton(new RectF(x, r.Y, small, r.H), Icon.X, "remove", tip: T("tip.pedal.remove"));
        if (left) { _edit.Move(index, index - 1); return true; }
        if (right) { _edit.Move(index, index + 1); return true; }
        // (Not asked first: Ctrl+Z brings it back with its settings, and the words say so.)
        if (remove)
        {
            ui.Toast(T("tone.block.removed", ("name", _pedals[index].Title)), ToastKind.Info, 5);
            _edit.Remove(index);
            return true;
        }
        return false;
    }

    private void DrawPedal(Gui ui, RectF r, BlockSpec block, int index, Pedal p)
    {
        var on = block.Enabled;
        var theme = ui.Theme;
        var enclosure = theme.EffectColor(p.Type, p.Family);
        var color = on ? enclosure : Theme.Darker(enclosure, 0.4f);
        var radius = 10 * ui.Unit;
        // The enclosure: its shadow on the board, paint lit from above, an edge, and a line of light under the top edge.
        var box = ui.Px(r);
        ui.Draw.Shadow(box, theme.Shadow, radius, 22 * ui.Unit, 0, 10 * ui.Unit);
        ui.Draw.Gradient(box, Theme.Lighter(color, 0.1f), Theme.Darker(color, 0.22f), radius);
        ui.Draw.Border(box, p.Kind == Kind.Head ? theme.Trim with { W = on ? 0.9f : 0.4f } : Theme.Darker(color, 0.45f), MathF.Max(1, MathF.Round(1.5f * ui.Unit)), radius);
        if (p.Kind != Kind.Head)
        {
            var edge = MathF.Max(1, MathF.Round(1.5f * ui.Unit));
            ui.Draw.Line(box.X + radius, box.Y + edge * 1.5f, box.Right - radius, box.Y + edge * 1.5f, Theme.Lighter(color, 0.45f) with { W = 0.55f }, edge);
            // Four screws.
            const float screw = 7, inset = 11;
            foreach (var (sx, sy) in stackalloc[] { (r.X + inset, r.Y + inset), (r.Right - inset, r.Y + inset), (r.X + inset, r.Bottom - inset), (r.Right - inset, r.Bottom - inset) })
            {
                ui.Dot(sx, sy, screw, Theme.Darker(color, 0.5f));
                ui.Dot(sx, sy - 0.5f, screw - 2, theme.Metal with { W = on ? 0.9f : 0.5f });
            }
        }
        var y = r.Y + Pad;
        switch (p.Kind)
        {
            case Kind.Head:
                y = DrawHeadFile(ui, r, y, block, index, p);
                y = DrawControls(ui, r, y, block, index, p);
                DrawHeadBadge(ui, new RectF(r.X + Pad, y, r.W - 2 * Pad, NameH - 6), p.Title, block.Type == "cab", on);
                break;
            case Kind.Effect:
                y = DrawControls(ui, r, y, block, index, p);
                ui.TextIn(new RectF(r.X + 6, y, r.W - 12, NameH), p.Title, ui.Theme.GearText with { W = on ? 0.95f : 0.6f }, TextStyle.Heading, Align.Center);
                break;
            case Kind.Native:
                DrawNative(ui, r, y, block, p);
                break;
            default:
                ui.TextIn(new RectF(r.X + 6, y, r.W - 12, NameH), p.Title, ui.Theme.TextDim, TextStyle.Heading, Align.Center);
                var native = block.Type == BlockTypes.Native && _edit.Scanning;
                ui.TextIn(new RectF(r.X + 6, y + NameH, r.W - 12, 20), T(native ? "tone.native.scanning" : block.Type is BlockTypes.Plugin or BlockTypes.Native ? "tone.missing.plugin" : "tone.missing.effect"),
                    ui.Theme.Warn, TextStyle.Small, Align.Center);
                ui.TextIn(new RectF(r.X + 6, y + NameH + 20, r.W - 12, 20), T("tone.missing.skipped"), ui.Theme.TextDim, TextStyle.Small, Align.Center);
                break;
        }
        var foot = new RectF(r.CenterX - 36, r.Bottom - SwitchH, 72, SwitchH - 8);
        if (ui.Footswitch(foot, "footswitch", ref on, ui.Theme.Led)) _edit.SetEnabled(index, on);
    }

    /// <summary>The knobs, then the selectors (and a C# plugin's own lines); returns where the name goes.</summary>
    private float DrawControls(Gui ui, RectF r, float y, BlockSpec block, int index, Pedal p)
    {
        if (p.Info is not { } info) return y;
        var arc = ui.Theme.KnobScale;
        var gridW = p.Columns * KnobW;
        var x0 = r.X + (r.W - gridW) / 2;
        Span<char> text = stackalloc char[48];
        for (var k = 0; k < p.Knobs.Length; k++)
        {
            var param = info.Params[p.Knobs[k]];
            var cell = new RectF(x0 + k % p.Columns * KnobW, y + k / p.Columns * KnobH, KnobW, KnobH);
            var value = ToneEditor.Value(block, param);
            var range = param.Max - param.Min;
            if (range <= 0) continue;
            var log = param.Curve == ParamCurve.Log && param.Min > 0;
            var t = log ? MathF.Log(value / param.Min) / MathF.Log(param.Max / param.Min) : (value - param.Min) / range;
            var n = Format(value, range, param.Unit, text);
            ui.PushId(p.Knobs[k]);
            var rest = log ? MathF.Log(param.Default / param.Min) / MathF.Log(param.Max / param.Min) : (param.Default - param.Min) / range;
            if (ui.Knob(cell, param.Name, ref t, 0.02f, text[..n], arc, Math.Clamp(rest, 0, 1)))
                _edit.SetParam(index, p.Knobs[k], param.Clamp(log ? param.Min * MathF.Pow(param.Max / param.Min, t) : param.Min + t * range));
            ui.PopId();
        }
        y += (p.Knobs.Length + p.Columns - 1) / p.Columns * KnobH;

        var plugin = block.Type == BlockTypes.Plugin ? _edit.PluginOf(block) : null;
        var perRow = Math.Max(1, (int)((r.W - 2 * Pad) / KnobW));
        var count = p.Selectors.Length + (block.Type == BlockTypes.Plugin && Developer ? 1 : 0);
        var rowW = Math.Min(count, perRow) * KnobW;
        for (var k = 0; k < count; k++)
        {
            var cell = new RectF(r.X + (r.W - rowW) / 2 + k % perRow * KnobW, y + k / perRow * SelectorH, KnobW, SelectorH - 6);
            if (k == p.Selectors.Length)
            {
                // A C# plugin: on its own thread (one buffer later) or in the audio callback.
                var mode = plugin is null ? 0 : (int)plugin.Mode;
                ui.BeginDisabled(plugin is null);
                if (ui.Selector(cell, $"{T("tone.plugin.runs")}##mode", ref mode, _pluginModes)) _edit.SetPluginMode(index, (BridgeMode)mode);
                ui.EndDisabled();
                continue;
            }
            var param = info.Params[p.Selectors[k]];
            var options = p.Options[p.Selectors[k]];
            if (options is null || options.Length == 0) continue;
            var choice = Math.Clamp((int)MathF.Round(ToneEditor.Value(block, param)), 0, options.Length - 1);
            ui.PushId(p.Selectors[k]);
            if (ui.Selector(cell, param.Name, ref choice, options)) _edit.SetParam(index, p.Selectors[k], choice);
            ui.PopId();
        }
        y += (count + perRow - 1) / perRow * SelectorH;
        if (block.Type == BlockTypes.Plugin) y = DrawPluginStatus(ui, r, y, plugin);
        return y;
    }

    /// <summary>A value as a knob shows it: precision by the range, kHz from 1000 Hz.</summary>
    private static int Format(float value, float range, string unit, Span<char> text)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        int n;
        if (unit == "Hz" && value >= 1000)
        {
            (value / 1000).TryFormat(text, out n, "0.0", culture);
            unit = "kHz";
        }
        else
        {
            value.TryFormat(text, out n, range >= 100 ? "0" : range >= 10 ? "0.0" : "0.00", culture);
        }

        if (unit.Length > 0 && n + 1 + unit.Length <= text.Length)
        {
            if (unit[0] != ':' && unit[0] != '%') text[n++] = ' ';
            unit.CopyTo(text[n..]);
            n += unit.Length;
        }
        return n;
    }

    private float DrawPluginStatus(Gui ui, RectF r, float y, PluginInstance? instance)
    {
        var theme = ui.Theme;
        var line = new RectF(r.X + Pad, y, r.W - 2 * Pad, 20);
        if (instance is null) return y + 3 * 20 + 34;
        Span<char> text = stackalloc char[64];
        // (A developer's reading, written every frame: the words around the numbers are few enough to stay here.)
        if (Developer)
        {
            text.TryWrite($"{instance.AverageMicros:0} µs · {instance.MaxMicros:0} max · {instance.Misses} late", out var n);
            ui.TextIn(line, text[..n], ui.Theme.GearText with { W = 0.7f }, TextStyle.Small, Align.Center);
        }
        if (instance.AllocatedBytes > 0) ui.TextIn(line with { Y = y + 20 }, T("tone.plugin.allocates.short"), theme.Warn, TextStyle.Small, Align.Center);
        if (instance.Fault is { } fault)
        {
            ui.TextIn(line with { Y = y + 40 }, fault, theme.Bad, TextStyle.Small, Align.Center);
            if (ui.Button(new RectF(r.X + Pad, y + 60, r.W - 2 * Pad, 30), $"{T("tone.plugin.restart")}##restart", TextStyle.Small))
                _edit.Restart(instance);
        }
        return y + 3 * 20 + 34;
    }

    /// <summary>An amp's model or a cabinet's IR, as a dropdown, and the buttons to name it and open its folder; returns what comes next.</summary>
    private float DrawHeadFile(Gui ui, RectF r, float y, BlockSpec block, int index, Pedal p)
    {
        var kind = p.Info!.Resource;
        var row = new RectF(r.X + Pad, y, r.W - 2 * Pad, 30);
        if (_renaming == block.Id && block.Resource is { } file)
        {
            // Naming the file in place of its dropdown; done once the field loses the focus.
            ui.BeginPanel(row with { H = 40 });
            var label = $"{T("tone.shownas")}##shown";
            var field = ui.Id(label);
            if (_renameFocus) { ui.Focus = field; _renameFocus = false; }
            else if (ui.Focus != field)
            {
                _renaming = null;
            }

            if (ui.TextField(label, _shownAs))
            {
                App.Resources.Rename(file, _shownAs.ToString());
                _chainSeen = null; // the titles again
            }
            ui.EndPanel();
        }
        else if (ui.Button(row, p.File, TextStyle.Small))
        {
            OpenFiles(index, kind, block.Resource);
        }

        y += 34;
        var half = (row.W - 6) / 2;
        ui.BeginDisabled(block.Resource is null);
        if (ui.Button(new RectF(row.X, y, half, 28), _rename, TextStyle.Small) && block.Resource is { } named)
        {
            _renaming = block.Id;
            _renameFocus = true;
            _shownAs.Set(App.Resources.Name(named));
        }
        ui.EndDisabled();
        if (ui.Button(new RectF(row.X + half + 6, y, half, 28), _folder, TextStyle.Small) && FileManager.OpenFolder(_edit.Folder(kind)) is { } error) ui.Toast(error, ToastKind.Error);
        return y + 34 + 6;
    }

    /// <summary>The band where an amp has its logo and a cabinet its grille cloth.</summary>
    private static void DrawHeadBadge(Gui ui, RectF r, string title, bool cab, bool on)
    {
        if (cab)
        {
            ui.Draw.Rect(ui.Px(r), ui.Theme.GrillCloth, 4 * ui.Unit);
            for (var y = r.Y + 3; y < r.Bottom - 2; y += 5)
                ui.Draw.Rect(ui.Px(new RectF(r.X + 3, y, r.W - 6, 2)), ui.Theme.GrillWeave);
            return;
        }
        ui.TextIn(r, title, ui.Theme.Trim with { W = on ? 1 : 0.5f }, TextStyle.Heading, Align.Center);
    }

    private void DrawNative(Gui ui, RectF r, float y, BlockSpec block, Pedal p)
    {
        var instance = _edit.NativeOf(block);
        ui.TextIn(new RectF(r.X + 6, y, r.W - 12, NameH), instance?.Name ?? p.Title, ui.Theme.GearText with { W = 0.95f }, TextStyle.Heading, Align.Center);
        y += NameH;
        if (instance is null) return;
        ui.TextIn(new RectF(r.X + 6, y, r.W - 12, 20), instance.Vendor, ui.Theme.GearText with { W = 0.6f }, TextStyle.Small, Align.Center);
        y += 24;
        var button = new RectF(r.X + Pad, y, r.W - 2 * Pad, 32);
        ui.BeginDisabled(!instance.HasGui);
        if (ui.Button(button, instance.GuiOpen ? _closeEditor : _openEditor, TextStyle.Small))
        {
            if (instance.GuiOpen) _edit.CloseEditor(instance);
            else _edit.OpenEditor(instance);
        }
        ui.EndDisabled();
        if (ui.Button(button with { Y = y + 38 }, _params, TextStyle.Small)) _shell.Screens.Push(new PluginParamsScreen(_shell, _edit.Name, block.Id));
        if (instance.Fault is { } fault) ui.TextIn(new RectF(r.X + 6, y + 76, r.W - 12, 20), fault, ui.Theme.Bad, TextStyle.Small, Align.Center);
    }

    // ---- Pickers ---------------------------------------------------------------------------------------------------

    /// <summary>Adds an effect, a C# plugin or a CLAP/VST3 plugin at the end of the chain.</summary>
    /// <summary>Opens the list of effects and plugins; the one picked goes into the chain at <paramref name="at"/> (the end by default).</summary>
    public void OpenAdd(int at = ToneEditor.AtEnd)
    {
        var effects = EffectCatalog.All;
        var plugins = _edit.PluginTypes;
        var natives = _edit.NativeEffects;
        PickItem[] items =
        [
            .. effects.Select(e => new PickItem(e.Name, e.Category)),
            .. plugins.Select(p => new PickItem(p.Info.Name, T("tone.add.plugin", ("assembly", p.Assembly)))),
            .. natives.Select(p => new PickItem(p.Name, $"{p.Format.ToUpperInvariant()} · {p.Vendor}")),
        ];
        _shell.Screens.Push(new PickerScreen(_shell, T("tone.add"), items, (i, _) =>
        {
            if (i < 0) return;
            if (i < effects.Count) _edit.Add(effects[i], at);
            else if (i < effects.Count + plugins.Count) _edit.Add(plugins[i - effects.Count], at);
            else _edit.Add(natives[i - effects.Count - plugins.Count], at);
        }));
    }

    /// <summary>"Fender Twin · amp + cab · by someone" for a model; its folder otherwise.</summary>
    private string Describe(ResourceDetail d)
    {
        var kind = d.Kind == CaptureKind.Unknown ? "" : T("resource." + d.Kind.ToString().ToLowerInvariant());
        var by = d.Author.Length > 0 ? T("resource.by", ("author", d.Author)) : "";
        var parts = new[] { d.Gear, kind, by }.Where(p => p.Length > 0).ToArray();
        return parts.Length > 0 ? string.Join(" · ", parts) : d.Folder;
    }

    private void OpenFiles(int index, ResourceKind kind, string? current)
    {
        var files = _edit.Files(kind);
        var folder = _edit.Folder(kind);
        string[] extension = [ToneEditor.Extension(kind).TrimStart('.')];
        PickItem[] items =
        [
            new(T("tone.none"), files.Count == 0 ? T("tone.files.none", ("folder", folder)) : ""),
            .. files.Select(f => new PickItem(App.Resources.Name(f), Describe(App.Resources.Detail(f, folder)))),
        ];
        var block = _edit.Chain.Blocks[index].Id;
        _shell.Screens.Push(new PickerScreen(_shell, T(kind == ResourceKind.NamModel ? "tone.model" : "tone.ir"), items, (i, typed) =>
        {
            // The chain may have changed while the list showed: find the block again.
            var at = _edit.Chain.Blocks.FindIndex(b => b.Id == block);
            if (at < 0) return;
            if (i >= 0) _edit.SetResource(at, i == 0 ? null : files[i - 1]);
            else if (AppPaths.ExistingFile(typed, extension) is { } path) _edit.SetResource(at, path);
        }, typed => AppPaths.ExistingFile(typed, extension) is { } path ? new PickItem(T("tone.files.use"), path) : null, selected: current is null ? 0 : Math.Max(0, files.ToList().IndexOf(current) + 1)));
    }
}
