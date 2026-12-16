using System.Numerics;
using RiffRind.Render;
using RiffRind.Ui.Guitar;

namespace RiffRind.Ui;

/// <summary>The rows a list should draw this frame: <see cref="First"/> up to, not including, <see cref="End"/>.</summary>
public readonly record struct ListRange(int First, int End);

public enum ToastKind { Info, Good, Warning, Error }

/// <summary>An entry of the hint bar: what <see cref="Action"/> does on this screen (<see cref="Text"/> is a string table key).</summary>
public readonly record struct NavHint(NavAction Action, string Text);

/// <summary>The hint bars most screens share: a screen with keys of its own writes its own array.</summary>
public static class NavHints
{
    /// <summary>A form: rows to move between, values to change, things to select.</summary>
    public static readonly NavHint[] Form =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    /// <summary>A list to choose from.</summary>
    public static readonly NavHint[] List = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back")];
    /// <summary>Something to read.</summary>
    public static readonly NavHint[] Read = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Back, "ui.hint.back")];
}

public sealed partial class Gui
{
    // ---- Text ----------------------------------------------------------------------------------------------------

    /// <summary>A line of text.</summary>
    public void Label(ReadOnlySpan<char> text, TextStyle style = TextStyle.Body, bool dim = false, Align align = Align.Left)
    {
        var rect = Reserve(Theme.Size(style) * 1.4f);
        TextIn(rect, text, Disabled ? Theme.TextDisabled : dim ? Theme.TextDim : Theme.Text, style, align);
    }

    /// <summary>
    /// Text wrapped to the column's width at the spaces; a line break starts a new line, an empty line leaves half a
    /// line of space (paragraphs). Nothing is allocated.
    /// </summary>
    public void Paragraph(ReadOnlySpan<char> text, TextStyle style = TextStyle.Body, bool dim = false)
    {
        var line = Theme.Size(style) * 1.45f;
        var width = Current.Horizontal ? Math.Max(0, Current.Area.Right - Current.Cursor) : Current.Area.W;
        var height = Wrap(text, width, style, line, default, default);
        if (height <= 0) return;
        var rect = Reserve(height);
        Wrap(text, width, style, line, rect, Disabled ? Theme.TextDisabled : dim ? Theme.TextDim : Theme.Text);
    }

    /// <summary>An empty place's tile and how far its words stand from it.</summary>
    private const float EmptyTile = 56, EmptyGap = 16;

    /// <summary>
    /// What stands where a list or a page has nothing yet: an icon on a tile, what is missing as a heading, and how
    /// to get some in dim words beside it. The deed itself is the screen's own button, named in the words.
    /// </summary>
    public void Empty(Icon icon, ReadOnlySpan<char> title, ReadOnlySpan<char> text)
    {
        var line = Theme.BodySize * 1.45f;
        var heading = Theme.HeadingSize * 1.5f;
        var width = Math.Max(0, Current.Area.W - EmptyTile - EmptyGap);
        var words = Wrap(text, width, TextStyle.Body, line, default, default);
        var rect = Reserve(Math.Max(EmptyTile, heading + words) + Theme.Gap);
        var tile = new RectF(rect.X, rect.Y, EmptyTile, EmptyTile);
        Draw.Rect(Px(tile), Theme.Control, Theme.Radius * Unit);
        Draw.Border(Px(tile), Theme.Border, Line, Theme.Radius * Unit);
        Icon(icon, tile.Inset(14, 14), Theme.TextDim);
        var x = tile.Right + EmptyGap;
        TextIn(new RectF(x, rect.Y, width, heading), title, Theme.Text, TextStyle.Heading);
        Wrap(text, width, TextStyle.Body, line, new RectF(x, rect.Y + heading, width, words), Theme.TextDim);
    }

    /// <summary>How tall <see cref="Paragraph"/> makes <paramref name="text"/> in a column <paramref name="width"/> units wide.</summary>
    public float ParagraphHeight(ReadOnlySpan<char> text, float width, TextStyle style = TextStyle.Body) =>
        Wrap(text, width, style, Theme.Size(style) * 1.45f, default, default);

    /// <summary>Lays out (and with a colour, draws into <paramref name="rect"/>) wrapped text; returns its height.</summary>
    private float Wrap(ReadOnlySpan<char> text, float width, TextStyle style, float line, RectF rect, Vector4 color)
    {
        var draw = color.W > 0;
        var y = 0f;
        while (true)
        {
            var nl = text.IndexOf('\n');
            var para = nl < 0 ? text : text[..nl];
            if (para.IsEmpty) y += line * 0.5f;
            while (!para.IsEmpty)
            {
                var cut = Fit(para, width, style);
                if (draw) TextIn(new RectF(rect.X, rect.Y + y, width, line), para[..cut].TrimEnd(' '), color, style);
                y += line;
                para = para[cut..].TrimStart(' ');
            }
            if (nl < 0) break;
            text = text[(nl + 1)..];
        }
        return y;
    }

    /// <summary>How much of <paramref name="text"/> fits a line of <paramref name="width"/>: up to a space where it can, else as many characters as fit (at least one).</summary>
    private int Fit(ReadOnlySpan<char> text, float width, TextStyle style)
    {
        if (TextWidth(text, style) <= width) return text.Length;
        var last = -1;
        for (var i = 1; i < text.Length; i++)
        {
            if (text[i] != ' ') continue;
            if (TextWidth(text[..i], style) > width) break;
            last = i;
        }
        if (last > 0) return last + 1;
        var n = 1;
        while (n < text.Length && TextWidth(text[..(n + 1)], style) <= width) n++;
        return n;
    }

    /// <summary>A thin line across the column.</summary>
    public void Separator()
    {
        var rect = Reserve(1);
        Draw.Rect(Px(rect) with { H = Line }, Theme.Hairline);
    }

    // ---- Controls ------------------------------------------------------------------------------------------------

    /// <summary>
    /// A button; true in the frame it is activated. <paramref name="primary"/>: the one thing a screen is there for
    /// (Play, Start, Next), filled in the accent colour; at most one per screen.
    /// </summary>
    /// <param name="danger">It deletes or loses something: red type, and at the far end of a row of actions.</param>
    public bool Button(ReadOnlySpan<char> label, bool primary = false, bool danger = false)
    {
        var rect = ReserveAction(MathF.Ceiling(TextWidth(Visible(label), primary ? TextStyle.Heading : TextStyle.Body)) + 2 * ActionPadding, danger);
        var i = Interact(Id(label), rect);
        if (primary && !Disabled)
        {
            var accent = Theme.Accent;
            var fill = i.Held ? Vector4.Lerp(accent, Theme.Background, 0.25f) : i.Hovered || (i.Focused && FocusVisible) ? Theme.Lighter(accent, 0.08f) : Vector4.Lerp(accent, Theme.Background, 0.18f);
            Draw.Shadow(Px(rect), accent with { W = 0.35f }, Theme.Radius * Unit, blur: 10 * Unit, dy: 4 * Unit);
            Draw.Gradient(Px(rect), Theme.Lighter(fill, 0.1f), fill, Theme.Radius * Unit);
            TextIn(rect.Inset(Theme.Padding, 0), Visible(label), Theme.OnAccent, TextStyle.Heading, Align.Center);
            if (i.Focused && FocusVisible) Draw.Border(Px(rect), Theme.Text, MathF.Max(1, MathF.Round(Theme.FocusWidth * Unit)), Theme.Radius * Unit);
            return i.Activated;
        }
        ControlBox(rect, i);
        TextIn(rect.Inset(Theme.Padding, 0), Visible(label), Disabled ? Theme.TextDisabled : danger ? Theme.Bad : Theme.Text, TextStyle.Body, Align.Center);
        FocusMark(rect, i);
        return i.Activated;
    }

