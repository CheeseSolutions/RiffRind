using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

public enum Align { Left, Center, Right }

/// <summary>
/// The UI context: immediate mode, so a screen calls its widgets every frame (<c>if (ui.Button("Play")) …</c>) and
/// keeps its own state. Between <see cref="Begin"/> and <see cref="End"/> the widgets lay themselves out, react to
/// <see cref="Input"/> and write into <see cref="Draw"/>.
/// <para>
/// Layout is in units: <see cref="ReferenceHeight"/> units are the window's height at <see cref="Scale"/> 1, so a
/// screen looks the same at any resolution and a larger scale makes everything bigger. Widgets take their place
/// from the innermost panel, row or scroll area.
/// </para>
/// <para>
/// One widget has the focus. Arrow actions move it to the nearest widget in that direction, Next / Previous in
/// order; Confirm activates it. The pointer works alongside: hovering highlights, clicking activates.
/// </para>
/// </summary>
public sealed partial class Gui
{
    /// <summary>Units in the window's height at scale 1.</summary>
    public const float ReferenceHeight = 720;

    private struct Layout
    {
        public RectF Area;
        public float Cursor, Gap, ContentStart;
        public bool Horizontal;
        /// <summary>A group's column: its setting rows have no boxes of their own, a hairline parts them.</summary>
        public bool Flat;
        /// <summary>A row of actions: each takes the width it needs, from the left; a destructive one stands at the right end.</summary>
        public bool Natural;
        /// <summary>A row with tools at its end: its control leaves Left and Right to the way between them.</summary>
        public bool Tools;
        public int WidthStart, WidthCount, Index, Scroll;
        public RectF View;
        public uint Id;
        /// <summary>How far down the tallest of the columns side by side reaches so far (<see cref="BeginColumn"/>).</summary>
        public float ColumnsEnd;
    }

    private struct Focusable
    {
        public uint Id;
        public RectF Rect, View;
        public int Scroll;
    }

    private struct WidgetState
    {
        public uint Id;
        public float Offset, Content;
        /// <summary>Where a scrolled view is going (<see cref="Offset"/> eases to it).</summary>
        public float Target;
        /// <summary>The offset a scroll area's content was laid out at this frame (<see cref="Offset"/> moves on at its end).</summary>
        public float Laid;
        /// <summary>A card's height as it was laid out last.</summary>
        public float Extent;
        public int Value;
        /// <summary>The row a list had selected when it was drawn last.</summary>
        public int Selected;
        public long Frame;
    }

    private readonly Layout[] _layouts = new Layout[16];
    private readonly float[] _widths = new float[128];
    private readonly Focusable[] _focusables = new Focusable[512];
    private readonly WidgetState[] _states = new WidgetState[128];
    private readonly uint[] _ids = new uint[16];
    private readonly RectF[] _clips = new RectF[16];
    private int _layoutDepth, _widthCount, _focusableCount, _idDepth, _clipDepth, _disabled, _disabledDepth;
    private long _frame;
    private uint _focus, _active, _defaultFocus, _editing, _adjusting;
    private bool _focusSeen, _defaultNext, _editingSeen, _focusNext, _groupMark, _textFocused;
    private float _caretTime;
    private Vector2 _pointer;
    private float _dt;

    public Gui(Font font, NavInput? input = null)
    {
        Font = font;
        Input = input ?? new NavInput();
    }

    public Font Font { get; }
    public NavInput Input { get; }
    public DrawList Draw { get; } = new();
    public Theme Theme { get; set; } = Theme.Dark;
    public Strings Strings { get; set; } = new();
    /// <summary>The UI scale setting: 1 is the designed size.</summary>
    public float Scale { get; set; } = 1;

    /// <summary>Pixels per unit this frame.</summary>
    public float Unit { get; private set; } = 1;
    /// <summary>The window in units.</summary>
    public float Width { get; private set; }
    public float Height { get; private set; }
    public RectF Screen => new(0, 0, Width, Height);
    /// <summary>The screen without the hint bar at the bottom.</summary>
    public RectF Content => new(0, 0, Width, Height - Theme.HintBarHeight);
    /// <summary>Where a screen lays itself out: <see cref="Content"/> inside the screens' margins.</summary>
    public RectF Page
    {
        get
        {
            var content = Content;
            var top = (_headerHeight > 0 ? _headerHeight + Theme.PageMargin * 0.7f : 20) + _pageTabs;
            var side = _headerHeight > 0 ? Theme.PageMargin : 24;
            return new RectF(content.X + side, content.Y + top, content.W - 2 * side, content.H - top - 20);
        }
    }
    /// <summary>The height of the header drawn this frame (<see cref="PageHeader"/>, <see cref="Banner"/>); 0 without one.</summary>
    private float _headerHeight;
    /// <summary>The height <see cref="PageTabs"/> took from the top of <see cref="Page"/> this frame.</summary>
    private float _pageTabs;

