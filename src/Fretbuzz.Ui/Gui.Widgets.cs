using Fretbuzz.Ui.Guitar;
using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Ui;

/// <summary>The rows a list should draw this frame: <see cref="First"/> up to, not including, <see cref="End"/>.</summary>
public readonly record struct ListRange(int First, int End);

public enum ToastKind { Info, Good, Warning, Error }

/// <summary>An entry of the hint bar: what <see cref="Action"/> does on this screen (<see cref="Text"/> is a string table key).</summary>
public readonly record struct NavHint(NavAction Action, string Text);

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
        Draw.Rect(Px(rect) with { H = MathF.Max(1, MathF.Round(Unit)) }, Theme.Control);
    }

    // ---- Controls ------------------------------------------------------------------------------------------------

    /// <summary>
    /// A button; true in the frame it is activated. <paramref name="primary"/>: the one thing a screen is there for
    /// (Play, Start, Next), filled in the accent colour; at most one per screen.
    /// </summary>
    public bool Button(ReadOnlySpan<char> label, bool primary = false)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        if (primary && !Disabled)
        {
            var accent = Theme.Accent;
            var fill = i.Held ? Vector4.Lerp(accent, Theme.Background, 0.25f) : i.Hovered || (i.Focused && FocusVisible) ? Vector4.Lerp(accent, Theme.Text, 0.18f) : Vector4.Lerp(accent, Theme.Background, 0.12f);
            Draw.Rect(Px(rect), fill, Theme.Radius * Unit);
            TextIn(rect.Inset(Theme.Padding, 0), Visible(label), Theme.Background, TextStyle.Body, Align.Center);
            if (i.Focused && FocusVisible) Draw.Border(Px(rect), Theme.Text, MathF.Max(1, MathF.Round(Theme.FocusWidth * Unit)), Theme.Radius * Unit);
            return i.Activated;
        }
        Draw.Rect(Px(rect), Fill(i), Theme.Radius * Unit);
        TextIn(rect.Inset(Theme.Padding, 0), Visible(label), Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Body, Align.Center);
        FocusMark(rect, i);
        return i.Activated;
    }

    /// <summary>The frame every setting row shares: a background, the label on the left; returns where the value goes.</summary>
    private RectF SettingRow(RectF rect, ReadOnlySpan<char> label, in Interaction i)
    {
        Draw.Rect(Px(rect), Fill(i), Theme.Radius * Unit);
        var inner = rect.Inset(Theme.Padding, 0);
        var split = MathF.Round(inner.W * 0.42f);
        TextIn(new RectF(inner.X, inner.Y, split - Theme.Gap, inner.H), Visible(label), Disabled ? Theme.TextDisabled : Theme.Text);
        FocusMark(rect, i);
        return new RectF(inner.X + split, inner.Y, inner.W - split, inner.H);
    }

    /// <summary>An on/off setting; true when it changed.</summary>
    public bool Toggle(ReadOnlySpan<char> label, ref bool value)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        if (i.Activated) value = !value;
        var area = SettingRow(rect, label, i);
        float w = 44, h = 22;
        var track = new RectF(area.Right - w, area.CenterY - h / 2, w, h);
        Draw.Rect(Px(track), value ? Theme.Accent : Theme.Inset, h * Unit / 2);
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
        if (_adjusting == id && !i.Focused) _adjusting = 0;
        if (i.Activated && !i.ByPointer) _adjusting = _adjusting == id ? 0 : id;
        if (i.Focused)
        {
            // A controller that doesn't repeat (the guitar) moves in larger steps.
            var move = Input.Device == NavDevice.Guitar ? Math.Max(keyStep, MathF.Round((max - min) / 24 / step) * step) : keyStep;
            if (Input.Take(NavAction.Left)) next -= move;
            if (Input.Take(NavAction.Right)) next += move;
            if (_adjusting == id)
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
    /// One of a few options: Left and Right (or Confirm, or a click on an arrow) step through them, around the end.
    /// True when it changed.
    /// </summary>
    public bool Choice(ReadOnlySpan<char> label, ref int index, IReadOnlyList<string> options)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var area = SettingRow(rect, label, i);
        var count = options.Count;
        var step = 0;
        if (i.Focused)
        {
            if (Input.Take(NavAction.Left)) step--;
            if (Input.Take(NavAction.Right)) step++;
        }
        if (i.Activated) step += i.ByPointer && _pointer.X < area.CenterX ? -1 : 1;
        var changed = step != 0 && count > 1;
        if (changed) index = ((index + step) % count + count) % count;

        var color = Disabled ? Theme.TextDisabled : Theme.TextDim;
        const float arrow = 24;
        TextIn(new RectF(area.X, area.Y, arrow, area.H), "<", color, TextStyle.Body, Align.Center);
        TextIn(new RectF(area.Right - arrow, area.Y, arrow, area.H), ">", color, TextStyle.Body, Align.Center);
        if (index >= 0 && index < count)
            TextIn(new RectF(area.X + arrow, area.Y, area.W - 2 * arrow, area.H), options[index], Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Body, Align.Center);
        return changed;
    }

    /// <summary>Reads the system clipboard, for pasting into a text field with Ctrl+V (null: no pasting).</summary>
    public Func<string>? Clipboard { get; set; }

    /// <summary>
    /// A line of text to edit. Enter or a click starts typing (Space doesn't: it is a character); Enter, Escape or leaving the field ends it. Ctrl+V pastes. True
    /// when the text changed.
    /// </summary>
    public bool TextField(ReadOnlySpan<char> label, TextBuffer text)
    {
        var rect = Reserve();
        var id = Id(label);
        var i = Interact(id, rect);
        var area = SettingRow(rect, label, i);
        var changed = false;
        if (_editing == id && !i.Focused) _editing = 0;
        if (_editing == id)
        {
            foreach (var c in Input.Text) changed |= text.Insert(c);
            if (Input.KeyPressed(Key.V, KeyMods.Ctrl) && Clipboard?.Invoke() is { } pasted)
                foreach (var c in pasted) if (!char.IsControl(c)) changed |= text.Insert(c);
            if (Input.KeyPressed(Key.Backspace)) changed |= text.Remove(before: true);
            if (Input.KeyPressed(Key.Delete)) changed |= text.Remove(before: false);
            if (Input.KeyPressed(Key.Left)) text.Cursor = Math.Max(0, text.Cursor - 1);
            if (Input.KeyPressed(Key.Right)) text.Cursor = Math.Min(text.Length, text.Cursor + 1);
            if (Input.KeyPressed(Key.Home)) text.Cursor = 0;
            if (Input.KeyPressed(Key.End)) text.Cursor = text.Length;
            if (Input.KeyPressed(Key.Enter) || Input.KeyPressed(Key.KeypadEnter) || Input.KeyPressed(Key.Escape)) _editing = 0;
        }
        else if (i.Activated && (i.ByPointer || !Input.KeyPressed(Key.Space)))
        {
            // Enter or a click starts typing, Space doesn't: its character can arrive frames after the key (input
            // methods deliver text on their own schedule) and would end up in the text.
            _editing = id;
            text.Cursor = text.Length;
        }
        if (_editing == id) _editingSeen = true;

        var box = new RectF(area.X, area.CenterY - 14, area.W, 28);
        Draw.Rect(Px(box), Theme.Inset, 4 * Unit);
        if (_editing == id) Draw.Border(Px(box), Theme.Accent, MathF.Max(1, MathF.Round(Unit)), 4 * Unit);
        var inner = box.Inset(8, 0);
        // Keep the cursor in sight: show the end of the text before it when it is too long.
        var before = TextWidth(text.Span[..Math.Min(text.Cursor, text.Length)]);
        var shift = _editing == id ? Math.Max(0, before - inner.W + 2) : 0;
        Draw.PushClip(Px(inner));
        TextIn(new RectF(inner.X - shift, inner.Y, 1e5f, inner.H), text.Span, Disabled ? Theme.TextDisabled : Theme.Text);
        if (_editing == id) Draw.Rect(Px(new RectF(inner.X - shift + before, inner.CenterY - 9, 1.5f, 18)), Theme.Text);
        Draw.PopClip();
        return changed;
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
        var rect = Reserve(Theme.RowHeight * 0.7f);
        var split = MathF.Round(rect.W * 0.42f);
        TextIn(new RectF(rect.X, rect.Y, split - Theme.Gap, rect.H), label, Theme.TextDim);
        var bar = new RectF(rect.X + split, rect.CenterY - 5, rect.W - split, 10);
        level = Math.Clamp(level, 0, 1);
        Draw.Rect(Px(bar), Theme.Inset, 3 * Unit);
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
        var rows = new RectF(rect.X, rect.Y, rect.W - Theme.ScrollbarWidth - Theme.Gap, rect.H);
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
            if (movedByKeys) // keep the selection in view
            {
                if (selected * rowHeight < state.Offset) state.Offset = selected * rowHeight;
                else if ((selected + 1) * rowHeight > state.Offset + rect.H) state.Offset = (selected + 1) * rowHeight - rect.H;
            }
            if (Hit(rect) && Input.Wheel != 0)
            {
                state.Offset -= Input.Wheel * rowHeight * 3;
                Input.Wheel = 0;
            }
        }
        state.Offset = Math.Clamp(state.Offset, 0, Math.Max(0, count * rowHeight - rect.H));
        _list = new ListContext
        {
            Rect = rect, RowHeight = rowHeight, Offset = state.Offset, Selected = count > 0 ? selected : -1, Activated = activated, State = stateIndex,
            Count = count, Id = widgetId, Interaction = i,
        };
        Draw.Rect(Px(rect), Theme.Surface, Theme.Radius * Unit);
        PushClip(rect);
        Push(new Layout { Area = rows, Cursor = rows.Y, Scroll = -1 });
        var first = (int)(state.Offset / rowHeight);
        return new ListRange(first, Math.Min(count, (int)MathF.Ceiling((state.Offset + rect.H) / rowHeight)));
    }

    /// <summary>
    /// Draws the background of row <paramref name="index"/> and says where its content goes (draw it with
    /// <see cref="TextIn"/>). True when the row was activated.
    /// </summary>
    public bool ListRow(int index, out RectF content)
    {
        ref readonly var l = ref _list;
        var row = new RectF(l.Rect.X, l.Rect.Y + index * l.RowHeight - l.Offset, l.Rect.W - Theme.ScrollbarWidth - Theme.Gap, l.RowHeight);
        if (index == l.Selected)
            Draw.Rect(Px(row), l.Interaction.Focused && FocusVisible ? Theme.Accent with { W = 0.35f } : Theme.ControlActive, Theme.Radius * Unit);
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
        Scrollbar(l.Id + 1, track, ref _states[l.State].Offset, l.Count * l.RowHeight, l.Rect.H);
        PopClip();
        FocusMark(l.Rect, l.Interaction);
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

    // ---- Hint bar ------------------------------------------------------------------------------------------------

    // Words, not arrows: the bundled font has no arrow glyphs.
    private static string KeyName(NavAction action) => action switch
    {
        NavAction.Up or NavAction.Down => "Up / Down", NavAction.Left or NavAction.Right => "Left / Right",
        NavAction.Next or NavAction.Previous => "Tab", NavAction.Confirm => "Enter", _ => "Esc",
    };

    /// <summary>
    /// The bar at the bottom that says what the controls do here. Confirm and Back entries can be clicked, so a
    /// screen can be left with the mouse alone.
    /// </summary>
    public void HintBar(ReadOnlySpan<NavHint> hints)
    {
        var bar = new RectF(0, Height - Theme.HintBarHeight, Width, Theme.HintBarHeight);
        Draw.Rect(Px(bar), Theme.Surface);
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
                var nameWidth = TextWidth(name, TextStyle.Small) + 12;
                hovered = clickable && Input.PointerInside && new RectF(x, bar.Y, nameWidth + 6 + TextWidth(text, TextStyle.Small), bar.H).Contains(_pointer.X, _pointer.Y);
                Draw.Rect(Px(new RectF(x, bar.CenterY - 11, nameWidth, 22)), hovered ? Theme.ControlActive : Theme.Control, 4 * Unit);
                TextIn(new RectF(x, bar.Y, nameWidth, bar.H), name, Theme.Text, TextStyle.Small, Align.Center);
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