    // ---- Actions, links and values: what a wide button used to stand for ------------------------------------------

    /// <summary>
    /// Starts a row of actions in the column: the buttons put into it are as wide as their words, from the left, the
    /// one a screen is there for first; a destructive one (<c>danger</c>) stands apart at the right end.
    /// </summary>
    public void BeginActions(float height = -1)
    {
        var area = Reserve(height);
        Push(new Layout { Area = area, Cursor = area.X, Gap = Theme.Gap, Horizontal = true, Natural = true, Scroll = Current.Scroll, View = Current.View });
    }

    public void EndActions() => Pop(horizontal: true);

    /// <summary>The next place: in a row of actions <paramref name="width"/> units wide (at its end when <paramref name="atEnd"/>), else as the layout gives it.</summary>
    private RectF ReserveAction(float width, bool atEnd)
    {
        if (!Current.Natural) return Reserve();
        (_naturalWidth, _naturalAtEnd) = (Math.Max(width, ActionLeast), atEnd);
        var rect = Reserve();
        _naturalWidth = 0;
        return rect;
    }
    private float _naturalWidth;
    private bool _naturalAtEnd;
    private const float ActionPadding = 18, ActionLeast = 40;

    /// <summary>
    /// A button that is its icon: in a row of actions a square, else the place the layout gives. <paramref name="name"/>
    /// is its id; <paramref name="tip"/> says in words what it does, shown when the pointer rests on it
    /// (<see cref="Tip"/>). True in the frame it is activated.
    /// </summary>
    public bool IconButton(Icon icon, ReadOnlySpan<char> name, bool danger = false, ReadOnlySpan<char> tip = default) =>
        IconButton(ReserveAction(Theme.RowHeight, danger), icon, name, danger, tip);

    /// <summary>An icon button at <paramref name="rect"/>.</summary>
    public bool IconButton(RectF rect, Icon icon, ReadOnlySpan<char> name, bool danger = false, ReadOnlySpan<char> tip = default)
    {
        var id = Id(name);
        var i = Interact(id, rect);
        Tip(id, rect, tip);
        ControlBox(rect, i);
        var size = MathF.Min(IconButtonGlyph, MathF.Min(rect.W, rect.H) - 8);
        Icon(icon, new RectF(rect.CenterX - size / 2, rect.CenterY - size / 2, size, size), Disabled ? Theme.TextDisabled : danger ? Theme.Bad : Theme.Text);
        FocusMark(rect, i);
        return i.Activated;
    }
    private const float IconButtonGlyph = 20;

    /// <summary>
    /// The tools under a list of things the user owns, the same everywhere: add, copy, move up and down, and delete
    /// at the far end. <paramref name="shown"/> are the ones this list has, <paramref name="enabled"/> the ones that
    /// apply to the chosen row now. Returns the one pressed (<see cref="ListTool.None"/>: none). While the list
    /// they belong to (<paramref name="list"/>, its id) has the focus, the Delete key is the delete tool.
    /// </summary>
    public ListTool ListTools(ListTool shown, ListTool enabled, uint list = 0)
    {
        var pressed = ListTool.None;
        if (list != 0 && _focus == list && !Disabled && (shown & enabled & ListTool.Delete) != 0 && Input.KeyPressed(Key.Delete, KeyMods.None)) pressed = ListTool.Delete;
        BeginActions();
        Tool(ListTool.Add, Ui.Icon.Plus, "ui.list.add");
        Tool(ListTool.Copy, Ui.Icon.Copy, "ui.list.copy");
        Tool(ListTool.Edit, Ui.Icon.Pencil, "ui.list.edit");
        Tool(ListTool.Up, Ui.Icon.ChevronUp, "ui.list.up");
        Tool(ListTool.Down, Ui.Icon.ChevronDown, "ui.list.down");
        Tool(ListTool.Star, Ui.Icon.Star, "ui.list.star");
        Tool(ListTool.Delete, Ui.Icon.Trash2, "ui.list.delete");
        EndActions();
        return pressed;

        void Tool(ListTool tool, Icon icon, string name)
        {
            if ((shown & tool) == 0) return;
            BeginDisabled((enabled & tool) == 0);
            if (IconButton(icon, name, danger: tool == ListTool.Delete, tip: Strings[name])) pressed = tool;
            EndDisabled();
        }
    }