    /// <summary>A column of at most <paramref name="maxWidth"/> centred on <see cref="Page"/> (a list, a form).</summary>
    public RectF Column(float maxWidth)
    {
        var page = Page;
        var width = Math.Min(maxWidth, page.W);
        return new RectF(page.X + (page.W - width) / 2, page.Y, width, page.H);
    }

    /// <summary>The widget that has the focus (0: none). Set it to restore a screen's focus.</summary>
    public uint Focus { get => _focus; set => _focus = value; }
    /// <summary>Whether the focus mark shows: not while the pointer is the device in use.</summary>
    public bool FocusVisible => Input.Device != NavDevice.Pointer;
    /// <summary>A text field is being edited: keys are text, and other controllers should stay quiet.</summary>
    public bool WantsText => _editing != 0;
    /// <summary>Whether the text field called <paramref name="label"/> (in the current id scope) is being typed into: its text isn't final yet.</summary>
    public bool Typing(ReadOnlySpan<char> label) => _editing != 0 && _editing == Id(label);
    /// <summary>A text field has the focus or is being edited: typed characters are asked for (one starts the typing).</summary>
    public bool AcceptsText => _editing != 0 || _textFocused;
    /// <summary>The text field being edited, in pixels: where an input method shows what it composes.</summary>
    public RectF TextArea { get; private set; }
    /// <summary>The pointer is over a field text is typed into, this frame: the window shows the text cursor there.</summary>
    public bool OverText { get; private set; }

    /// <summary>The app's logo as a texture; without one the banner has the name alone.</summary>
    public TextureHandle Logo { get; set; }

    /// <summary>The icon atlas as a texture (<see cref="IconAtlas"/>); without one no icon is drawn (tests, tools).</summary>
    public TextureHandle Icons { get; set; }
    /// <summary>Whether things move by themselves (a blinking caret, transitions). Off for stills that are compared, and for who asks for less motion.</summary>
    public bool Animate { get; set; } = true;

    /// <summary>
    /// Starts a frame for a framebuffer of <paramref name="widthPx"/>×<paramref name="heightPx"/> pixels.
    /// <paramref name="pointerScale"/> is pixels per window unit (above 1 on high-density displays).
    /// </summary>
    public void Begin(int widthPx, int heightPx, float dt, float pointerScale = 1)
    {
        _frame++;
        _dt = dt;
        Unit = Math.Max(0.05f, heightPx / ReferenceHeight * Scale);
        Width = widthPx / Unit;
        Height = heightPx / Unit;
        Draw.Clear();
        Input.BeginFrame(typing: _editing != 0);
        _pointer = Input.Pointer * pointerScale / Unit;
        _layoutDepth = _widthCount = _focusableCount = _idDepth = _clipDepth = _disabled = _disabledDepth = 0;
        _focusSeen = _defaultNext = _editingSeen = _textFocused = false;
        _defaultFocus = 0;
        _headerHeight = 0;
        _pageTabs = 0;
        _pointerScale = Math.Max(0.05f, pointerScale);
        _frameHoleCount = 0;
        _captionBand = default;
        _tipSeen = false;
        OverText = false;
    }

    /// <summary>Ends the frame: moves the focus by what's left of the navigation input and draws the toasts.</summary>
    public void End()
    {
        if (_layoutDepth != 0) throw new InvalidOperationException("A panel, row, scroll area or list wasn't ended.");
        MoveFocus();
        EndFrame();
        DrawPopup();
        DrawTip();
        DrawToasts();
        if (!Input.PointerDown) _active = 0;
        if (!_editingSeen) _editing = 0;
        Input.EndFrame();
    }

    /// <summary>True if Back was pressed and no widget used it; a screen calls this last and leaves.</summary>
    public bool Back() => Input.Take(NavAction.Back);

