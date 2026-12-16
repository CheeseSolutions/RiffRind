using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

/// <summary>
/// How things are painted: the one place a control's box, a panel, a chosen row and a page's header get their look,
/// so a screen says what is there and the look can change here alone.
/// </summary>
public sealed partial class Gui
{
    /// <summary>A hairline's width in pixels: never thinner than one.</summary>
    private float Line => MathF.Max(1, MathF.Round(Unit));

    /// <summary>The box of a button or a setting row in its state: lit from above, with an edge.</summary>
    private void ControlBox(RectF rect, in Interaction i)
    {
        var fill = Fill(i);
        var r = Px(rect);
        Draw.Gradient(r, Theme.Lighter(fill, 0.035f), Theme.Darker(fill, 0.12f), Theme.Radius * Unit);
        Draw.Border(r, i.Hovered ? Theme.Lighter(Theme.Border, 0.15f) : Theme.Border, Line, Theme.Radius * Unit);
    }

    /// <summary>A framed panel: it stands off the page by a shadow.</summary>
    private void PanelBox(RectF rect)
    {
        var r = Px(rect);
        Draw.Shadow(r, Theme.Shadow, Theme.Radius * Unit, blur: 22 * Unit, dy: 10 * Unit);
        Draw.Gradient(r, Theme.Lighter(Theme.Surface, 0.03f), Theme.Surface, Theme.Radius * Unit);
        Draw.Border(r, Theme.Border, Line, Theme.Radius * Unit);
    }

    /// <summary>Behind the chosen row of a list or a menu: the accent's bar at its left, fading to the right.</summary>
    public void SelectedRow(RectF rect, bool focused)
    {
        var r = Px(rect);
        var deep = focused ? Theme.Selected : Vector4.Lerp(Theme.Selected, Theme.Control, 0.55f);
        Draw.Gradient(r, deep, deep with { W = 0.25f }, Theme.Radius * Unit, sideways: true);
        Draw.Rect(r with { W = MathF.Round(4 * Unit) }, focused ? Theme.Accent : Theme.Border, Corners.Left(Theme.Radius * Unit));
    }

    /// <summary>
    /// A page's header: the way back and the title on the left, a rule of the panel's cream under it. Call it first: from then
    /// on <see cref="Page"/> is the body below. Returns the header's right part, free for a status or a search field.
    /// </summary>
    public RectF PageHeader(ReadOnlySpan<char> title, bool back = true)
    {
        var margin = Theme.PageMargin;
        var band = new RectF(0, 0, Width, Theme.HeaderHeight);
        var rule = MathF.Round(3 * Unit);
        Draw.Gradient(Px(band), Theme.Surface, Theme.Background);
        Draw.Rect(Px(band) with { Y = MathF.Round(band.Bottom * Unit) - rule, H = rule }, Theme.Panel);
        var x = margin;
        var line = band with { H = band.H - 3 }; // above the rule: the button and the title share its middle
        if (back)
        {
            // The way back, for the pointer (the keys have Back).
            var button = new RectF(x, line.CenterY - HeaderButton / 2, HeaderButton, HeaderButton);
            var hovered = _disabled == 0 && Hit(button);
            Draw.Rect(Px(button), hovered ? Theme.ControlHover : Theme.Control, Theme.Radius * Unit);
            Draw.Border(Px(button), Theme.Border, Line, Theme.Radius * Unit);
            Icon(Ui.Icon.ChevronLeft, button.Inset(8, 8), Theme.Text);
            if (hovered && Input.PointerPressed) Input.Push(NavAction.Back, NavDevice.Pointer);
            FrameHole(button);
            x += HeaderButton + 16;
        }
        var free = CaptionButtons(line) - margin;
        var width = TextWidth(title, TextStyle.Title) + 2;
        TextIn(new RectF(x, band.Y, Math.Min(width, free - x), band.H - 3), title, Theme.Text, TextStyle.Title);
        _headerHeight = band.H;
        x += width + margin;
        return new RectF(x, band.Y, Math.Max(0, free - x), band.H - 3);
    }

    private const float HeaderButton = 36;

    /// <summary>
    /// A song's cover in <paramref name="rect"/>; without <paramref name="art"/> (none, or not there yet) a tile with
    /// the first letters of <paramref name="name"/> (the artist), <paramref name="lit"/> for the chosen song.
    /// </summary>
    /// <summary>A tile without a cover: how many colours there are, how much of one the tile takes, and its letters.</summary>
    private const int CoverHues = 6;
    private const float CoverTint = 0.28f, CoverInk = 0.55f;