    /// <summary>
    /// A setting whose value is chosen somewhere else (a list of its own): the label, the value as it is now and an
    /// arrow. True when it is activated: open that place.
    /// </summary>
    /// <param name="ticked">A tick before the value: it is done.</param>
    public bool ValueRow(ReadOnlySpan<char> label, ReadOnlySpan<char> value, bool ticked = false)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var area = SettingRow(rect, label, i);
        var said = area with { W = area.W - RowArrow - 6 };
        if (ticked)
        {
            said = said with { X = said.X + RowArrow + 6, W = said.W - RowArrow - 6 };
            var width = Math.Min(TextWidth(value), said.W);
            Icon(Ui.Icon.Check, new RectF(said.Right - width - RowArrow - 6, area.CenterY - RowArrow / 2, RowArrow, RowArrow), Disabled ? Theme.TextDisabled : Theme.Good);
        }
        TextIn(said, value, Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Body, Align.Right);
        Icon(Ui.Icon.ChevronRight, new RectF(area.Right - RowArrow, area.CenterY - RowArrow / 2, RowArrow, RowArrow), Disabled ? Theme.TextDisabled : Theme.TextDim);
        return i.Activated;
    }

    /// <summary>
    /// A row that does something: what it is about on the left, the deed as a button of its words' width on the
    /// right (the whole row is the button). True when it is activated.
    /// </summary>
    public bool ActionRow(ReadOnlySpan<char> label, ReadOnlySpan<char> action, bool danger = false)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var width = MathF.Ceiling(TextWidth(action)) + 2 * ActionPadding;
        var area = SettingRow(rect, label, i, width);
        var box = new RectF(area.Right - width, area.CenterY - SegmentHeight / 2, width, SegmentHeight);
        Draw.Rect(Px(box), i.Held ? Theme.ControlActive : Theme.ControlHover, Theme.Radius * Unit);
        Draw.Border(Px(box), Theme.Border, Line, Theme.Radius * Unit);
        TextIn(box, action, Disabled ? Theme.TextDisabled : danger ? Theme.Bad : Theme.Text, TextStyle.Body, Align.Center);
        return i.Activated;
    }

    /// <summary>
    /// A row that only says something: what it is on the left, how it stands on the right in <paramref name="color"/>
    /// (none given: the text's). Nothing to focus or press: a result, a measurement.
    /// </summary>
    public void InfoRow(ReadOnlySpan<char> label, ReadOnlySpan<char> value, Vector4 color = default)
    {
        var area = SettingRow(Reserve(), label, default);
        TextIn(area, value, color == default ? Theme.Text : color, TextStyle.Body, Align.Right);
    }

    /// <summary>A row that leads to another screen: its name and an arrow. True when it is activated.</summary>
    public bool LinkRow(ReadOnlySpan<char> label)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var area = SettingRow(rect, label, i, RowArrow);
        Icon(Ui.Icon.ChevronRight, new RectF(area.Right - RowArrow, area.CenterY - RowArrow / 2, RowArrow, RowArrow), Disabled ? Theme.TextDisabled : Theme.TextDim);
        return i.Activated;
    }
    private const float RowArrow = 18;

    /// <summary>The frame every setting row shares: a background, the label on the left; returns where the value goes.</summary>
    /// <param name="valueWidth">How wide the value is when it is a small one (a switch): the label gets the rest. 0: the row's two columns.</param>
    private RectF SettingRow(RectF rect, ReadOnlySpan<char> label, in Interaction i, float valueWidth = 0)
    {
        if (Current.Flat)
        {
            var r = Px(rect);
            if (i.Held || i.Hovered || (i.Focused && FocusVisible)) Draw.Rect(r, Fill(i));
            Draw.Rect(new RectF(r.X, r.Y, r.W, Line), Theme.Hairline);
        }
        else
        {
            ControlBox(rect, i);
        }

        var (name, value) = RowColumns(rect);
        if (valueWidth > 0 && valueWidth < value.W)
        {
            name = name with { W = name.W + value.W - valueWidth };
            value = new RectF(value.Right - valueWidth, value.Y, valueWidth, value.H);
        }
        TextIn(name, Visible(label), Disabled ? Theme.TextDisabled : Theme.Text);
        FocusMark(rect, i);
        return value;
    }

    /// <summary>
    /// The two columns of a row: its label's and its value's. Everything that is a row uses these (settings, meters),
    /// so labels start under each other and values too.
    /// </summary>
    private (RectF Label, RectF Value) RowColumns(RectF rect)
    {
        var inner = rect.Inset(Theme.Padding, 0);
        var split = MathF.Round(inner.W * 0.42f);
        return (new RectF(inner.X, inner.Y, split - Theme.Gap, inner.H), new RectF(inner.X + split, inner.Y, inner.W - split, inner.H));
    }

    /// <summary>The room for "On" or "Off" beside a switch.</summary>
    private const float ToggleWordRoom = 56;

    /// <summary>An on/off setting; true when it changed.</summary>
    public bool Toggle(ReadOnlySpan<char> label, ref bool value)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        if (i.Activated) value = !value;
        float w = 44, h = 22;
        var area = SettingRow(rect, label, i, w + ToggleWordRoom);
        var track = new RectF(area.Right - w, area.CenterY - h / 2, w, h);
        Draw.Rect(Px(track), value ? Theme.Accent : Theme.Inset, h * Unit / 2);
        if (!value) Draw.Border(Px(track), Theme.Border, Line, h * Unit / 2);
        var knob = new RectF(value ? track.Right - h + 3 : track.X + 3, track.Y + 3, h - 6, h - 6);
        Draw.Rect(Px(knob), Disabled ? Theme.TextDisabled : Theme.Text, knob.H * Unit / 2);
        TextIn(new RectF(area.X, area.Y, area.W - w - Theme.Gap, area.H), Strings[value ? "ui.on" : "ui.off"], Disabled ? Theme.TextDisabled : Theme.TextDim, TextStyle.Body, Align.Right);
        return i.Activated;
    }

    /// <summary>
    /// A number between <paramref name="min"/> and <paramref name="max"/> in steps of <paramref name="step"/>: Left and
    /// Right change it, the pointer drags it, and Confirm switches to adjusting it with Up and Down. <paramref name="format"/> is a .NET number format, <paramref name="suffix"/>
    /// follows the number (" dB"). True when it changed.
    /// </summary>
    public bool Slider(ReadOnlySpan<char> label, ref float value, float min, float max, float step, ReadOnlySpan<char> format = default, ReadOnlySpan<char> suffix = default)
    {
        var changed = SliderTrack(label, ref value, min, max, step, step, 76, out var area);
        Span<char> text = stackalloc char[32];
        value.TryFormat(text, out var n, format.IsEmpty ? "0.#" : format, System.Globalization.CultureInfo.InvariantCulture);
        if (suffix.TryCopyTo(text[n..])) n += suffix.Length;
        TextIn(area, text[..n], Disabled ? Theme.TextDisabled : Theme.TextDim, TextStyle.Body, Align.Right);
        return changed;
    }

    /// <summary>
    /// A slider that shows <paramref name="text"/> as its value: for values the caller words itself (a curve, a unit, a
    /// plugin's own text). The pointer moves in steps of <paramref name="step"/>, keys in steps of
    /// <paramref name="keyStep"/>. True when it changed (the text then is the caller's to renew).
    /// </summary>
    public bool Slider(ReadOnlySpan<char> label, ref float value, float min, float max, float step, float keyStep, ReadOnlySpan<char> text)
    {
        var changed = SliderTrack(label, ref value, min, max, step, keyStep, 112, out var area);
        TextIn(area, text, Disabled ? Theme.TextDisabled : Theme.TextDim, TextStyle.Body, Align.Right);
        return changed;
    }

    /// <summary>The slider without its value text; <paramref name="textArea"/> is where that goes.</summary>
    private bool SliderTrack(ReadOnlySpan<char> label, ref float value, float min, float max, float step, float keyStep, float valueWidth, out RectF textArea)
    {
        var rect = Reserve();
        var id = Id(label);
        var i = Interact(id, rect);
        var area = SettingRow(rect, label, i);
        var track = new RectF(area.X, area.CenterY - 3, Math.Max(1, area.W - valueWidth - Theme.Gap), 6);
        var next = value;
        // Confirm switches to adjusting, where Up and Down change the value: for controllers without left and right.
        var grabbed = Grabbed(id, i);
        if (i.Focused)
        {
            var move = KeyStep(keyStep, max - min);
            if (Input.Take(NavAction.Left)) next -= move;
            if (Input.Take(NavAction.Right)) next += move;
            if (grabbed)
            {
                if (Input.Take(NavAction.Up)) next += move;
                if (Input.Take(NavAction.Down)) next -= move;
                if (Input.Take(NavAction.Back)) _adjusting = 0;
            }
        }
        if (i.Held) next = min + Math.Clamp((_pointer.X - track.X) / track.W, 0, 1) * (max - min);
        if (next != value) next = Math.Clamp(min + MathF.Round((next - min) / step) * step, min, max);
        var changed = next != value;
        value = next;

        var t = max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
        Draw.Rect(Px(track), Theme.Inset, 3 * Unit);
        Draw.Rect(Px(track with { W = track.W * t }), Disabled ? Theme.TextDisabled : Theme.Accent, 3 * Unit);
        const float knob = 16;
        var grown = _adjusting == id ? 4 : 0;
        Draw.Rect(Px(new RectF(track.X + track.W * t - knob / 2 - grown / 2f, track.CenterY - knob / 2 - grown / 2f, knob + grown, knob + grown)),
            Disabled ? Theme.TextDisabled : _adjusting == id ? Theme.Accent : Theme.Text, (knob + grown) * Unit / 2);
        textArea = new RectF(area.Right - valueWidth, area.Y, valueWidth, area.H);
        return changed;
    }

    /// <summary>
    /// One of a few options, all shown side by side when they fit (Left and Right step through them, a click takes
    /// one); when they are many or long, a <see cref="Dropdown"/>. True when it changed.
    /// </summary>
    public bool Choice(ReadOnlySpan<char> label, ref int index, IReadOnlyList<string> options)
    {
        var rect = Reserve();
        var count = options.Count;
        // A few short options are all shown, the chosen one lit: a click takes the one under it. More, or longer
        // ones, are a list to pick from: every option is seen before one is taken.
        var total = 2 * SegmentInset;
        if (count is >= 2 and <= MaxSegments)
            for (var k = 0; k < count; k++) total += MathF.Ceiling(TextWidth(options[k])) + 2 * SegmentPadding;
        if (count > MaxSegments || (count >= 2 && total > RowColumns(rect).Value.W)) return DropdownIn(rect, label, ref index, options);
        var i = Interact(Id(label), rect);
        var area = SettingRow(rect, label, i);
        var step = 0;
        if (i.Focused)
        {
            if (Input.Take(NavAction.Left)) step--;
            if (Input.Take(NavAction.Right)) step++;
        }
        if (i.Activated) step += StepOf(i, area);
        var changed = step != 0 && count > 1;
        if (changed) index = Around(index, step, count);

        if (count is >= 2 and <= MaxSegments && total <= area.W)
        {
            var box = new RectF(area.Right - total, area.CenterY - SegmentHeight / 2, total, SegmentHeight);
            Draw.Rect(Px(box), Theme.Inset, Theme.Radius * Unit);
            Draw.Border(Px(box), Theme.Border, Line, Theme.Radius * Unit);
            var x = box.X + SegmentInset;
            var picked = -1;
            for (var k = 0; k < count; k++)
            {
                var segment = new RectF(x, box.Y + SegmentInset, MathF.Ceiling(TextWidth(options[k])) + 2 * SegmentPadding, box.H - 2 * SegmentInset);
                if (i.Activated && i.ByPointer && _pointer.X >= segment.X && _pointer.X < segment.Right) picked = k;
                if (k == index) Draw.Rect(Px(segment), Disabled ? Theme.ControlActive : Theme.Accent, MathF.Max(0, Theme.Radius - 1) * Unit);
                TextIn(segment, options[k], Disabled ? Theme.TextDisabled : k == index ? Theme.OnAccent : Theme.Text, TextStyle.Body, Align.Center);
                x = segment.Right;
            }
            if (i.Activated && i.ByPointer && count > 1)
            {
                // (The step of a click was taken above: the click names its option instead; one beside them steps on.)
                var before = Around(index, -step, count);
                index = picked >= 0 ? picked : index;
                return index != before;
            }
            return changed;
        }

        var color = Disabled ? Theme.TextDisabled : Theme.TextDim;
        const float arrow = 24;
        TextIn(new RectF(area.X, area.Y, arrow, area.H), "<", color, TextStyle.Body, Align.Center);
        TextIn(new RectF(area.Right - arrow, area.Y, arrow, area.H), ">", color, TextStyle.Body, Align.Center);
        if (index >= 0 && index < count)
            TextIn(new RectF(area.X + arrow, area.Y, area.W - 2 * arrow, area.H), options[index], Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Body, Align.Center);
        return changed;
    }

    /// <summary>A choice shows its options side by side when there are at most this many and they fit; their box and padding.</summary>
    private const int MaxSegments = 5;
    private const float SegmentHeight = 30, SegmentPadding = 14, SegmentInset = 3;

    /// <summary>The system clipboard, for copying out of a text field and pasting into it (null: neither).</summary>
    public IClipboard? Clipboard { get; set; }

    /// <summary>The caret shows for half of this (seconds), then hides for the other half.</summary>
    private const float CaretBlinkSeconds = 1.06f;
    private const float SearchIconRoom = 36;
    private const float TextBoxHeight = 28, TextBoxRadius = 4, TextBoxPadding = 8, CaretWidth = 1.5f, CaretHeight = 18;

    /// <summary>
    /// A line of text to edit, as a system's own text box edits one (<see cref="TextBuffer"/> has the rules):
    /// <list type="bullet">
    /// <item>A click starts typing with the caret where it was clicked; dragging selects, a double-click selects a
    /// word, a triple-click everything. Enter or a typed character starts with everything selected. (Space doesn't
    /// start: it presses buttons, and its character can arrive frames after the key.)</item>
    /// <item>Arrows, Home and End move, with Shift they select, with Ctrl the arrows and the erasing keys go by a
    /// word. Ctrl+A, C, X, V, Z and Y (or Shift+Z) do what they do everywhere (Command on a Mac).</item>
    /// <item>Enter or leaving the field ends typing; Escape ends it with the text as it was.</item>
    /// </list>
    /// <paramref name="placeholder"/> shows while the field is empty. A <paramref name="search"/> field is the
    /// screen's search: Ctrl+F goes to it from anywhere on the screen. True when the text changed.
    /// </summary>
    public bool TextField(ReadOnlySpan<char> label, TextBuffer text, ReadOnlySpan<char> placeholder = default, bool search = false) =>
        TextBox(Reserve(), label, text, placeholder, search, alone: false);

    /// <summary>
    /// A screen's search field on its own at <paramref name="rect"/> (a page's header): a magnifier, the placeholder,
    /// no label beside it (<paramref name="label"/> names it). Ctrl+F goes to it. True when the text changed.
    /// </summary>
    public bool SearchField(RectF rect, ReadOnlySpan<char> label, TextBuffer text, ReadOnlySpan<char> placeholder) =>
        TextBox(rect, label, text, placeholder, search: true, alone: true);

    private bool TextBox(RectF rect, ReadOnlySpan<char> label, TextBuffer text, ReadOnlySpan<char> placeholder, bool search, bool alone)
    {
        var id = Id(label);
        var i = Interact(id, rect);
        var area = alone ? rect : SettingRow(rect, label, i);
        var box = alone ? rect : new RectF(area.X, area.CenterY - TextBoxHeight / 2, area.W, TextBoxHeight);
        var inner = alone ? new RectF(box.X + SearchIconRoom, box.Y, box.W - SearchIconRoom - TextBoxPadding, box.H) : box.Inset(TextBoxPadding, 0);
        ref var state = ref State(id);
        var changed = false;
        var editing = _editing == id;
        if (editing && !i.Focused) editing = false;
        if (search && !editing && _disabled == 0 && Input.KeyPressed(Key.F, KeyPress.Command))
        {
            _focus = id;
            _focusSeen = true; // (it was drawn, before it had the focus)
            editing = StartTyping(text, all: true);
        }
        if (i.Focused || editing) _textFocused = true;
        if (i.Hovered && !Disabled) OverText = true;

        // The pointer: a press puts the caret (or selects a word, or all), a drag selects from there.
        var byKey = false;
        if (i.Hovered && Input.PointerPressed)
        {
            if (!editing) editing = StartTyping(text, all: false);
            var at = IndexAt(text.Span, _pointer.X - inner.X + state.Offset);
            switch (Input.PressCount)
            {
                case 2: text.SelectWord(at); break;
                case 3: text.SelectAll(); break;
                default: text.MoveTo(at); break;
            }
            state.Value = Input.PressCount;
        }
        else if (i.Held)
        {
            if (editing && state.Value <= 1) text.MoveTo(IndexAt(text.Span, _pointer.X - inner.X + state.Offset), select: true);
            _caretTime = 0;
        }
        else if (!editing && i.Activated && !i.ByPointer && !Input.KeyPressed(Key.Space))
        {
            editing = byKey = StartTyping(text, all: true);
        }
        // A character typed at the focused field starts typing too, over what was there.
        else if (!editing && i.Focused && !Input.Text.IsEmpty && !char.IsWhiteSpace(Input.Text[0]))
        {
            editing = StartTyping(text, all: true);
        }

        if (editing)
        {
            if (!Input.Text.IsEmpty) changed |= text.Insert(Input.Text);
            // (The key that started the typing is not typed into it: Enter would end it at once.)
            if (!byKey)
                foreach (var key in Input.Keys) changed |= TextKey(text, key, ref editing);
            if (!Input.Text.IsEmpty || Input.Keys.Length > 0) _caretTime = 0;
        }
        _editing = editing ? id : _editing == id ? 0 : _editing;
        if (editing) _editingSeen = true;

        Draw.Rect(Px(box), Theme.Inset, Theme.Radius * Unit);
        Draw.Border(Px(box), editing || (alone && i.Focused && FocusVisible) ? Theme.Accent : Theme.Border, Line, Theme.Radius * Unit);
        if (alone) Icon(Ui.Icon.Search, new RectF(box.X + 10, box.CenterY - 9, 18, 18), Theme.TextDim);
        var color = Disabled ? Theme.TextDisabled : Theme.Text;
        if (!editing)
        {
            // At rest: from its start, ending in dots when it is too long.
            state.Offset = 0;
            if (text.Length == 0) TextIn(inner, placeholder, Theme.TextDisabled);
            else TextIn(inner, text.Span, color);
            return changed;
        }

        // Typing: the caret stays in sight, the text scrolls under it.
        var composing = Input.Composition;
        var caret = TextWidth(text.Span[..text.Cursor]);
        var composed = TextWidth(composing);
        var room = inner.W - CaretWidth;
        var full = TextWidth(text.Span) + composed;
        state.Offset = Math.Max(Math.Min(state.Offset, caret), caret + composed - room);
        state.Offset = Math.Max(0, Math.Min(state.Offset, full - room));
        var x = inner.X - state.Offset;
        Draw.PushClip(Px(inner));
        if (text.HasSelection)
        {
            float from = TextWidth(text.Span[..text.SelectionStart]), to = TextWidth(text.Span[..text.SelectionEnd]);
            Draw.Rect(Px(new RectF(x + from, inner.CenterY - CaretHeight / 2 - 1, to - from, CaretHeight + 2)), Theme.Selection, 2 * Unit);
        }
        if (text.Length == 0 && composing.IsEmpty) TextIn(inner, placeholder, Theme.TextDisabled);
        // (Each piece in a box of its own width: nothing here ends in dots.)
        const float wide = 1e5f;
        TextIn(new RectF(x, inner.Y, wide, inner.H), text.Span[..text.Cursor], color);
        if (!composing.IsEmpty)
        {
            TextIn(new RectF(x + caret, inner.Y, wide, inner.H), composing, Theme.TextDim);
            Draw.Rect(Px(new RectF(x + caret, inner.CenterY + CaretHeight / 2, composed, 1)), Theme.TextDim);
        }
        TextIn(new RectF(x + caret + composed, inner.Y, wide, inner.H), text.Span[text.Cursor..], color);
        _caretTime += _dt;
        if (!Animate || _caretTime % CaretBlinkSeconds < CaretBlinkSeconds / 2)
            Draw.Rect(Px(new RectF(x + caret + composed, inner.CenterY - CaretHeight / 2, CaretWidth, CaretHeight)), Theme.Text);
        Draw.PopClip();
        TextArea = Px(box);
        return changed;
    }

    private bool StartTyping(TextBuffer text, bool all)
    {
        text.Keep();
        if (all) text.SelectAll();
        _caretTime = 0;
        return true;
    }

    /// <summary>One key of a text field being typed into; true when the text changed. Enter and Escape end the typing.</summary>
    private bool TextKey(TextBuffer text, KeyPress key, ref bool editing)
    {
        var select = key.Has(KeyMods.Shift);
        var word = key.Has(KeyPress.ByWord);
        var command = key.Has(KeyPress.Command);
        // (On a Mac, Command with an arrow goes to the line's edge.)
        var edge = command && !word;
        switch (key.Key)
        {
            case Key.Left when edge: case Key.Home: text.MoveToEdge(-1, select); return false;
            case Key.Right when edge: case Key.End: text.MoveToEdge(+1, select); return false;
            case Key.Left: text.Move(-1, word, select); return false;
            case Key.Right: text.Move(+1, word, select); return false;
            case Key.Backspace: return text.Delete(-1, word);
            case Key.Delete: return text.Delete(+1, word);
            case Key.A when command: text.SelectAll(); return false;
            case Key.C when command: Copy(text); return false;
            case Key.X when command: Copy(text); return text.HasSelection && text.Delete(-1);
            case Key.V when command: return Paste(text);
            case Key.Z when command && select: case Key.Y when command: return text.Redo();
            case Key.Z when command: return text.Undo();
            case Key.Enter or Key.KeypadEnter: editing = false; return false;
            case Key.Escape: editing = false; return text.Revert();
            default: return false;
        }
    }

    private void Copy(TextBuffer text)
    {
        if (text.HasSelection && Clipboard is { } clipboard) clipboard.Text = text.Selected.ToString();
    }

    private bool Paste(TextBuffer text)
    {
        if (Clipboard?.Text is not { Length: > 0 } pasted) return false;
        // One line, as much of it as the field could hold.
        Span<char> line = stackalloc char[Math.Min(pasted.Length, text.Capacity)];
        var count = 0;
        foreach (var c in pasted)
            if (!char.IsControl(c) && count < line.Length) line[count++] = c;
        return text.Insert(line[..count]);
    }

    /// <summary>The place between two characters of <paramref name="text"/> nearest to <paramref name="x"/> (units from its start).</summary>
    private int IndexAt(ReadOnlySpan<char> text, float x)
    {
        var best = 0;
        var nearest = MathF.Abs(x);
        for (var i = 1; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsLowSurrogate(text[i])) continue;
            var distance = MathF.Abs(TextWidth(text[..i]) - x);
            if (distance >= nearest) break;
            (best, nearest) = (i, distance);
        }
        return best;
    }

    /// <summary>Where a peak (linear, 1 = full scale) sits on a <see cref="Meter"/>: −60 dB at the left, 0 dB at the right.</summary>
    public static float MeterOf(float peak) => peak <= 1e-6f ? 0 : MeterOfDb(20 * MathF.Log10(peak));

    /// <inheritdoc cref="MeterOf"/>
    public static float MeterOfDb(double db) => (float)Math.Clamp((db + 60) / 60, 0, 1);

    /// <summary>How long a level meter takes to fall to 1/e of a peak (the same whatever the frame rate).</summary>
    private const float LevelFall = 0.2f;
    /// <summary>Where an input or output level turns to a warning and to clipping on a <see cref="LevelMeter"/>.</summary>
    private const float LevelWarn = 0.8f, LevelBad = 0.97f;

    /// <summary>Follows <paramref name="peak"/> (linear, 1 = full scale) up at once and down slowly; returns the held level.</summary>
    public float HoldLevel(ref float held, float peak) => held = Math.Max(peak, held * MathF.Exp(-_dt / LevelFall));

    /// <summary>An audio level as the engine reports it, −60 to 0 dBFS: <paramref name="held"/> is the caller's memory of it.</summary>
    public void LevelMeter(ReadOnlySpan<char> label, ref float held, float peak) =>
        Meter(label, MeterOf(HoldLevel(ref held, peak)), LevelWarn, LevelBad);

    /// <summary>
    /// A level from 0 to 1 as a bar, coloured by what it means: good, then a warning from <paramref name="warn"/>, bad
    /// from <paramref name="bad"/>. <paramref name="hold"/> (if ≥ 0) draws a mark, e.g. a peak.
    /// </summary>
    public void Meter(ReadOnlySpan<char> label, float level, float warn = 0.7f, float bad = 0.9f, float hold = -1)
    {
        // (In a group it is a row among the rows, belonging to the setting above it: no hairline parts them.)
        var rect = Reserve(Current.Flat ? Theme.RowHeight : Theme.RowHeight * 0.7f);
        var (name, value) = RowColumns(rect);
        TextIn(name, label, Theme.TextDim);
        var bar = new RectF(value.X, rect.CenterY - 5, value.W, 10);
        level = Math.Clamp(level, 0, 1);
        Draw.Rect(Px(bar), Theme.Inset, 3 * Unit);
        Draw.Border(Px(bar), Theme.Hairline, Line, 3 * Unit);
        Draw.Rect(Px(bar with { W = bar.W * level }), level >= bad ? Theme.Bad : level >= warn ? Theme.Warn : Theme.Good, 3 * Unit);
        if (hold >= 0) Draw.Rect(Px(new RectF(bar.X + bar.W * Math.Clamp(hold, 0, 1) - 1, bar.Y - 2, 2, bar.H + 4)), Theme.Text);
    }

    // ---- List ----------------------------------------------------------------------------------------------------

    private struct ListContext
    {
        public RectF Rect;
        public float RowHeight, Offset;
        public int Selected, Activated, State, Count;
        public uint Id;
        public Interaction Interaction;
    }

    private ListContext _list;

    /// <summary>
    /// Starts a list of <paramref name="count"/> rows, <paramref name="height"/> units high. Only the rows in the
    /// returned range are on screen: call <see cref="ListRow(int, out RectF)"/> for each of them, then
    /// <see cref="EndList"/>. Up and Down move <paramref name="selected"/> (and leave the list at its ends), Page
    /// Up/Down, Home and End jump; a click selects a row, Confirm or a click on the selected row activates it.
    /// </summary>
    public ListRange BeginList(ReadOnlySpan<char> id, int count, ref int selected, float height, float rowHeight = 0)
    {
        var rect = Reserve(height);
        var widgetId = Id(id);
        var stateIndex = StateIndex(widgetId);
        ref var state = ref _states[stateIndex];
        if (rowHeight <= 0) rowHeight = Theme.RowHeight;
        var rows = new RectF(rect.X, rect.Y, rect.W - ListGutter(count, rowHeight, rect.H), rect.H);
        var page = Math.Max(1, (int)(rect.H / rowHeight) - 1);
        var activated = -1;
        var movedByKeys = false;
        Interaction i = default;
        if (count > 0)
        {
            selected = Math.Clamp(selected, 0, count - 1);
            // Up and Down belong to the list while there are rows that way; Confirm is the focused list's.
            var focused = _focus == widgetId && !Disabled;
            if (focused)
            {
                var before = selected;
                if (selected > 0 && Input.Take(NavAction.Up)) selected--;
                if (selected < count - 1 && Input.Take(NavAction.Down)) selected++;
                if (Input.KeyPressed(Key.PageUp)) selected = Math.Max(0, selected - page);
                if (Input.KeyPressed(Key.PageDown)) selected = Math.Min(count - 1, selected + page);
                if (Input.KeyPressed(Key.Home)) selected = 0;
                if (Input.KeyPressed(Key.End)) selected = count - 1;
                movedByKeys = selected != before;
            }
            i = Interact(widgetId, rows);
            var pointed = (int)MathF.Floor((_pointer.Y - rect.Y + state.Offset) / rowHeight);
            if (i.Hovered && Input.PointerPressed && pointed >= 0 && pointed < count)
            {
                state.Value = selected == pointed ? pointed : -1; // a click on the row that was already selected activates
                selected = pointed;
            }
            if (i.Activated) activated = !i.ByPointer ? selected : pointed == state.Value ? pointed : -1;
            if (movedByKeys)
            {
                ScrollIntoView(ref state, selected * rowHeight, (selected + 1) * rowHeight, rect.H);
            }
            else if (selected != state.Selected && !(i.Hovered && Input.PointerPressed))
            {
                // Chosen by the screen (the song played last, a new search): shown at once, with rows around it.
                ScrollIntoView(ref state, (selected - 2) * rowHeight, (selected + 3) * rowHeight, rect.H);
                state.Offset = state.Target = Math.Max(0, state.Target);
            }
            state.Selected = selected;
        }
        Scroll(ref state, rect, count * rowHeight, rowHeight);
        _list = new ListContext
        {
            Rect = rect,
            RowHeight = rowHeight,
            Offset = state.Offset,
            Selected = count > 0 ? selected : -1,
            Activated = activated,
            State = stateIndex,
            Count = count,
            Id = widgetId,
            Interaction = i,
        };
        Draw.Rect(Px(rect), Theme.Surface, Theme.Radius * Unit);
        PushClip(rect);
        Push(new Layout { Area = rows, Cursor = rows.Y, Scroll = -1 });
        var first = (int)(state.Offset / rowHeight);
        return new ListRange(first, Math.Min(count, (int)MathF.Ceiling((state.Offset + rect.H) / rowHeight)));
    }

    /// <summary>The room a list keeps for its scrollbar: none while all rows fit.</summary>
    private float ListGutter(int count, float rowHeight, float height) => count * rowHeight > height + 0.5f ? Theme.ScrollbarWidth + Theme.Gap : 0;

    /// <summary>
    /// Draws the background of row <paramref name="index"/> and says where its content goes (draw it with
    /// <see cref="TextIn"/>). True when the row was activated.
    /// </summary>
    public bool ListRow(int index, out RectF content)
    {
        ref readonly var l = ref _list;
        var row = new RectF(l.Rect.X, l.Rect.Y + index * l.RowHeight - l.Offset, l.Rect.W - ListGutter(l.Count, l.RowHeight, l.Rect.H), l.RowHeight);
        if (index == l.Selected)
            SelectedRow(row, l.Interaction.Focused && FocusVisible);
        else if (l.Interaction.Hovered && row.Contains(_pointer.X, _pointer.Y))
            Draw.Rect(Px(row), Theme.Control, Theme.Radius * Unit);
        content = row.Inset(Theme.Padding, 0);
        return index == l.Activated;
    }

    /// <summary>A row that is one line of text.</summary>
    public bool ListRow(int index, ReadOnlySpan<char> text)
    {
        var activated = ListRow(index, out var content);
        TextIn(content, text, Disabled ? Theme.TextDisabled : Theme.Text);
        return activated;
    }

    public void EndList()
    {
        Pop(horizontal: false);
        ref readonly var l = ref _list;
        var track = new RectF(l.Rect.Right - Theme.ScrollbarWidth, l.Rect.Y, Theme.ScrollbarWidth, l.Rect.H);
        Scrollbar(Part(l.Id, ScrollbarPart), track, ref _states[l.State], l.Count * l.RowHeight, l.Rect.H);
        PopClip(); // (the chosen row shows the focus: no frame round the list)
    }

    // ---- Toasts --------------------------------------------------------------------------------------------------

    private readonly (string Text, ToastKind Kind, float Left)[] _toasts = new (string, ToastKind, float)[4];

    /// <summary>
    /// Shows a short message for a few seconds (the oldest gives way when there are too many). Toasts stack up from
    /// the bottom right, above the hint bar: titles, scores and the time live at the top of the screens.
    /// </summary>
    public void Toast(string text, ToastKind kind = ToastKind.Info, float seconds = 4)
    {
        var count = Toasts; // the showing ones are at the front, oldest first
        if (count == _toasts.Length)
        {
            Array.Copy(_toasts, 1, _toasts, 0, --count);
        }
        _toasts[count] = (text, kind, seconds);
    }

    /// <summary>How many toasts are showing.</summary>
    public int Toasts
    {
        get { var n = 0; foreach (var t in _toasts) if (t.Left > 0) n++; return n; }
    }

    private void DrawToasts()
    {
        const float width = 460, height = 44;
        var y = Height - Theme.HintBarHeight - Theme.Padding - height;
        for (var i = 0; i < _toasts.Length; i++)
        {
            ref var t = ref _toasts[i];
            if (t.Left <= 0) continue;
            var alpha = Math.Clamp(t.Left / 0.3f, 0, 1); // fades out at the end
            var rect = new RectF(Width - width - Theme.Padding, y, width, height);
            var color = t.Kind switch { ToastKind.Good => Theme.Good, ToastKind.Warning => Theme.Warn, ToastKind.Error => Theme.Bad, _ => Theme.Accent };
            Draw.Rect(Px(rect), Theme.ControlActive with { W = alpha }, Theme.Radius * Unit);
            Draw.Rect(Px(new RectF(rect.X + 6, rect.Y + 8, 4, rect.H - 16)), color with { W = alpha }, 2 * Unit);
            TextIn(new RectF(rect.X + 20, rect.Y, rect.W - 20 - Theme.Padding, rect.H), t.Text, Theme.Text with { W = alpha });
            y -= height + Theme.Gap;
            t.Left -= _dt;
            if (t.Left <= 0) t.Text = ""; // let the string go
        }
        // Close the gaps expired toasts left.
        var write = 0;
        for (var i = 0; i < _toasts.Length; i++)
            if (_toasts[i].Left > 0) _toasts[write++] = _toasts[i];
        for (; write < _toasts.Length; write++) _toasts[write] = ("", ToastKind.Info, 0);
    }

    // ---- Tips ----------------------------------------------------------------------------------------------------

    /// <summary>How long (s) the pointer rests on a thing before its tip shows.</summary>
    public const float TipDelay = 0.5f;
    private readonly char[] _tip = new char[96];
    private int _tipLength;
    private uint _tipOf;
    private bool _tipSeen;
    private float _tipTime;
    private RectF _tipAt;

    /// <summary>
    /// Says in words what the thing at <paramref name="rect"/> does: shown beside it once the pointer has rested on
    /// it for <see cref="TipDelay"/>, gone with a press or when the pointer leaves. For what has no words of its own
    /// (an icon button); a disabled one has its tip too. Empty <paramref name="text"/>: no tip.
    /// </summary>
    public void Tip(uint id, RectF rect, ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || Input.Device != NavDevice.Pointer || !Hit(rect)) return;
        if (_tipOf != id) (_tipOf, _tipTime) = (id, 0);
        if (Input.PointerDown) _tipTime = float.NegativeInfinity; // it was pressed: nothing to explain until the pointer comes again
        _tipSeen = true;
        _tipAt = rect;
        _tipLength = Math.Min(text.Length, _tip.Length);
        text[.._tipLength].CopyTo(_tip);
    }

    /// <summary>The tip that is showing ("" when none): for tests.</summary>
    public ReadOnlySpan<char> ShownTip => _tipSeen && _tipTime >= TipDelay ? _tip.AsSpan(0, _tipLength) : default;

    private void DrawTip()
    {
        if (!_tipSeen) { _tipOf = 0; return; }
        _tipTime += _dt;
        if (_tipTime < TipDelay) return;
        var text = _tip.AsSpan(0, _tipLength);
        const float pad = 10, gap = 6;
        float w = TextWidth(text, TextStyle.Small) + 2 * pad, h = Theme.SmallSize * 2;
        // Under the thing, centred on it; over it where there is no room below; never off the window.
        var x = Math.Clamp(_tipAt.CenterX - w / 2, 4, Math.Max(4, Width - w - 4));
        var y = _tipAt.Bottom + gap + h <= Height - 4 ? _tipAt.Bottom + gap : _tipAt.Y - gap - h;
        var box = Px(new RectF(x, y, w, h));
        Draw.Shadow(box, Theme.Shadow, Theme.Radius * Unit, blur: 10 * Unit, dy: 3 * Unit);
        Draw.Rect(box, Theme.ControlActive, Theme.Radius * Unit);
        TextIn(new RectF(x, y, w, h), text, Theme.Text, TextStyle.Small, Align.Center);
    }

    // ---- Hint bar ------------------------------------------------------------------------------------------------

    // Words, not arrows: the bundled font has no arrow glyphs.
    private string KeyName(NavAction action) => Strings[action switch
    {
        NavAction.Up or NavAction.Down => "ui.key.updown",
        NavAction.Left or NavAction.Right => "ui.key.leftright",
        NavAction.Next or NavAction.Previous => "ui.key.tab",
        NavAction.Confirm => "ui.key.enter",
        _ => "ui.key.esc",
    }];

    private float KeyCapWidth(ReadOnlySpan<char> name) => TextWidth(name, TextStyle.Small) + 12;

    /// <summary>A key's cap with its name at <paramref name="x"/>, in the middle of <paramref name="band"/>'s height.</summary>
    private void KeyCap(float x, RectF band, ReadOnlySpan<char> name, bool lit = false)
    {
        var width = KeyCapWidth(name);
        var height = Math.Min(22, band.H);
        Draw.Rect(Px(new RectF(x, band.CenterY - height / 2, width, height)), lit ? Theme.ControlActive : Theme.Hairline, 2 * Unit);
        TextIn(new RectF(x, band.Y, width, band.H), name, Theme.Text, TextStyle.Small, Align.Center);
    }

    /// <summary>
    /// Keys and what they do, as the hint bar writes them, ending at <paramref name="band"/>'s right edge: for a
    /// screen without a hint bar (the picture has the window's whole height). <paramref name="hints"/>: a key's
    /// name and the string table's key of its deed.
    /// </summary>
    public void KeyHints(RectF band, ReadOnlySpan<(string Key, string Text)> hints)
    {
        const float gap = 6, apart = 16;
        var total = 0f;
        foreach (var (key, text) in hints) total += KeyCapWidth(key) + gap + TextWidth(Strings[text], TextStyle.Small) + apart;
        var x = band.Right - (total - apart);
        foreach (var (key, text) in hints)
        {
            KeyCap(x, band, key);
            x += KeyCapWidth(key) + gap;
            var words = Strings[text];
            var width = TextWidth(words, TextStyle.Small);
            TextIn(new RectF(x, band.Y, width + 2, band.H), words, Theme.TextDim, TextStyle.Small);
            x += width + apart;
        }
    }

    /// <summary>
    /// The bar at the bottom that says what the controls do here. Confirm and Back entries can be clicked, so a
    /// screen can be left with the mouse alone.
    /// </summary>
    public void HintBar(ReadOnlySpan<NavHint> hints)
    {
        var bar = new RectF(0, Height - Theme.HintBarHeight, Width, Theme.HintBarHeight);
        Draw.Rect(Px(bar), Theme.Bar);
        Draw.Rect(Px(bar) with { H = Line }, Theme.Hairline);
        var x = bar.X + Theme.Padding;
        var guitar = GuitarStrings;
        foreach (var hint in hints)
        {
            var start = x;
            var text = Strings[hint.Text];
            var clickable = hint.Action is NavAction.Confirm or NavAction.Back;
            var hovered = false;
            // The key's name, unless the guitar is what's being used.
            if (guitar is null || Input.Device != NavDevice.Guitar)
            {
                var name = KeyName(hint.Action);
                var nameWidth = KeyCapWidth(name);
                hovered = clickable && Input.PointerInside && new RectF(x, bar.Y, nameWidth + 6 + TextWidth(text, TextStyle.Small), bar.H).Contains(_pointer.X, _pointer.Y);
                KeyCap(x, bar, name, hovered);
                x += nameWidth + 6;
            }
            // The strings that do it, in their colours.
            if (guitar is not null)
            {
                x = StringChip(x, bar, hint.Action, guitar);
                var other = hint.Action switch { NavAction.Up => NavAction.Down, NavAction.Left => NavAction.Right, _ => hint.Action };
                if (other != hint.Action) x = StringChip(x, bar, other, guitar);
            }
            var textWidth = TextWidth(text, TextStyle.Small);
            TextIn(new RectF(x, bar.Y, textWidth + 2, bar.H), text, Theme.TextDim, TextStyle.Small);
            x += textWidth;
            if (hovered && Input.PointerPressed) Input.Push(hint.Action, NavDevice.Pointer);
            if (x == start) continue;
            x += Theme.Padding * 1.5f;
        }
    }

    /// <summary>
    /// The player's open strings by name ("E", "A", ...), lowest first, while the guitar works as a controller: the
    /// hint bar then shows which string does what (see <see cref="GuitarButtons"/>). Null: no guitar hints.
    /// </summary>
    public IReadOnlyList<string>? GuitarStrings { get; set; }

    /// <summary>A chip in the colour of the string that does <paramref name="action"/>, with its note; returns where the next thing goes.</summary>
    private float StringChip(float x, RectF bar, NavAction action, IReadOnlyList<string> strings)
    {
        var s = GuitarButtons.String(action, strings.Count);
        if (s < 0) return x;
        var chip = new RectF(x, bar.CenterY - 11, 26, 22);
        Draw.Rect(Px(chip), Theme.Strings.Color(s, strings.Count), 4 * Unit);
        TextIn(chip, strings[s], Theme.Background, TextStyle.Small, Align.Center);
        return x + chip.W + 4;
    }
}