    // ---- Identity ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The id of a widget labelled <paramref name="label"/> here. Labels must differ within a panel; text after
    /// "##" counts for the id but isn't shown ("Delete##3"), and <see cref="PushId(int)"/> tells repeated groups apart.
    /// After "###" the id is only what follows: a button whose words change keeps the focus ("Listen###listen",
    /// "Stop###listen").
    /// </summary>
    public uint Id(ReadOnlySpan<char> label)
    {
        var own = label.IndexOf("###");
        if (own >= 0) label = label[own..];
        var hash = _idDepth > 0 ? _ids[_idDepth - 1] : 2166136261u;
        foreach (var c in label) hash = (hash ^ c) * 16777619u;
        return hash == 0 ? 1 : hash;
    }

    public void PushId(int index)
    {
        var hash = ((_idDepth > 0 ? _ids[_idDepth - 1] : 2166136261u) ^ (uint)index) * 16777619u;
        _ids[_idDepth++] = hash * 16777619u + 1;
    }

    public void PushId(ReadOnlySpan<char> name)
    {
        var id = Id(name); // before the depth changes: the id builds on the enclosing one
        _ids[_idDepth++] = id;
    }

    public void PopId() => _idDepth--;

    private static ReadOnlySpan<char> Visible(ReadOnlySpan<char> label)
    {
        var at = label.IndexOf("##");
        return at < 0 ? label : label[..at];
    }

    /// <summary>The slot that keeps a widget's state between frames (the one unused longest is taken over).</summary>
    private int StateIndex(uint id)
    {
        var oldest = 0;
        for (var i = 0; i < _states.Length; i++)
        {
            if (_states[i].Id == id) { _states[i].Frame = _frame; return i; }
            if (_states[i].Frame < _states[oldest].Frame) oldest = i;
        }
        _states[oldest] = new WidgetState { Id = id, Frame = _frame };
        return oldest;
    }

    private ref WidgetState State(uint id) => ref _states[StateIndex(id)];

    // ---- Layout --------------------------------------------------------------------------------------------------

    /// <summary>
    /// Starts a column at <paramref name="area"/>: widgets stack downwards and take its width. With
    /// <paramref name="frame"/> it gets a background and padding.
    /// </summary>
    public void BeginPanel(RectF area, bool frame = false)
    {
        if (frame)
        {
            PanelBox(area);
            area = area.Inset(Theme.Padding);
        }
        var inside = _layoutDepth > 0; // a panel inside a scroll area scrolls with it
        Push(new Layout { Area = area, Cursor = area.Y, Gap = Theme.Gap, Scroll = inside ? Current.Scroll : -1, View = inside ? Current.View : default });
    }

    public void EndPanel() => Pop(horizontal: false);

    /// <summary>
    /// Starts column <paramref name="index"/> of <paramref name="count"/> equal ones side by side in the current
    /// column, each as high as what is put in it. After the last one, <see cref="EndColumns"/> goes on below the tallest.
    /// </summary>
    public void BeginColumn(int index, int count)
    {
        var l = Current;
        var width = (l.Area.W - Theme.Gap * (count - 1)) / count;
        var area = new RectF(l.Area.X + index * (width + Theme.Gap), l.Cursor, width, Math.Max(0, l.Area.Bottom - l.Cursor));
        Push(new Layout { Area = area, Cursor = area.Y, Gap = l.Gap, Scroll = l.Scroll, View = l.View });
    }

    public void EndColumn()
    {
        var end = Current.Cursor;
        Pop(horizontal: false);
        Current.ColumnsEnd = Math.Max(Current.ColumnsEnd, end);
    }

    public void EndColumns()
    {
        ref var l = ref Current;
        l.Cursor = Math.Max(l.Cursor, l.ColumnsEnd);
        l.ColumnsEnd = 0;
    }

    /// <summary>
    /// Starts a row in the current column: the next widgets sit side by side. A positive width is in units; 0 (or a
    /// negative weight) shares what's left. A negative <paramref name="height"/> is the theme's row height.
    /// </summary>
    public void BeginRow(ReadOnlySpan<float> widths, float height = -1)
    {
        var area = Reserve(height);
        var gap = Theme.Gap;
        float taken = gap * (widths.Length - 1), weights = 0;
        foreach (var w in widths)
            if (w > 0) taken += w; else weights += w == 0 ? 1 : -w;
        var share = weights > 0 ? Math.Max(0, area.W - taken) / weights : 0;
        var start = _widthCount;
        foreach (var w in widths) _widths[_widthCount++] = w > 0 ? w : share * (w == 0 ? 1 : -w);
        Push(new Layout { Area = area, Cursor = area.X, Gap = gap, Horizontal = true, WidthStart = start, WidthCount = widths.Length, Scroll = Current.Scroll, View = Current.View });
    }

