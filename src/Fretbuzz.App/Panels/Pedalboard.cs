using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Dsp.Effects;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Plugins;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels;

/// <summary>
/// A tone's chain drawn as a pedalboard (docs/flows.md, Studio): the blocks in signal order from IN to OUT, joined by
/// cables, wrapping into rows. An effect is a pedal with knobs, selectors and a footswitch; an amp model and a cabinet
/// IR are heads with their file as a dropdown; a CLAP/VST3 plugin is a box that opens its own window (and its
/// parameter list). Above every pedal: move left, move right, back to defaults, remove.
/// </summary>
internal sealed class Pedalboard
{
    private const float KnobW = 74, KnobH = 84, SelectorH = 56, Strip = 30, Pad = 10, NameH = 34, SwitchH = 76;
    private const float Jack = 28, PedalGap = 30, RowGap = 44, MinWidth = 164, HeadWidth = 250;
    private static readonly Vector4 Cable = new(0.03f, 0.03f, 0.035f, 1), Plug = new(0.7f, 0.71f, 0.74f, 1), Led = new(1, 0.2f, 0.16f, 1);
    private static readonly Vector4 Gold = new(0.86f, 0.72f, 0.42f, 1);
    private static readonly string[] PluginModes = ["Thread", "Callback"];

    private enum Kind { Effect, Head, Native, Missing, Guitar, Speaker }

    /// <summary>What a block shows, worked out when the chain changes.</summary>
    private sealed class Pedal
    {
        public Kind Kind;
        public string Title = "", File = "";
        public EffectInfo? Info;
        public int[] Knobs = [], Selectors = [];
        public string[]?[] Options = [];
        public int Columns = 1;
        public Vector4 Color;
        public float W, H, X, Y;
        public int Row;
    }

    private readonly ShellContext _shell;
    private readonly ToneEditor _edit;
    private readonly string[] _onOff;
    private readonly string _openEditor, _closeEditor, _params, _rename, _folder, _reset;
    private readonly TextBuffer _shownAs = new(96);
    private Pedal[] _pedals = [];
    private readonly Pedal _guitar = new() { Kind = Kind.Guitar }, _speaker = new() { Kind = Kind.Speaker };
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
        _openEditor = $"{shell.T("tone.editor.short")}##editor";
        _closeEditor = $"{shell.T("tone.editor.close.short")}##editor";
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
        var chain = _edit.Chain;
        if (!ReferenceEquals(chain, _chainSeen) || (_retitle += _shell.Dt) > 1) Retitle(chain);
        var theme = ui.Theme;
        ui.BeginScroll("board", ui.Remaining);
        var width = ui.Reserve(0).W; // the scroll area's width
        ui.Space(-theme.Gap);
        var height = Layout(width);
        var origin = ui.Reserve(height + 8);
        DrawCables(ui, origin, width);
        DrawGuitar(ui, origin);
        DrawSpeaker(ui, origin);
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
                ? $"{(block.Resource is null ? T(info.Resource == ResourceKind.NamModel ? "tone.model.pick" : "tone.ir.pick") : App.Resources.Name(block.Resource))}  ▾##file"
                : "";
            p.Color = ColorOf(block.Type, info?.Category);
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

    /// <summary>The items in signal order: the guitar, the pedals, the speaker.</summary>
    private int Count => _pedals.Length + 2;
    private Pedal Item(int k) => k == 0 ? _guitar : k <= _pedals.Length ? _pedals[k - 1] : _speaker;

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