    public void Cover(RectF rect, TextureHandle art, ReadOnlySpan<char> name, bool lit = false)
    {
        var r = Px(rect);
        r = new RectF(MathF.Round(r.X), MathF.Round(r.Y), MathF.Round(r.W), MathF.Round(r.H));
        var radius = MathF.Max(0, Theme.Radius - 1) * Unit;
        if (art.IsValid)
        {
            Draw.Image(art, r, DrawList.NoTint, radius);
            return;
        }
        // A tile of the name's own colour (one of the strings' six, by its letters), so a list of songs without
        // covers isn't a column of the same grey square.
        var hash = 0u;
        foreach (var c in name) hash = hash * 31 + char.ToUpperInvariant(c);
        var hue = Theme.Strings.Color((int)(hash % CoverHues), CoverHues);
        var top = Vector4.Lerp(lit ? Theme.ControlActive : Theme.ControlHover, hue with { W = 1 }, CoverTint);
        var bottom = Vector4.Lerp(Theme.Control, hue with { W = 1 }, CoverTint / 2);
        Draw.Gradient(r, top, bottom, radius);
        Draw.Border(r, Theme.Hairline, Line, radius);
        // Up to two words' first letters.
        Span<char> letters = stackalloc char[2];
        var count = 0;
        var start = true;
        foreach (var c in name)
        {
            if (start && char.IsLetterOrDigit(c) && count < letters.Length) letters[count++] = c;
            start = !char.IsLetterOrDigit(c) && c != '\'';
        }
        if (count == 0) return;
        var look = Theme.Look(TextStyle.Heading);
        var px = MathF.Round(r.H * 0.4f);
        var width = Measure(letters[..count], px, look);
        Set(letters[..count], MathF.Round(r.CenterX - width / 2), TextTop(r.CenterY, px, look), px, Vector4.Lerp(Theme.Text, hue with { W = 1 }, lit ? CoverInk / 2 : CoverInk), look);
    }

    /// <summary>
    /// A fact as a tile in a row of them: what it is, small and in capitals, over its value. The way a screen says
    /// "Length 1:28" without gluing the two into a sentence.
    /// </summary>
    public void Fact(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        var rect = Reserve();
        Draw.Rect(Px(rect), Theme.Inset, Theme.Radius * Unit);
        var inner = rect.Inset(10, 0);
        var small = MathF.Round(FactNameSize * Unit);
        var r = Px(inner);
        Draw.PushClip(r);
        Draw.Text(name, MathF.Round(r.X), TextTop(r.Y + r.H * 0.3f, small, new TextLook(0, 0, true)), small, Theme.TextDim, 0, FactNameTracking * small, upper: true);
        Draw.PopClip();
        TextIn(new RectF(inner.X, rect.Y + rect.H * 0.42f, inner.W, rect.H * 0.5f), value, Theme.Text, TextStyle.Emphasis);
    }
    private const float FactNameSize = 11.5f, FactNameTracking = 0.08f;

    /// <summary>
    /// Where a menu's type starts from the window's left edge: the banner's name, the entries' words and what a screen
    /// puts under them stand on this one line. <see cref="MenuTextInset"/> is how far an entry's word is inside its row.
    /// </summary>
    public float MenuMargin => Theme.PageMargin + 16;
    public const float MenuTextInset = 24;

    /// <summary>
    /// The main menu's header: the app's name on the amp's control panel, a strip across the top. As
    /// <see cref="PageHeader"/>: <see cref="Page"/> is below it afterwards; returns the strip's right part.
    /// </summary>
    /// <summary>The banner's logo: its side as a multiple of the title's type size.</summary>
    private const float BannerLogo = 1.5f;