    public void EndRow() => Pop(horizontal: true);

    /// <summary>
    /// Starts a row of one control and <paramref name="tools"/> small icon buttons at its end (<see cref="RowTool"/>):
    /// what is done to the thing the control chooses stands right beside it (test this output, look for devices
    /// again, add / edit / delete a tuning). In a group the row stays one of its flat rows.
    /// </summary>
    public void BeginToolRow(int tools)
    {
        var flat = Current.Flat;
        var area = Reserve();
        if (flat) Draw.Rect(Px(new RectF(area.X, area.Y, area.W, 0)) with { H = Line }, Theme.Hairline);
        var start = _widthCount;
        var room = tools * RowToolSize + (flat ? RowToolEdge : 0);
        _widths[_widthCount++] = Math.Max(0, area.W - room);
        for (var k = 0; k < tools; k++) _widths[_widthCount++] = RowToolSize;
        Push(new Layout { Area = area, Cursor = area.X, Gap = 0, Horizontal = true, Flat = flat, Tools = true, WidthStart = start, WidthCount = tools + 1, Scroll = Current.Scroll, View = Current.View });
    }

    /// <summary>One of a tool row's icon buttons; <paramref name="name"/> says what it does. True when activated.</summary>
    public bool RowTool(Icon icon, ReadOnlySpan<char> name, bool danger = false, ReadOnlySpan<char> tip = default)
    {
        var cell = Reserve();
        return IconButton(new RectF(cell.X + RowToolGap, cell.CenterY - RowToolButton / 2, RowToolButton, RowToolButton), icon, name, danger, tip);
    }

    public void EndToolRow() => Pop(horizontal: true);
    /// <summary>A row tool's cell and its button (units), the gap before it, and the room kept at a group's edge.</summary>
    private const float RowToolSize = 38, RowToolButton = 32, RowToolGap = 6, RowToolEdge = 8;

    /// <summary>
    /// Starts a column of <paramref name="height"/> units that scrolls when its content is taller. The focused
    /// widget is kept in view; the wheel and the scrollbar scroll too.
    /// </summary>
    public void BeginScroll(ReadOnlySpan<char> id, float height)
    {
        var view = Reserve(height);
        var widgetId = Id(id);
        var state = StateIndex(widgetId);
        PushClip(view);
        var offset = _states[state].Laid = _states[state].Offset;
        // Room for the scrollbar only while there is one: what fits reaches the view's right edge, as everything
        // around it does. (By the last frame's content; once there, the room stays until a row's height is to spare,
        // so text that wraps differently in the narrower column can't make it come and go.)
        ref var scrolled = ref _states[state];
        var bar = scrolled.Value != 0 ? scrolled.Content > view.H - Theme.RowHeight : scrolled.Content > view.H + 0.5f;
        scrolled.Value = bar ? 1 : 0;
        Push(new Layout
        {
            Area = new RectF(view.X, view.Y, view.W - (bar ? Theme.ScrollbarWidth + Theme.Gap : 0), 1e6f),
            Cursor = view.Y - offset,
            ContentStart = view.Y - offset,
            Gap = Theme.Gap,
            Scroll = state,
            View = view,
            Id = widgetId,
        });
    }

    /// <summary>Ends the scrolling column; returns how high its content is (units), for a panel that is only as high as it needs to be.</summary>
    public float EndScroll()
    {
        var l = Current;
        Pop(horizontal: false);
        ref var state = ref _states[l.Scroll];
        state.Content = Math.Max(0, l.Cursor - l.Gap - l.ContentStart);
        Scroll(ref state, l.View, state.Content, Theme.RowHeight);
        var content = state.Content;
        Scrollbar(Part(l.Id, ScrollbarPart), new RectF(l.View.Right - Theme.ScrollbarWidth, l.View.Y, Theme.ScrollbarWidth, l.View.H), ref state, content, l.View.H);
        PopClip();
        return content;
    }