    private void Measure(Pedal p)
    {
        var knobRows = (p.Knobs.Length + p.Columns - 1) / p.Columns;
        switch (p.Kind)
        {
            case Kind.Guitar:
                p.W = 150;
                p.H = Strip + 92;
                break;
            case Kind.Speaker:
                p.W = 120;
                p.H = Strip + 46 + 94 + 24;
                break;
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

    /// <summary>The enclosure's colour: a pedal of each kind looks like one.</summary>
    private static Vector4 ColorOf(string type, string? category) => type switch
    {
        "gate" => new(0.26f, 0.28f, 0.31f, 1),
        "compressor" => new(0.17f, 0.36f, 0.62f, 1),
        "wah" => new(0.15f, 0.15f, 0.16f, 1),
        "overdrive" => new(0.16f, 0.48f, 0.28f, 1),
        "distortion" => new(0.80f, 0.42f, 0.10f, 1),
        "fuzz" => new(0.58f, 0.14f, 0.17f, 1),
        "eq" => new(0.38f, 0.40f, 0.45f, 1),
        "chorus" => new(0.20f, 0.52f, 0.66f, 1),
        "flanger" => new(0.44f, 0.24f, 0.56f, 1),
        "phaser" => new(0.68f, 0.28f, 0.44f, 1),
        "delay" => new(0.12f, 0.44f, 0.44f, 1),
        "reverb" => new(0.20f, 0.24f, 0.50f, 1),
        "volume" => new(0.20f, 0.20f, 0.22f, 1),
        "amp" or "cab" or "ampsim" or "cabsim" => new(0.11f, 0.11f, 0.12f, 1),
        "boost" => new(0.74f, 0.66f, 0.22f, 1),
        "rotary" => new(0.42f, 0.27f, 0.16f, 1),
        "tremolo" => new(0.24f, 0.44f, 0.34f, 1),
        "vibe" => new(0.36f, 0.30f, 0.52f, 1),
        "tape" => new(0.50f, 0.42f, 0.30f, 1),
        "spring" => new(0.30f, 0.36f, 0.42f, 1),
        "pitch" => new(0.62f, 0.20f, 0.42f, 1),
        "graphiceq" => new(0.30f, 0.33f, 0.40f, 1),
        "lofi" => new(0.46f, 0.44f, 0.36f, 1),
        "acoustic" => new(0.60f, 0.46f, 0.28f, 1),
        _ => OfCategory(category),
    };

    /// <summary>An effect without a colour of its own (a new one) takes its family's, so it is never the grey of
    /// a pedal whose effect is missing.</summary>
    private static Vector4 OfCategory(string? category) => category switch
    {
        "Drive" => new(0.16f, 0.48f, 0.28f, 1),
        "Modulation" => new(0.20f, 0.52f, 0.66f, 1),
        "Time" => new(0.12f, 0.44f, 0.44f, 1),
        "Filter" => new(0.38f, 0.40f, 0.45f, 1),
        "Dynamics" => new(0.17f, 0.36f, 0.62f, 1),
        "Pitch" => new(0.62f, 0.20f, 0.42f, 1),
        "Amp" => new(0.11f, 0.11f, 0.12f, 1),
        _ => new(0.28f, 0.29f, 0.33f, 1),
    };

    // ---- Cables ----------------------------------------------------------------------------------------------------

    private float JackY(Pedal p) => p.Y + Strip + 46;

    /// <summary>The cables from the guitar through every pedal to the speaker.</summary>
    private void DrawCables(Gui ui, RectF o, float width)
    {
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

    /// <summary>A straight piece of cable from (x0, y0) to (x1, y1), across or down.</summary>
    private static void Wire(Gui ui, float x0, float y0, float x1, float y1)
    {
        const float thick = 6;
        var r = new RectF(Math.Min(x0, x1) - thick / 2, Math.Min(y0, y1) - thick / 2, Math.Abs(x1 - x0) + thick, Math.Abs(y1 - y0) + thick);
        ui.Draw.Rect(ui.Px(r), Cable, thick / 2 * ui.Unit);
    }

    /// <summary>The plugs where the cables go in and out, over the enclosures.</summary>
    private void DrawPlugs(Gui ui, RectF o)
    {
        for (var k = 0; k < Count; k++)
        {
            var p = Item(k);
            var y = o.Y + JackY(p);
            if (k > 0) ui.Draw.Rect(ui.Px(new RectF(o.X + p.X - 10, y - 6, 12, 12)), Plug, 2 * ui.Unit);
            if (k + 1 < Count) ui.Draw.Rect(ui.Px(new RectF(o.X + p.X + p.W - 2, y - 6, 12, 12)), Plug, 2 * ui.Unit);
        }
    }

    // ---- The ends of the chain -------------------------------------------------------------------------------------

    private static RectF Rect(float cx, float cy, float w, float h) => new(cx - w / 2, cy - h / 2, w, h);

    /// <summary>A sunburst guitar lying down, neck to the left, its output jack where the first cable starts.</summary>
    private void DrawGuitar(Gui ui, RectF o)
    {
        var p = _guitar;
        var x0 = o.X + p.X;
        var jy = o.Y + JackY(p);
        var bx = x0 + p.W - 27; // the lower bout's centre
        var cy = jy - 8;
        Vector4 edge = new(0.30f, 0.09f, 0.04f, 1), burst = new(0.90f, 0.52f, 0.16f, 1), wood = new(0.24f, 0.14f, 0.08f, 1);
        Vector4 metal = new(0.80f, 0.81f, 0.84f, 1), black = new(0.05f, 0.05f, 0.06f, 1);
        ui.Dot(bx + 2, cy + 4, 52, new Vector4(0, 0, 0, 0.35f)); // shadow
        // The body: two bouts and the waist, a dark edge round an amber middle.
        ui.Dot(bx, cy, 52, edge);
        ui.Dot(bx - 32, cy, 42, edge);
        ui.Draw.Rect(ui.Px(Rect(bx - 16, cy, 32, 34)), edge);
        ui.Dot(bx, cy, 42, burst);
        ui.Dot(bx - 32, cy, 32, burst);
        ui.Draw.Rect(ui.Px(Rect(bx - 16, cy, 32, 24)), burst);
        // Headstock with tuners, the neck with frets.
        var neckStart = x0 + 22;
        ui.Draw.Rect(ui.Px(new RectF(x0, cy - 8, 26, 16)), wood, 4 * ui.Unit);
        for (var t = 0; t < 3; t++)
        {
            ui.Dot(x0 + 5 + t * 7, cy - 11, 4.5f, metal);
            ui.Dot(x0 + 5 + t * 7, cy + 11, 4.5f, metal);
        }
        ui.Draw.Rect(ui.Px(new RectF(neckStart, cy - 4.5f, bx - 40 - neckStart, 9)), wood);
        for (var x = neckStart + 5; x < bx - 44; x += 8 - (x - neckStart) * 0.03f)
            ui.Draw.Rect(ui.Px(new RectF(x, cy - 4.5f, 1, 9)), metal with { W = 0.7f });
        // Pickups, bridge, controls, strings.
        ui.Draw.Rect(ui.Px(Rect(bx - 18, cy, 6, 22)), black, 1.5f * ui.Unit);
        ui.Draw.Rect(ui.Px(Rect(bx - 5, cy, 6, 22)), black, 1.5f * ui.Unit);
        ui.Draw.Rect(ui.Px(Rect(bx + 8, cy, 3, 20)), metal, 1 * ui.Unit);
        ui.Dot(bx + 12, cy + 14, 5.5f, metal);
        ui.Dot(bx + 18, cy + 7, 5.5f, metal);
        for (var s = -1; s <= 1; s++) ui.Draw.Rect(ui.Px(new RectF(x0 + 4, cy + s * 2.6f - 0.4f, bx + 8 - x0 - 4, 0.8f)), metal with { W = 0.8f });
        var small = ui.Theme.SmallSize * 1.3f;
        ui.TextIn(new RectF(x0, cy + 30, p.W, small), T("tone.in"), ui.Theme.TextDim, TextStyle.Small, Align.Center);
    }

    /// <summary>A speaker cabinet where the last cable ends.</summary>
    private void DrawSpeaker(Gui ui, RectF o)
    {
        var p = _speaker;
        var x = o.X + p.X;
        var cx = x + p.W / 2;
        var jy = o.Y + JackY(p);
        var box = new RectF(x, jy - 30, p.W, 124);
        ui.Draw.Rect(ui.Px(box with { Y = box.Y + 4 }), new Vector4(0, 0, 0, 0.45f), 8 * ui.Unit);
        ui.Draw.Rect(ui.Px(box), new Vector4(0.11f, 0.11f, 0.12f, 1), 8 * ui.Unit);
        ui.Draw.Border(ui.Px(box), Gold with { W = 0.7f }, MathF.Max(1, MathF.Round(1.5f * ui.Unit)), 8 * ui.Unit);
        var cloth = box.Inset(8, 8);
        ui.Draw.Rect(ui.Px(cloth), new Vector4(0.17f, 0.16f, 0.14f, 1), 4 * ui.Unit);
        var cy = cloth.CenterY;
        ui.Dot(cx, cy, 94, new Vector4(0.24f, 0.24f, 0.26f, 1));
        ui.Dot(cx, cy, 86, new Vector4(0.05f, 0.05f, 0.06f, 1));
        ui.Dot(cx, cy, 60, new Vector4(0.09f, 0.09f, 0.10f, 1));
        ui.Dot(cx, cy, 52, new Vector4(0.06f, 0.06f, 0.07f, 1));
        ui.Dot(cx, cy, 26, new Vector4(0.27f, 0.27f, 0.29f, 1));
        ui.Dot(cx - 3, cy - 3, 8, new Vector4(1, 1, 1, 0.12f)); // a glint on the dust cap
        var small = ui.Theme.SmallSize * 1.3f;
        ui.TextIn(new RectF(x - 10, box.Bottom + 4, p.W + 20, small), T("tone.out"), ui.Theme.TextDim, TextStyle.Small, Align.Center);
    }

    // ---- Pedals ----------------------------------------------------------------------------------------------------

    /// <summary>The buttons over a pedal; true when the chain changed.</summary>
    private bool DrawStrip(Gui ui, RectF r, ChainSpec chain, int index)
    {
        const float small = 30, gap = 4;
        var reset = 64f;
        var total = 3 * small + reset + 3 * gap;
        var x = r.X + (r.W - total) / 2;
        ui.BeginDisabled(index == 0);
        var left = ui.Button(new RectF(x, r.Y, small, r.H), "◀##left", TextStyle.Small);
        ui.EndDisabled();
        x += small + gap;
        ui.BeginDisabled(index == chain.Blocks.Count - 1);
        var right = ui.Button(new RectF(x, r.Y, small, r.H), "▶##right", TextStyle.Small);
        ui.EndDisabled();
        x += small + gap;
        var hasParams = _pedals[index].Info is { Params.Length: > 0 } || _pedals[index].Kind == Kind.Native;
        ui.BeginDisabled(!hasParams);
        if (ui.Button(new RectF(x, r.Y, reset, r.H), _reset, TextStyle.Small)) _edit.ResetParams(index);
        ui.EndDisabled();
        x += reset + gap;
        var remove = ui.Button(new RectF(x, r.Y, small, r.H), "×##remove", TextStyle.Small);
        if (left) { _edit.Move(index, index - 1); return true; }
        if (right) { _edit.Move(index, index + 1); return true; }
        if (remove) { _edit.Remove(index); return true; }
        return false;
    }

    private void DrawPedal(Gui ui, RectF r, BlockSpec block, int index, Pedal p)
    {
        var on = block.Enabled;
        var color = on ? p.Color : Vector4.Lerp(p.Color, new Vector4(0, 0, 0, 1), 0.4f);
        var radius = 10 * ui.Unit;
        ui.Draw.Rect(ui.Px(r with { Y = r.Y + 4 }), new Vector4(0, 0, 0, 0.45f), radius); // shadow
        ui.Draw.Rect(ui.Px(r), color, radius);
        ui.Draw.Border(ui.Px(r), p.Kind == Kind.Head ? Gold with { W = on ? 0.9f : 0.4f } : Vector4.Lerp(color, Vector4.One, 0.22f), MathF.Max(1, MathF.Round(1.5f * ui.Unit)), radius);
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
                ui.TextIn(new RectF(r.X + 6, y, r.W - 12, NameH), p.Title, Vector4.One with { W = on ? 0.95f : 0.6f }, TextStyle.Heading, Align.Center);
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
        if (ui.Footswitch(foot, "footswitch", ref on, Led)) _edit.SetEnabled(index, on);
    }

    /// <summary>The knobs, then the selectors (and a C# plugin's own lines); returns where the name goes.</summary>
    private float DrawControls(Gui ui, RectF r, float y, BlockSpec block, int index, Pedal p)
    {
        if (p.Info is not { } info) return y;
        var arc = new Vector4(1, 0.92f, 0.7f, 1);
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
            if (ui.Knob(cell, param.Name, ref t, 0.02f, text[..n], arc))
                _edit.SetParam(index, p.Knobs[k], param.Clamp(log ? param.Min * MathF.Pow(param.Max / param.Min, t) : param.Min + t * range));
            ui.PopId();
        }
        y += (p.Knobs.Length + p.Columns - 1) / p.Columns * KnobH;

        var plugin = block.Type == BlockTypes.Plugin ? _edit.PluginOf(block) : null;
        var perRow = Math.Max(1, (int)((r.W - 2 * Pad) / KnobW));
        var count = p.Selectors.Length + (block.Type == BlockTypes.Plugin ? 1 : 0);
        var rowW = Math.Min(count, perRow) * KnobW;
        for (var k = 0; k < count; k++)
        {
            var cell = new RectF(r.X + (r.W - rowW) / 2 + k % perRow * KnobW, y + k / perRow * SelectorH, KnobW, SelectorH - 6);
            if (k == p.Selectors.Length)
            {
                // A C# plugin: on its own thread (one buffer later) or in the audio callback.
                var mode = plugin is null ? 0 : (int)plugin.Mode;
                ui.BeginDisabled(plugin is null);
                if (ui.Selector(cell, $"{T("tone.plugin.runs")}##mode", ref mode, PluginModes)) _edit.SetPluginMode(index, (BridgeMode)mode);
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
        else value.TryFormat(text, out n, range >= 100 ? "0" : range >= 10 ? "0.0" : "0.00", culture);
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
        text.TryWrite($"{instance.AverageMicros:0} µs · {instance.MaxMicros:0} max · {instance.Misses} late", out var n);
        ui.TextIn(line, text[..n], Vector4.One with { W = 0.7f }, TextStyle.Small, Align.Center);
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
            else if (ui.Focus != field) _renaming = null;
            if (ui.TextField(label, _shownAs))
            {
                App.Resources.Rename(file, _shownAs.ToString());
                _chainSeen = null; // the titles again
            }
            ui.EndPanel();
        }
        else if (ui.Button(row, p.File, TextStyle.Small)) OpenFiles(index, kind, block.Resource);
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
    private void DrawHeadBadge(Gui ui, RectF r, string title, bool cab, bool on)
    {
        if (cab)
        {
            ui.Draw.Rect(ui.Px(r), new Vector4(0.2f, 0.18f, 0.15f, 1), 4 * ui.Unit);
            for (var y = r.Y + 3; y < r.Bottom - 2; y += 5)
                ui.Draw.Rect(ui.Px(new RectF(r.X + 3, y, r.W - 6, 2)), new Vector4(0.1f, 0.09f, 0.08f, 1));
            return;
        }
        ui.TextIn(r, title, Gold with { W = on ? 1 : 0.5f }, TextStyle.Heading, Align.Center);
    }

    private void DrawNative(Gui ui, RectF r, float y, BlockSpec block, Pedal p)
    {
        var instance = _edit.NativeOf(block);
        ui.TextIn(new RectF(r.X + 6, y, r.W - 12, NameH), instance?.Name ?? p.Title, Vector4.One with { W = 0.95f }, TextStyle.Heading, Align.Center);
        y += NameH;
        if (instance is null) return;
        ui.TextIn(new RectF(r.X + 6, y, r.W - 12, 20), instance.Vendor, Vector4.One with { W = 0.6f }, TextStyle.Small, Align.Center);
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
    public void OpenAdd()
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
            if (i < effects.Count) _edit.Add(effects[i]);
            else if (i < effects.Count + plugins.Count) _edit.Add(plugins[i - effects.Count]);
            else _edit.Add(natives[i - effects.Count - plugins.Count]);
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