    public RectF Banner(ReadOnlySpan<char> name)
    {
        var margin = MenuMargin;
        var band = new RectF(0, 0, Width, Theme.BannerHeight);
        var r = Px(band);
        Draw.Shadow(r, Theme.Shadow, 0, blur: 18 * Unit, dy: 6 * Unit);
        Draw.Gradient(r, Theme.Panel, Theme.PanelShade);
        var rule = MathF.Round(3 * Unit);
        Draw.Rect(r with { Y = r.Bottom - rule, H = rule }, Theme.Bar);
        var px = MathF.Round(Theme.TitleSize * 1.15f * Unit);
        var look = Theme.Look(TextStyle.Title) with { Tracking = Theme.DisplayTracking * 2 };
        // The logo before the name, as high as the name's capitals and a little more.
        var nameAt = margin;
        if (Logo.IsValid)
        {
            var side = MathF.Round(Theme.TitleSize * BannerLogo);
            Draw.Image(Logo, Px(new RectF(margin, (band.H - 3 - side) / 2, side, side)), DrawList.NoTint);
            nameAt += side + Theme.Gap * 2;
        }
        Set(name, MathF.Round(nameAt * Unit), TextTop(r.CenterY - rule / 2, px, look), px, Theme.PanelText, look);
        _headerHeight = band.H;
        var x = nameAt + Measure(name, px, look) / Unit + margin;
        var free = CaptionButtons(band with { H = band.H - 3 }, onPanel: true);
        // (Its right part ends where the page's body does, or where the window's buttons begin.)
        return new RectF(x, band.Y, Math.Max(0, Math.Min(free, Width - Theme.PageMargin) - x), band.H - 3);
    }

    /// <summary>
    /// An entry of a menu set in display type, <paramref name="size"/> units high, with what it leads to said beside
    /// it. The one under the focus or the pointer stands on the chosen row's bar. True when it is activated.
    /// </summary>
    /// <summary>How far a menu entry's note is from the disabled colour to the dim one while its entry isn't chosen (it lights with it).</summary>
    private const float MenuAboutRest = 0.4f;

    public bool MenuItem(ReadOnlySpan<char> label, ReadOnlySpan<char> about, float size)
    {
        var rect = Reserve(MathF.Round(size * 1.32f));
        var i = Interact(Id(label), rect);
        var chosen = i.Hovered || (i.Focused && FocusVisible);
        if (chosen) SelectedRow(rect, focused: true);
        var look = Theme.Look(TextStyle.Title);
        var px = MathF.Round(size * Unit);
        var r = Px(rect);
        var x = MathF.Round(r.X + MenuTextInset * Unit);
        var top = TextTop(r.CenterY, px, look);
        Set(Visible(label), x, top, px, Disabled ? Theme.TextDisabled : chosen ? Theme.Text : Vector4.Lerp(Theme.TextDim, Theme.Text, 0.45f), look);
        if (about.IsEmpty) return i.Activated;
        // What it leads to stands on the label's baseline.
        var small = MathF.Round(Theme.SmallSize * Unit);
        var after = x + Measure(Visible(label), px, look) + MathF.Round(18 * Unit);
        var baseline = top + Font.Ascent(look.Face, px);
        Draw.PushClip(r);
        Draw.Text(about, after, MathF.Round(baseline - Font.Ascent(0, small)), small, chosen ? Theme.Text : Vector4.Lerp(Theme.TextDisabled, Theme.TextDim, MenuAboutRest));
        Draw.PopClip();
        return i.Activated;
    }