    /// <summary>Takes the next place in the current layout, <paramref name="height"/> units high in a column (negative: a row height).</summary>
    public RectF Reserve(float height = -1)
    {
        if (_layoutDepth == 0) throw new InvalidOperationException("Widgets need a panel: call BeginPanel first.");
        ref var l = ref _layouts[_layoutDepth - 1];
        if (!l.Horizontal)
        {
            var rect = new RectF(l.Area.X, l.Cursor, l.Area.W, height >= 0 ? height : Theme.RowHeight);
            l.Cursor += rect.H + l.Gap;
            return rect;
        }
        var width = l.Index < l.WidthCount ? _widths[l.WidthStart + l.Index] : Math.Max(0, l.Area.Right - l.Cursor);
        if (l.Natural && _naturalWidth > 0)
        {
            width = Math.Min(_naturalWidth, Math.Max(0, l.Area.Right - l.Cursor));
            if (_naturalAtEnd)
            {
                // Apart from the others: at the row's right end.
                var end = new RectF(Math.Max(l.Cursor, l.Area.Right - width), l.Area.Y, width, l.Area.H);
                l.Area = l.Area with { W = Math.Max(0, end.X - l.Gap - l.Area.X) };
                l.Index++;
                return end;
            }
        }
        l.Index++;
        var cell = new RectF(l.Cursor, l.Area.Y, width, l.Area.H);
        l.Cursor += width + l.Gap;
        return cell;
    }

    /// <summary>Empty space in a column.</summary>
    public void Space(float height) => _layouts[_layoutDepth - 1].Cursor += height;

    /// <summary>The height left in the current column.</summary>
    public float Remaining => Math.Max(0, Current.Area.Bottom - Current.Cursor);

    private ref Layout Current => ref _layouts[_layoutDepth - 1];

    private void Push(in Layout layout)
    {
        if (_layoutDepth == _layouts.Length) throw new InvalidOperationException("Layouts are nested too deeply.");
        _layouts[_layoutDepth++] = layout;
    }

    private void Pop(bool horizontal)
    {
        if (_layoutDepth == 0 || Current.Horizontal != horizontal) throw new InvalidOperationException("Begin and End calls don't match.");
        _layoutDepth--;
    }

    private void PushClip(RectF rect)
    {
        _clips[_clipDepth] = _clipDepth > 0 ? _clips[_clipDepth - 1].Intersect(rect) : rect;
        _clipDepth++;
        Draw.PushClip(Px(rect));
    }

    private void PopClip()
    {
        _clipDepth--;
        Draw.PopClip();
    }

    /// <summary>Units to whole pixels (edges are rounded one by one, so neighbours stay flush).</summary>
    public RectF Px(RectF r)
    {
        float x0 = MathF.Round(r.X * Unit), y0 = MathF.Round(r.Y * Unit), x1 = MathF.Round(r.Right * Unit), y1 = MathF.Round(r.Bottom * Unit);
        return new RectF(x0, y0, x1 - x0, y1 - y0);
    }

    // ---- Pointer and focus ---------------------------------------------------------------------------------------

    /// <summary>Whether the pointer is over <paramref name="rect"/> (and inside the scroll area it belongs to).</summary>
    private bool Hit(RectF rect) => Input.PointerInside && rect.Contains(_pointer.X, _pointer.Y) && !OverPopup
        && (_clipDepth == 0 || _clips[_clipDepth - 1].Contains(_pointer.X, _pointer.Y));

    /// <summary>Whether the pointer is over <paramref name="rect"/> (units), with nothing of the UI's over it: for a screen's own areas.</summary>
    public bool Pointed(RectF rect) => Hit(rect);
    /// <summary>The pointer in units.</summary>
    public Vector2 Pointer => _pointer;

    private readonly record struct Interaction(bool Focused, bool Hovered, bool Held, bool Activated, bool ByPointer);

    /// <summary>
    /// The common behaviour of a widget at <paramref name="rect"/>: it can be focused, hovered and activated (Confirm
    /// while focused, or a click).
    /// </summary>
    private Interaction Interact(uint id, RectF rect, bool focusable = true)
    {
        if (_disabled > 0) return default;
        FrameHole(rect);
        var hovered = Hit(rect);
        if (hovered && Input.PointerPressed)
        {
            _active = id;
            if (focusable) _focus = id;
        }
        var byPointer = _active == id && Input.PointerReleased && hovered;
        if (focusable)
        {
            if (_defaultNext) { _defaultFocus = id; _defaultNext = false; }
            if (_focusNext) { _focus = id; _focusNext = false; }
            if (_focusableCount < _focusables.Length)
                _focusables[_focusableCount++] = new Focusable { Id = id, Rect = rect, Scroll = Current.Scroll, View = Current.View };
        }
        var focused = focusable && _focus == id;
        if (focused) _focusSeen = true;
        var activated = byPointer || (focused && Input.Take(NavAction.Confirm));
        return new Interaction(focused, hovered, _active == id && Input.PointerDown, activated, byPointer);
    }

    /// <summary>The next widget gets the focus if nothing on this screen has it (e.g. the screen just opened).</summary>
    public void FocusByDefault() => _defaultNext = true;

    /// <summary>The next widget that can take the focus gets it (moving on from a list into what it selected).</summary>
    public void FocusNext() => _focusNext = true;

    /// <summary>Starts a group of widgets; <see cref="EndFocusGroup"/> says whether one of them has the focus.</summary>
    public void BeginFocusGroup() => _groupMark = _focusSeen;

    /// <summary>True if the focused widget was drawn since <see cref="BeginFocusGroup"/> (groups don't nest).</summary>
    public bool EndFocusGroup() => _focusSeen && !_groupMark;

    /// <summary>Widgets until <see cref="EndDisabled"/> are shown dimmed and can't be focused or used.</summary>
    public void BeginDisabled(bool disabled = true)
    {
        _disabledDepth++;
        if (disabled && _disabled == 0) _disabled = _disabledDepth;
    }

    public void EndDisabled()
    {
        if (_disabled == _disabledDepth) _disabled = 0;
        _disabledDepth--;
    }

    private bool Disabled => _disabled > 0;

    private void MoveFocus()
    {
        if (_focusableCount == 0) return;
        var current = -1;
        for (var i = 0; i < _focusableCount; i++) if (_focusables[i].Id == _focus) { current = i; break; }
        if (current < 0 || !_focusSeen)
        {
            // Nothing (still) has the focus: the screen's default, or its first widget.
            _focus = _defaultFocus != 0 ? _defaultFocus : _focusables[0].Id;
            return;
        }
        var target = current;
        if (Input.Take(NavAction.Next)) target = (target + 1) % _focusableCount;
        if (Input.Take(NavAction.Previous)) target = (target + _focusableCount - 1) % _focusableCount;
        if (Input.Take(NavAction.Up)) target = Nearest(target, 0, -1);
        if (Input.Take(NavAction.Down)) target = Nearest(target, 0, 1);
        if (Input.Take(NavAction.Left)) target = Nearest(target, -1, 0);
        if (Input.Take(NavAction.Right)) target = Nearest(target, 1, 0);
        if (target == current) return;
        ref readonly var f = ref _focusables[target];
        _focus = f.Id;
        if (f.Scroll < 0) return;
        // Scroll it into view.
        ref var state = ref _states[f.Scroll];
        var top = f.Rect.Y - f.View.Y + state.Laid; // where it is in the content
        ScrollIntoView(ref state, top, top + f.Rect.H, f.View.H);
    }