    /// <summary>
    /// An entry of a page's sections (a column of them at the left): its icon and name, the shown one on the chosen
    /// row's bar. True when it is chosen: by activating it, or by moving the focus onto it with the keys.
    /// </summary>
    public bool NavItem(Icon icon, ReadOnlySpan<char> label, bool shown)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var focused = i.Focused && FocusVisible;
        if (shown) SelectedRow(rect, focused: true);
        else if (i.Hovered) Draw.Rect(Px(rect), Theme.Control, Theme.Radius * Unit);
        var color = Disabled ? Theme.TextDisabled : shown || i.Hovered || focused ? Theme.Text : Theme.TextDim;
        Icon(icon, new RectF(rect.X + Theme.Padding, rect.CenterY - 10, 20, 20), shown ? Theme.Accent : color);
        TextIn(new RectF(rect.X + Theme.Padding + 32, rect.Y, rect.W - 2 * Theme.Padding - 32, rect.H), Visible(label), color);
        if (!shown) FocusMark(rect, i);
        return i.Activated || (focused && !shown);
    }

    /// <summary>A button that is its word alone, in display type: the lesser ways out of a menu, side by side in a row.</summary>
    public bool LinkButton(ReadOnlySpan<char> label)
    {
        var rect = Reserve();
        var i = Interact(Id(label), rect);
        var chosen = i.Hovered || (i.Focused && FocusVisible);
        TextIn(rect, Visible(label), Disabled ? Theme.TextDisabled : chosen ? Theme.Text : Theme.TextDim, TextStyle.Heading);
        if (chosen)
        {
            var width = Math.Min(rect.W, TextWidth(Visible(label), TextStyle.Heading));
            // Under the word: a fixed step below its baseline.
            var px = MathF.Round(Theme.HeadingSize * Unit);
            var look = Theme.Look(TextStyle.Heading);
            var baseline = TextTop(Px(rect).CenterY, px, look) + Font.Ascent(look.Face, px);
            Draw.Rect(new RectF(MathF.Round(rect.X * Unit), baseline + MathF.Round(5 * Unit), MathF.Round(width * Unit), MathF.Round(3 * Unit)), Theme.Accent);
        }
        return i.Activated;
    }

    /// <summary>
    /// Starts a card in the column: a framed group as high as what is put into it, with a rule of
    /// <paramref name="mark"/> along its top (a player's colour). Its height is the one it had in the last frame.
    /// A <paramref name="flat"/> card's setting rows reach its edges and are parted by hairlines (as a group's).
    /// </summary>
    public void BeginCard(ReadOnlySpan<char> id, Vector4 mark, bool flat = false)
    {
        var key = Id(id);
        var top = Reserve(0);
        Current.Cursor -= Current.Gap; // (nothing was put there)
        var height = State(key).Extent;
        var box = top with { H = height };
        if (height > 0)
        {
            PanelBox(box);
            if (mark.W > 0) Draw.Rect(Px(box with { H = CardMark }), mark, Corners.Top(Theme.Radius * Unit));
        }
        var pad = flat ? 0 : Theme.Padding;
        Push(new Layout { Area = new RectF(top.X + pad, top.Y + pad + CardMark, top.W - 2 * pad, 1e6f), Cursor = top.Y + pad + CardMark, Gap = flat ? 0 : Theme.Gap, Flat = flat, Scroll = Current.Scroll, View = Current.View, Id = key });
    }

    private const float CardMark = 4;

    public void EndCard()
    {
        var card = Current;
        Pop(horizontal: false);
        var pad = card.Flat ? 0 : Theme.Padding;
        var height = card.Cursor - card.Gap - (card.Area.Y - pad - CardMark) + pad;
        State(card.Id).Extent = height;
        Reserve(height);
    }

    /// <summary>
    /// Tabs across the column: the parts of what the screen shows (a course, a section), the shown one under the
    /// accent's line. Left and Right move along them, a click takes one. True when <paramref name="index"/> changed.
    /// </summary>
    public bool Tabs(ReadOnlySpan<char> id, ref int index, IReadOnlyList<string> names)
    {
        var rect = Reserve(TabHeight);
        var i = Interact(Id(id), rect);
        var count = names.Count;
        if (count == 0) return false;
        var before = index;
        if (i.Focused)
        {
            if (Input.Take(NavAction.Left)) index = Math.Max(0, index - 1);
            if (Input.Take(NavAction.Right)) index = Math.Min(count - 1, index + 1);
        }
        var r = Px(rect);
        Draw.Rect(new RectF(r.X, r.Bottom - Line, r.W, Line), Theme.Hairline);
        var look = Theme.Look(TextStyle.Heading);
        var x = rect.X;
        for (var k = 0; k < count; k++)
        {
            var width = MathF.Ceiling(TextWidth(names[k], TextStyle.Heading)) + 2 * TabPadding;
            var tab = new RectF(x, rect.Y, width, rect.H);
            var over = i.Hovered && _pointer.X >= tab.X && _pointer.X < tab.Right;
            if (over && i.Activated && i.ByPointer) index = k;
            var shown = k == index;
            if (shown) Draw.Rect(Px(new RectF(tab.X, tab.Bottom - TabMark, tab.W, TabMark)), Theme.Accent);
            TextIn(tab, names[k], Disabled ? Theme.TextDisabled : shown || over ? Theme.Text : Theme.TextDim, TextStyle.Heading, Align.Center);
            x = tab.Right;
        }
        FocusMark(rect with { W = Math.Min(rect.W, x - rect.X) }, i);
        return index != before;
    }
    private const float TabHeight = 40, TabPadding = 20, TabMark = 3;

    /// <summary>
    /// A screen's parts as tabs across the top of <see cref="Page"/>, which is below them afterwards (call it after
    /// the header, before laying the page out). Ctrl+Tab steps through them. True when <paramref name="index"/> changed.
    /// </summary>
    public bool PageTabs(ReadOnlySpan<char> id, ref int index, IReadOnlyList<string> names)
    {
        var page = Page;
        BeginPanel(page with { H = TabHeight });
        var changed = Tabs(id, ref index, names);
        EndPanel();
        // From anywhere on the page: Ctrl+Tab is the next part, Ctrl+Shift+Tab the one before, around.
        if (_disabled == 0 && !WantsText && names.Count > 1)
        {
            var step = Input.KeyPressed(Key.Tab, KeyPress.Command) ? 1 : Input.KeyPressed(Key.Tab, KeyPress.Command | KeyMods.Shift) ? -1 : 0;
            if (step != 0)
            {
                index = (index + step + names.Count) % names.Count;
                changed = true;
            }
        }
        _pageTabs = TabHeight + Theme.Gap;
        return changed;
    }

    /// <summary>A thin bar of how much is done (0 to 1) along the foot of <paramref name="rect"/>: a row's progress.</summary>
    public void ProgressLine(RectF rect, float done)
    {
        var bar = new RectF(rect.X, rect.Bottom - ProgressHeight - 3, rect.W, ProgressHeight);
        Draw.Rect(Px(bar), Theme.Hairline, ProgressHeight / 2 * Unit);
        if (done > 0) Draw.Rect(Px(bar with { W = bar.W * Math.Clamp(done, 0, 1) }), done >= 1 ? Theme.Good : Theme.Accent, ProgressHeight / 2 * Unit);
    }
    private const float ProgressHeight = 3;

    /// <summary>
    /// Starts a group of settings in the column: one framed card under <paramref name="title"/>, its rows parted by
    /// hairlines instead of standing in boxes of their own. For setting rows (toggles, choices, sliders, fields,
    /// meters); buttons and notes go between groups. Its height is the one it had in the last frame.
    /// </summary>
    public void BeginGroup(ReadOnlySpan<char> title)
    {
        var key = Id(title);
        var top = Reserve(0);
        Current.Cursor -= Current.Gap; // (nothing was put there)
        var height = State(key).Extent;
        if (height > 0)
        {
            var box = Px(top with { H = height });
            Draw.Gradient(box, Theme.Lighter(Theme.Control, 0.02f), Theme.Darker(Theme.Control, 0.1f), Theme.Radius * Unit);
            Draw.Border(box, Theme.Border, Line, Theme.Radius * Unit);
        }
        Push(new Layout { Area = top with { H = 1e6f }, Cursor = top.Y, Gap = 0, Flat = true, Scroll = Current.Scroll, View = Current.View, Id = key });
        TextIn(Reserve(GroupTitleHeight).Inset(Theme.Padding, 0), Visible(title), Theme.TextDim, TextStyle.Heading);
    }
    private const float GroupTitleHeight = 40;

    /// <summary>
    /// A note about the setting above it (or about the group): small and dim, wrapped, starting where the labels
    /// start. In a group it stands inside the card with its row; elsewhere it is a small dim paragraph.
    /// </summary>
    public void Note(ReadOnlySpan<char> text)
    {
        if (!Current.Flat) { Paragraph(text, TextStyle.Small, dim: true); return; }
        var width = Current.Area.W - 2 * Theme.Padding;
        var height = ParagraphHeight(text, width, TextStyle.Small);
        var rect = Reserve(height + NoteBelow);
        BeginPanel(new RectF(rect.X + Theme.Padding, rect.Y, width, height));
        Paragraph(text, TextStyle.Small, dim: true);
        EndPanel();
    }
    private const float NoteBelow = 10;

    public void EndGroup()
    {
        var group = Current;
        Pop(horizontal: false);
        var height = group.Cursor - group.Area.Y;
        State(group.Id).Extent = height;
        Reserve(height);
    }

    /// <summary>The body split in a list's column on the left and the rest: the one list + detail layout.</summary>
    public (RectF List, RectF Detail) Split(float part, float least, float most)
    {
        var page = Page;
        var left = MathF.Round(Math.Clamp(page.W * part, Math.Min(least, page.W / 2), most));
        return (page with { W = left }, new RectF(page.X + left + Theme.ColumnGap, page.Y, page.W - left - Theme.ColumnGap, page.H));
    }
}