    /// <summary>The focusable nearest to <paramref name="from"/> in direction (dx, dy), or <paramref name="from"/> itself.</summary>
    private int Nearest(int from, int dx, int dy)
    {
        var a = _focusables[from].Rect;
        var best = from;
        var bestScore = float.MaxValue;
        for (var i = 0; i < _focusableCount; i++)
        {
            if (i == from) continue;
            var b = _focusables[i].Rect;
            // How far b starts beyond a's far edge (a little overlap is fine), and how far off to the side it is.
            var along = dx != 0 ? (dx > 0 ? b.X - a.Right : a.X - b.Right) : (dy > 0 ? b.Y - a.Bottom : a.Y - b.Bottom);
            if (along < -1) continue;
            var aside = dx != 0 ? Apart(a.Y, a.Bottom, b.Y, b.Bottom) : Apart(a.X, a.Right, b.X, b.Right);
            var centers = dx != 0 ? Math.Abs(a.CenterY - b.CenterY) : Math.Abs(a.CenterX - b.CenterX);
            var score = Math.Max(0, along) + 3 * aside + 0.01f * centers;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    /// <summary>The gap between two ranges (0 when they overlap).</summary>
    private static float Apart(float a0, float a1, float b0, float b1) => Math.Max(0, Math.Max(b0 - a1, a0 - b1));

    // ---- Drawing helpers -----------------------------------------------------------------------------------------

    /// <summary>Width of <paramref name="text"/> in units.</summary>
    public float TextWidth(ReadOnlySpan<char> text, TextStyle style = TextStyle.Body) =>
        Measure(text, MathF.Round(Theme.Size(style) * Unit), Theme.Look(style)) / Unit;

    /// <summary>Pixels <paramref name="text"/> takes at <paramref name="px"/>, set as <paramref name="look"/>.</summary>
    private float Measure(ReadOnlySpan<char> text, float px, TextLook look) => Font.Width(text, px, look.Face, look.Tracking * px, look.Capitals);

    /// <summary>
    /// The top (pixels) of a line of <paramref name="px"/> whose letters are centred on <paramref name="center"/>: the
    /// one place text is centred vertically (<see cref="Font.Middle"/>).
    /// </summary>
    private float TextTop(float center, float px, TextLook look) => MathF.Round(center - Font.Middle(look.Face, px, look.Capitals));

    /// <summary>As <see cref="TextTop(float, float, TextLook)"/>, for text a screen sets itself with <see cref="DrawList.Text"/>.</summary>
    public float TextTop(float center, float px, int face = 0) => TextTop(center, px, new TextLook(face, 0, false));

    private void Set(ReadOnlySpan<char> text, float x, float y, float px, Vector4 color, TextLook look) =>
        Draw.Text(text, x, y, px, color, look.Face, look.Tracking * px, look.Capitals);

    /// <summary>
    /// A line of text inside <paramref name="rect"/>, centred vertically. Text that is too long ends in "..." where
    /// the rectangle ends, so it is seen to go on instead of looking like a word that was cut.
    /// </summary>
    public void TextIn(RectF rect, ReadOnlySpan<char> text, Vector4 color, TextStyle style = TextStyle.Body, Align align = Align.Left)
    {
        if (text.IsEmpty) return;
        var px = MathF.Round(Theme.Size(style) * Unit);
        var look = Theme.Look(style);
        var width = Measure(text, px, look);
        var r = Px(rect);
        var y = TextTop(r.CenterY, px, look);
        if (width <= r.W)
        {
            var x = align switch { Align.Center => r.X + (r.W - width) / 2, Align.Right => r.Right - width, _ => r.X };
            Set(text, MathF.Round(x), y, px, color, look);
            return;
        }
        // The longest beginning that fits together with the dots.
        const string dots = "...";
        var room = r.W - Measure(dots, px, look);
        int low = 0, high = text.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (Measure(text[..mid], px, look) <= room) low = mid; else high = mid - 1;
        }
        var shown = text[..low].TrimEnd();
        Draw.PushClip(r);
        Set(shown, MathF.Round(r.X), y, px, color, look);
        Set(dots, MathF.Round(r.X + Measure(shown, px, look)), y, px, color, look);
        Draw.PopClip();
    }

    /// <summary>An icon in <paramref name="color"/>, as large as fits <paramref name="rect"/> and centred in it.</summary>
    public void Icon(Icon icon, RectF rect, Vector4 color)
    {
        if (icon == Ui.Icon.None) return;
        var side = Math.Min(rect.W, rect.H);
        var square = Px(new RectF(rect.CenterX - side / 2, rect.CenterY - side / 2, side, side));
        // (On whole pixels: an icon's strokes are thin.)
        Draw.Mask(Icons, new RectF(MathF.Round(square.X), MathF.Round(square.Y), MathF.Round(square.W), MathF.Round(square.H)), IconAtlas.CellOf(icon), color);
    }

    /// <summary>The background of a control in its current state.</summary>
    /// <summary>The background of a control: the focused one is lighter as well as outlined, so it is found at a glance.</summary>
    private Vector4 Fill(in Interaction i) => i.Held ? Theme.ControlActive : i.Hovered || (i.Focused && FocusVisible) ? Theme.ControlHover : Theme.Control;

    private void FocusMark(RectF rect, in Interaction i)
    {
        if (i.Focused && FocusVisible) Draw.Border(Px(rect), Theme.Accent, MathF.Max(1, MathF.Round(Theme.FocusWidth * Unit)), Theme.Radius * Unit);
    }
}
