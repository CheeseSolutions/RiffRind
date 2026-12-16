using System.Numerics;
using RiffRind.Render;
using RiffRind.Ui.Guitar;

namespace RiffRind.Ui.Tests;

/// <summary>The UI layer without a window: widgets write into the draw list, input comes from the test.</summary>
public class UiTests
{
    private static readonly Font SharedFont = new(); // metrics only: no graphics context is ever created
    private readonly Gui _ui = new(SharedFont) { Animate = false }; // (what eases is tested in ScrollTests)
    private static readonly RectF Area = new(100, 100, 400, 500);

    private void Frame(Action<Gui> body, float dt = 1 / 60f)
    {
        _ui.Begin(1280, 720, dt);
        body(_ui);
        _ui.End();
    }

    private void Key(Key key, KeyMods mods = KeyMods.None, bool repeat = false) =>
        _ui.Input.Handle(new InputEvent { Kind = InputKind.KeyDown, Key = key, Mods = mods, Repeat = repeat });

    private void Pointer(InputKind kind, float x, float y) => _ui.Input.Handle(new InputEvent { Kind = kind, X = x, Y = y });

    private void Click(float x, float y)
    {
        Pointer(InputKind.PointerMove, x, y);
        Pointer(InputKind.PointerDown, x, y);
        Pointer(InputKind.PointerUp, x, y);
    }

    private DrawCommand Find(string text)
    {
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Text && _ui.Draw.TextOf(c).SequenceEqual(text)) return c;
        throw new Xunit.Sdk.XunitException($"No text \"{text}\" was drawn.");
    }

    [Fact]
    public void A_column_stacks_widgets_and_a_row_shares_its_width()
    {
        RectF a = default, b = default, left = default, rest = default;
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            a = ui.Reserve(40);
            b = ui.Reserve(40);
            ui.BeginRow([100, 0]);
            left = ui.Reserve();
            rest = ui.Reserve();
            ui.EndRow();
            ui.EndPanel();
        });
        Assert.Equal(new RectF(100, 100, 400, 40), a);
        Assert.Equal(100 + 40 + _ui.Theme.Gap, b.Y);
        Assert.Equal(100, left.W);
        Assert.Equal(400 - 100 - _ui.Theme.Gap, rest.W);
        Assert.Equal(Area.Right, rest.Right);
        Assert.Equal(left.Y, rest.Y);
    }

    [Fact]
    public void Units_follow_the_window_height_and_the_scale()
    {
        _ui.Begin(2560, 1440, 0);
        _ui.End();
        Assert.Equal(2, _ui.Unit);
        Assert.Equal(1280, _ui.Width);
        _ui.Scale = 1.5f;
        _ui.Begin(2560, 1440, 0);
        _ui.End();
        Assert.Equal(3, _ui.Unit);
        Assert.Equal(480, _ui.Height);
        Assert.Equal(new RectF(30, 30, 60, 30), _ui.Px(new RectF(10, 10, 20, 10)));
    }

    /// <summary>Three buttons in a column; returns which were activated.</summary>
    private (bool A, bool B, bool C) Buttons()
    {
        (bool, bool, bool) hit = default;
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            hit = (ui.Button("A"), ui.Button("B"), ui.Button("C"));
            ui.EndPanel();
        });
        return hit;
    }

    [Fact]
    public void The_first_widget_gets_the_focus_and_arrows_move_it()
    {
        Buttons();
        Assert.Equal(_ui.Id("A"), _ui.Focus);
        Key(Render.Key.Down);
        Buttons();
        Assert.Equal(_ui.Id("B"), _ui.Focus);
        Key(Render.Key.Up);
        Key(Render.Key.Up); // nothing above A: it stays
        Buttons();
        Buttons();
        Assert.Equal(_ui.Id("A"), _ui.Focus);
        Key(Render.Key.Tab, KeyMods.Shift); // Previous wraps around
        Buttons();
        Assert.Equal(_ui.Id("C"), _ui.Focus);
    }

    [Fact]
    public void Confirm_activates_the_focused_button_once()
    {
        Buttons();
        Key(Render.Key.Down);
        Buttons();
        Key(Render.Key.Enter);
        Assert.Equal((false, true, false), Buttons());
        Assert.Equal((false, false, false), Buttons());
        Key(Render.Key.Enter, repeat: true); // a held key doesn't confirm again
        Assert.Equal((false, false, false), Buttons());
    }

    [Fact]
    public void A_click_activates_and_focuses_and_hides_the_focus_mark()
    {
        Buttons();
        Assert.True(_ui.FocusVisible);
        Click(300, 100 + 2 * (40 + 8) + 20); // the middle of C
        Assert.Equal((false, false, true), Buttons());
        Assert.Equal(_ui.Id("C"), _ui.Focus);
        Assert.False(_ui.FocusVisible);
        Key(Render.Key.Up);
        Buttons();
        Assert.True(_ui.FocusVisible);
    }

    [Fact]
    public void A_button_whose_words_change_keeps_the_focus()
    {
        var on = false;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Button("First");
            if (ui.Button(on ? "Stop###listen" : "Listen###listen")) on = !on;
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Down);
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Screen();
        Assert.True(on);
        Assert.Equal(_ui.Id("Stop###listen"), _ui.Focus);
        Assert.NotEqual(_ui.Id("Stop##listen"), _ui.Id("Listen##listen")); // "##" alone tells apart what reads the same
    }

    [Fact]
    public void Columns_side_by_side_are_crossed_with_left_and_right_and_go_on_below_the_tallest()
    {
        RectF below = default;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.BeginColumn(0, 2);
            ui.Button("L1");
            ui.Button("L2");
            ui.EndColumn();
            ui.BeginColumn(1, 2);
            ui.Button("R1");
            ui.EndColumn();
            ui.EndColumns();
            below = ui.Reserve(0);
            ui.Button("Below");
            ui.EndPanel();
        });
        Screen();
        Assert.Equal(Area.Y + 2 * (_ui.Theme.RowHeight + _ui.Theme.Gap), below.Y); // under the left one, the taller
        Assert.Equal(Area.W, below.W);
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(_ui.Id("R1"), _ui.Focus);
        Key(Render.Key.Down); // nothing under it in its column: the next row down, beside it
        Screen();
        Assert.Equal(_ui.Id("L2"), _ui.Focus);
        Key(Render.Key.Down);
        Screen();
        Assert.Equal(_ui.Id("Below"), _ui.Focus);
    }

    [Fact]
    public void Left_and_right_move_within_a_row_and_down_leaves_it()
    {
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.BeginRow([0, 0]);
            ui.Button("L");
            ui.Button("R");
            ui.EndRow();
            ui.Button("Below");
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(_ui.Id("R"), _ui.Focus);
        Key(Render.Key.Down);
        Screen();
        Assert.Equal(_ui.Id("Below"), _ui.Focus);
        Key(Render.Key.Up); // back to the nearer one above: both overlap, the left one is first
        Screen();
        Assert.Equal(_ui.Id("L"), _ui.Focus);
    }

    [Fact]
    public void A_disabled_widget_is_skipped()
    {
        var hit = false;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Button("A");
            ui.BeginDisabled();
            hit |= ui.Button("B");
            ui.EndDisabled();
            ui.Button("C");
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Down);
        Screen();
        Assert.Equal(_ui.Id("C"), _ui.Focus);
        Click(300, 100 + 48 + 20);
        Screen();
        Assert.False(hit);
    }

    [Fact]
    public void A_slider_steps_with_left_and_right_and_keeps_the_focus()
    {
        var value = 0.5f;
        var changed = false;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            changed = ui.Slider("Volume", ref value, 0, 1, 0.25f);
            ui.Button("Other");
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Right);
        Screen();
        Assert.True(changed);
        Assert.Equal(0.75f, value);
        Assert.Equal(_ui.Id("Volume"), _ui.Focus);
        Key(Render.Key.Right);
        Screen();
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(1f, value);
        Assert.False(changed); // already at the end
        Find("1"); // the value is shown
    }

    [Fact]
    public void A_slider_follows_the_pointer()
    {
        var value = 0f;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Slider("Volume", ref value, 0, 100, 1);
            ui.EndPanel();
        });
        Screen();
        Pointer(InputKind.PointerMove, 480, 120);
        Pointer(InputKind.PointerDown, 480, 120);
        Screen();
        Assert.InRange(value, 1, 100);
        var first = value;
        Pointer(InputKind.PointerMove, 300, 120); // dragged left, past the start of the track
        Screen();
        Assert.True(value < first);
    }

    [Fact]
    public void A_toggle_flips_and_a_choice_goes_around()
    {
        var on = false;
        var index = 2;
        string[] options = ["One", "Two", "Three"];
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Toggle("Mute", ref on);
            ui.Choice("Mode", ref index, options);
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Space);
        Screen();
        Assert.True(on);
        Find("On");
        Key(Render.Key.Down);
        Screen();
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(0, index);
        Find("One");
        Key(Render.Key.Left);
        Screen();
        Assert.Equal(2, index);
    }

    [Fact]
    public void A_text_field_takes_the_keys_while_it_is_edited()
    {
        var text = new TextBuffer("ab");
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.TextField("Name", text);
            ui.Button("Other");
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Assert.True(_ui.WantsText);
        // Typing, with the cursor moved by Left: the arrow is not navigation now. (Enter selected everything: End
        // puts the caret behind it first.)
        Key(Render.Key.End);
        Key(Render.Key.Left);
        Screen();
        _ui.Input.Handle(new InputEvent { Kind = InputKind.Text, Char = new System.Text.Rune('X') });
        Key(Render.Key.Space);
        _ui.Input.Handle(new InputEvent { Kind = InputKind.Text, Char = new System.Text.Rune(' ') });
        Screen();
        Assert.Equal("aX b", text.ToString());
        Assert.Equal(_ui.Id("Name"), _ui.Focus);
        Key(Render.Key.Backspace);
        Screen();
        Assert.Equal("aXb", text.ToString());
        Key(Render.Key.Enter);
        Screen();
        Assert.False(_ui.WantsText);
        Key(Render.Key.Down);
        Screen();
        Assert.Equal(_ui.Id("Other"), _ui.Focus);
    }

    [Fact]
    public void Space_does_not_start_typing_so_its_late_character_is_not_text()
    {
        var text = new TextBuffer("ab");
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.TextField("Name", text);
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Space);
        Screen();
        _ui.Input.Handle(new InputEvent { Kind = InputKind.Text, Char = new System.Text.Rune(' ') }); // a frame after its key
        Screen();
        Assert.False(_ui.WantsText);
        Assert.Equal("ab", text.ToString());
    }

    [Fact]
    public void A_list_draws_only_the_rows_in_view()
    {
        var selected = 0;
        var drawn = 0;
        ListRange range = default;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Button("Above");
            range = ui.BeginList("songs", 100_000, ref selected, 400);
            for (var i = range.First; i < range.End; i++) { ui.ListRow(i, "row"); drawn++; }
            ui.EndList();
            ui.EndPanel();
        });
        Screen();
        Assert.Equal(new ListRange(0, 10), range);
        Assert.Equal(10, drawn);

        // Into the list, then down past the last visible row: the list scrolls with the selection.
        Key(Render.Key.Down);
        Screen();
        Assert.Equal(_ui.Id("songs"), _ui.Focus);
        for (var i = 0; i < 12; i++) { Key(Render.Key.Down, repeat: true); Screen(); }
        Assert.Equal(12, selected);
        Assert.Equal(13, range.End);
        Key(Render.Key.End);
        Screen();
        Assert.Equal(99_999, selected);
        Assert.Equal(100_000, range.End);
        Assert.Equal(10, range.End - range.First);

        // Up on the first row leaves the list.
        Key(Render.Key.Home);
        Screen();
        Key(Render.Key.Up);
        Screen();
        Assert.Equal(_ui.Id("Above"), _ui.Focus);
    }

    [Fact]
    public void A_list_row_is_selected_by_a_click_and_activated_by_the_next_or_by_confirm()
    {
        var selected = 0;
        var activated = -1;
        void Screen() => Frame(ui =>
        {
            activated = -1;
            ui.BeginPanel(Area);
            var range = ui.BeginList("songs", 50, ref selected, 400);
            for (var i = range.First; i < range.End; i++) if (ui.ListRow(i, "row")) activated = i;
            ui.EndList();
            ui.EndPanel();
        });
        Screen();
        Click(300, 100 + 3 * 40 + 20);
        Screen();
        Assert.Equal(3, selected);
        Assert.Equal(-1, activated);
        Click(300, 100 + 3 * 40 + 20);
        Screen();
        Assert.Equal(3, activated);
        Key(Render.Key.Down);
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Assert.Equal(4, activated);

        _ui.Input.Handle(new InputEvent { Kind = InputKind.Wheel, Y = -1 }); // the wheel scrolls without moving the selection
        Screen();
        Screen();
        Assert.Equal(4, selected);
    }

    [Fact]
    public void A_scroll_area_brings_the_focused_widget_into_view_and_hides_the_rest_from_the_pointer()
    {
        var hit = -1;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.BeginScroll("settings", 100);
            for (var i = 0; i < 10; i++)
            {
                ui.PushId(i);
                if (ui.Button("Item")) hit = i;
                ui.PopId();
            }
            ui.EndScroll();
            ui.EndPanel();
        });
        Screen();
        // Item 5 would be at y = 100 + 5 * 48, outside the 100-unit view: a click there does nothing.
        Click(300, 100 + 5 * 48 + 20);
        Screen();
        Assert.Equal(-1, hit);
        for (var i = 0; i < 5; i++) { Key(Render.Key.Down); Screen(); }
        Key(Render.Key.Enter);
        Screen();
        Screen();
        Assert.Equal(5, hit);
        // The focused button is now drawn inside the view.
        var view = _ui.Px(new RectF(100, 100, 400, 100));
        var marks = 0;
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Rect && c.Stroke > 0 && c.Color == _ui.Theme.Accent) { marks++; Assert.True(c.Rect.Y >= view.Y && c.Rect.Bottom <= view.Bottom); }
        Assert.Equal(1, marks);
    }

    [Fact]
    public void Back_reaches_the_screen_when_no_widget_uses_it()
    {
        var back = false;
        Key(Render.Key.Escape);
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Button("A");
            ui.EndPanel();
            back = ui.Back();
        });
        Assert.True(back);
    }

    [Fact]
    public void The_hint_bar_shows_the_actions_and_back_can_be_clicked()
    {
        NavHint[] hints = [new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back")];
        var back = false;
        void Screen() => Frame(ui =>
        {
            ui.HintBar(hints);
            back = ui.Back();
        });
        Screen();
        var label = Find("Back");
        Find("Enter");
        Click(label.Rect.X + 2, label.Rect.Y + 4); // pixels are units at 720 lines
        Screen();
        Screen();
        Assert.True(back);
    }

    [Fact]
    public void Toasts_show_for_their_time_and_the_oldest_gives_way()
    {
        _ui.Toast("first", seconds: 1);
        Frame(_ => { }, dt: 0.5f);
        Find("first");
        Assert.Equal(1, _ui.Toasts);
        Frame(_ => { }, dt: 0.6f);
        Assert.Equal(0, _ui.Toasts);
        for (var i = 0; i < 6; i++) _ui.Toast($"toast {i}");
        Assert.Equal(4, _ui.Toasts);
        Frame(_ => { });
        Find("toast 5");
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find("toast 1"));
    }

    [Fact]
    public void Long_text_ends_in_dots_inside_its_place()
    {
        const string full = "A text much longer than sixty units";
        Frame(ui =>
        {
            ui.BeginPanel(new RectF(0, 0, 60, 100));
            ui.Label(full);
            ui.EndPanel();
        });
        var dots = Find("...");
        Assert.Equal(60, dots.Clip.W);
        // What is shown is a beginning of the text, and it leaves room for the dots.
        var shown = "";
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Text && !_ui.Draw.TextOf(c).SequenceEqual("...")) shown = _ui.Draw.TextOf(c).ToString();
        Assert.True(shown.Length > 0 && shown.Length < full.Length && full.StartsWith(shown), shown);
        Assert.True(dots.Rect.X + _ui.TextWidth("...") <= 60 + 1);
    }

    [Fact]
    public void A_frame_does_not_allocate()
    {
        var volume = 0.3f;
        var mute = false;
        var mode = 0;
        var selected = 0;
        string[] modes = ["Highway", "Tab"];
        string[] rows = [.. Enumerable.Range(0, 200).Select(i => $"Song {i}")];
        NavHint[] hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back")];
        var name = new TextBuffer("Player");
        void Screen()
        {
            _ui.Begin(1920, 1080, 1 / 60f);
            _ui.BeginPanel(new RectF(20, 20, 500, 600), frame: true);
            _ui.Label("Gallery", TextStyle.Title);
            _ui.Button("Play");
            _ui.Slider("Volume", ref volume, 0, 1, 0.01f, "0.00", " dB");
            _ui.Toggle("Mute", ref mute);
            _ui.Choice("View", ref mode, modes);
            _ui.TextField("Name", name);
            _ui.Meter("Input", volume, hold: 0.8f);
            _ui.BeginScroll("scroll", 80);
            _ui.Button("One");
            _ui.Button("Two");
            _ui.Button("Three");
            _ui.EndScroll();
            _ui.EndPanel();
            _ui.BeginPanel(new RectF(540, 20, 500, 600));
            var range = _ui.BeginList("list", rows.Length, ref selected, 500);
            for (var i = range.First; i < range.End; i++) _ui.ListRow(i, rows[i]);
            _ui.EndList();
            _ui.EndPanel();
            _ui.HintBar(hints);
            _ui.End();
        }
        _ui.Toast("Warm");
        for (var i = 0; i < 10; i++) Screen(); // buffers grow, code is compiled
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            Key(i % 2 == 0 ? Render.Key.Down : Render.Key.Right, repeat: true);
            Pointer(InputKind.PointerMove, 600 + i, 300);
            Screen();
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void A_slider_with_its_own_text_moves_by_the_key_step_and_shows_the_text()
    {
        var value = 0.5f;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Slider("Cutoff", ref value, 0, 1, 0.001f, 0.1f, "800 Hz");
            ui.EndPanel();
        });
        Screen();
        Find("800 Hz");
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(0.6f, value, 3);
        // The pointer lands on the fine steps.
        var track = Area.X + Area.W * 0.42f;
        Pointer(InputKind.PointerMove, track + 40, Area.Y + 20);
        Pointer(InputKind.PointerDown, track + 40, Area.Y + 20);
        Screen();
        Assert.NotEqual(0.6f, value);
        Assert.Equal(value, MathF.Round(value * 1000) / 1000, 4);
    }

    [Fact]
    public void Ids_under_a_named_scope_are_the_same_every_frame()
    {
        uint first = 0, second = 0, plain = 0;
        Frame(ui =>
        {
            plain = ui.Id("On");
            ui.PushId(7);
            ui.PushId("comp1");
            first = ui.Id("On");
            ui.PopId();
            ui.PopId();
        });
        Frame(ui =>
        {
            ui.PushId("other"); // leaves another value behind in the scope's slot
            ui.PopId();
            ui.PushId(7);
            ui.PushId("comp1");
            second = ui.Id("On");
            ui.PopId();
            ui.PopId();
        });
        Assert.Equal(first, second);
        Assert.NotEqual(plain, first);
    }

    [Fact]
    public void The_focus_can_be_sent_on_to_the_next_widget_and_a_group_knows_it_has_it()
    {
        var send = false;
        var inGroup = false;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Button("List");
            ui.Button("Other");
            if (send) ui.FocusNext();
            send = false;
            ui.BeginFocusGroup();
            ui.Button("First control");
            ui.Button("Second control");
            inGroup = ui.EndFocusGroup();
            ui.EndPanel();
        });
        Screen();
        Screen();
        Assert.Equal(_ui.Id("List"), _ui.Focus);
        Assert.False(inGroup);
        send = true;
        Screen();
        Assert.Equal(_ui.Id("First control"), _ui.Focus);
        Screen();
        Assert.True(inGroup);
        Key(Render.Key.Down);
        Screen();
        Screen();
        Assert.Equal(_ui.Id("Second control"), _ui.Focus);
        Assert.True(inGroup);
    }

    [Fact]
    public void Ctrl_V_pastes_the_clipboard_into_the_field_being_edited()
    {
        var text = new TextBuffer(32);
        _ui.Clipboard = new TextEditingTests.FakeClipboard { Text = "/tmp/a b.nam\n" };
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.TextField("Path", text);
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.V, KeyMods.Ctrl);
        Screen();
        Assert.Equal("", text.ToString()); // not editing yet
        Key(Render.Key.Enter);
        Screen();
        Key(Render.Key.V, KeyMods.Ctrl);
        Screen();
        Assert.Equal("/tmp/a b.nam", text.ToString());
    }

    private static readonly StripBlock[] Blocks =
    [
        new("Intro", 0, 10), new("Verse", 10, 30, StripMark.Good), new("Chorus", 30, 50, StripMark.Bad), new("Outro", 50, 60),
    ];

    private bool Strip(ref int from, ref int to, ref int cursor)
    {
        var changed = false;
        int f = from, t = to, c = cursor;
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.FocusByDefault();
            changed = ui.SectionStrip("sections", Blocks, ref f, ref t, ref c);
            ui.EndPanel();
        });
        (from, to, cursor) = (f, t, c);
        return changed;
    }

    [Fact]
    public void A_section_strip_moves_one_end_then_the_other()
    {
        int from = 0, to = 3, handle = 0;
        Strip(ref from, ref to, ref handle); // takes the focus
        // The start moves a section at a time and never past the end.
        Key(Render.Key.Right);
        Assert.True(Strip(ref from, ref to, ref handle));
        Assert.Equal((1, 3), (from, to));
        // Select switches to the end.
        Key(Render.Key.Enter);
        Strip(ref from, ref to, ref handle);
        Assert.Equal(1, handle);
        Key(Render.Key.Left);
        Strip(ref from, ref to, ref handle);
        Key(Render.Key.Left);
        Strip(ref from, ref to, ref handle);
        Key(Render.Key.Left);
        Strip(ref from, ref to, ref handle);
        Assert.Equal((1, 1), (from, to));
        Find("2. Verse   0:10 – 0:30");
    }

    [Fact]
    public void A_pointer_drags_the_nearer_end_of_a_section_strip()
    {
        int from = 0, to = 3, handle = 0;
        Strip(ref from, ref to, ref handle);
        // 40 of 60 seconds in: nearer the end, whose nearest section edge is the chorus's end at 50.
        Click(Area.X + Area.W * 46 / 60, Area.Y + 20);
        Strip(ref from, ref to, ref handle);
        Strip(ref from, ref to, ref handle);
        Assert.Equal((0, 2), (from, to));
    }

    private static readonly string[] Tones = ["Clean", "Crunch", "Lead", "Fuzz"];

    private bool Drop(ref int index, out bool back)
    {
        var changed = false;
        var i = index;
        var b = false;
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.FocusByDefault();
            changed = ui.Dropdown("Tone", ref i, Tones);
            ui.Button("Below");
            ui.EndPanel();
            b = ui.Back();
        });
        index = i;
        back = b;
        return changed;
    }

    [Fact]
    public void A_dropdown_opens_a_list_to_pick_from()
    {
        var index = 0;
        Drop(ref index, out _);
        Key(Render.Key.Enter);
        Drop(ref index, out _);
        Find("Lead"); // the list is open
        // Down moves in the list, not to the button below; Enter picks.
        Key(Render.Key.Down);
        Assert.False(Drop(ref index, out _));
        Key(Render.Key.Down);
        Drop(ref index, out _);
        Key(Render.Key.Enter);
        Assert.True(Drop(ref index, out _));
        Assert.Equal(2, index);
        // Back closes an open list without a change, and the screen doesn't see it.
        Key(Render.Key.Enter);
        Drop(ref index, out _);
        Key(Render.Key.Down);
        Drop(ref index, out _);
        Key(Render.Key.Escape);
        Drop(ref index, out var back);
        Assert.False(back);
        Assert.Equal(2, index);
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find("Fuzz"));
    }

    [Fact]
    public void A_click_on_a_dropdowns_list_picks_and_doesnt_reach_what_is_under_it()
    {
        var index = 0;
        Drop(ref index, out _);
        Click(Area.X + Area.W / 2, Area.Y + 20);
        Drop(ref index, out _);
        // The list is under the row: its fourth entry is where the button and more would be.
        var fuzz = Find("Fuzz").Rect;
        var unit = 1f; // 720 px high: a unit is a pixel
        Click(fuzz.X / unit + 4, fuzz.Y / unit + fuzz.H / unit / 2);
        Drop(ref index, out _);
        Drop(ref index, out _);
        Assert.Equal(3, index);
    }

    [Fact]
    public void A_knob_lets_the_arrows_move_the_focus_until_confirm_grabs_it()
    {
        var value = 0.5f;
        var changed = false;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            changed = ui.Knob(new RectF(100, 100, 80, 90), "Drive", ref value, 0.1f, "50 %", Vector4.One);
            ui.Knob(new RectF(200, 100, 80, 90), "Tone", ref value, 0.1f, "", Vector4.One);
            ui.EndPanel();
        });
        Screen();
        Assert.Equal(_ui.Id("Drive"), _ui.Focus);
        Key(Render.Key.Right); // not grabbed: moves to the next knob
        Screen();
        Assert.Equal(0.5f, value);
        Assert.Equal(_ui.Id("Tone"), _ui.Focus);
        Key(Render.Key.Left);
        Screen();
        Key(Render.Key.Enter); // grabs it
        Screen();
        Key(Render.Key.Up);
        Screen();
        Assert.True(changed);
        Assert.Equal(0.6f, value, 4);
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(0.7f, value, 4);
        Assert.Equal(_ui.Id("Drive"), _ui.Focus);
        Key(Render.Key.Escape); // lets go, and Back isn't left for the screen
        Screen();
        Assert.False(_ui.Back());
        Key(Render.Key.Right);
        Screen();
        Assert.Equal(_ui.Id("Tone"), _ui.Focus);
        Find("50 %");
    }

    [Fact]
    public void A_knob_turns_up_when_dragged_up()
    {
        var value = 0.2f;
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Knob(new RectF(100, 100, 80, 90), "Drive", ref value, 0.05f, "", Vector4.One);
            ui.EndPanel();
        });
        Screen();
        Pointer(InputKind.PointerMove, 140, 150);
        Pointer(InputKind.PointerDown, 140, 150);
        Screen();
        Pointer(InputKind.PointerMove, 140, 70);
        Screen();
        Assert.Equal(0.7f, value, 3);
        Pointer(InputKind.PointerMove, 140, 400); // far down: stops at the end
        Screen();
        Assert.Equal(0f, value);
    }

    [Fact]
    public void A_footswitch_flips_and_a_selector_goes_around()
    {
        var on = true;
        var index = 1;
        string[] options = ["A", "B", "C"];
        void Screen() => Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.Footswitch(new RectF(100, 100, 70, 70), "Stomp", ref on, Vector4.One);
            ui.Selector(new RectF(100, 200, 80, 56), "Mode", ref index, options);
            ui.EndPanel();
        });
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Assert.False(on);
        Click(130, 130);
        Screen();
        Assert.True(on);
        Key(Render.Key.Down);
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Key(Render.Key.Enter);
        Screen();
        Assert.Equal(0, index); // around the end
        Find("A");
        Click(110, 230); // the left half turns it back
        Screen();
        Assert.Equal(2, index);
    }

    [Fact]
    public void A_fretboard_places_frets_like_a_real_neck_and_follows_the_player()
    {
        FretboardLayout right = default, left = default, tight = default;
        Frame(ui =>
        {
            right = ui.Fretboard(new RectF(0, 0, 1000, 180), strings: 6, frets: 12);
            left = ui.Fretboard(new RectF(0, 0, 1000, 180), strings: 6, frets: 12, mirrored: true, lowStringOnTop: true);
            tight = ui.Fretboard(new RectF(0, 0, 1000, 96), strings: 6, frets: 5);
        });
        // The 12th fret ends the neck; the 7th is past its middle (frets close up toward the body).
        Assert.Equal(right.Neck.Right, right.FretX(12), 2);
        Assert.True(right.FretX(7) - right.FretX(0) > right.Neck.W / 2);
        Assert.True(right.FretX(1) - right.FretX(0) > right.FretX(12) - right.FretX(11));
        // Right-handed: headstock left, low string at the bottom. Left-handed and low on top: the other way.
        Assert.True(right.PegX(0) < right.FretX(0) && right.StringY(0) > right.StringY(5));
        Assert.True(left.PegX(0) > left.FretX(0) && left.StringY(0) < left.StringY(5));
        Assert.True(right.SpotX(0) < right.FretX(0) && left.SpotX(0) > left.FretX(0));
        // Strings too close for a peg each in a line: two columns, every peg still big enough for its name.
        Assert.False(right.Staggered);
        Assert.True(tight.Staggered && tight.Peg >= 22 && tight.PegX(0) != tight.PegX(1));
    }

    // ---- Rows, actions, list tools, tabs ----------------------------------------------------------------------

    [Fact]
    public void Buttons_in_a_row_of_actions_are_as_wide_as_their_words_and_a_dangerous_one_stands_at_the_end()
    {
        Frame(ui =>
        {
            ui.BeginPanel(Area);
            ui.BeginActions();
            ui.Button("Save");
            ui.Button("A much longer deed");
            ui.Button("Delete", danger: true);
            ui.EndActions();
            ui.EndPanel();
        });
        var save = Find("Save");
        var longer = Find("A much longer deed");
        var delete = Find("Delete");
        Assert.True(save.Rect.X < longer.Rect.X && longer.Rect.X < delete.Rect.X);
        Assert.True(longer.Rect.X - save.Rect.X < Area.W / 2, "the first button doesn't fill the row");
        Assert.True(delete.Rect.X > Area.X + Area.W / 2, "the dangerous one is at the far end");
    }

    [Fact]
    public void A_value_row_a_link_row_and_an_action_row_are_activated_like_buttons()
    {
        bool value = false, link = false, action = false;
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            value |= ui.ValueRow("Tone", "Clean");
            link |= ui.LinkRow("Highway look");
            action |= ui.ActionRow("Test sound", "Play");
            ui.EndPanel();
        }
        Frame(Body);
        Find("Clean");
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.True(value && !link && !action);
        Key(Render.Key.Down);
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.True(link && !action);
        Key(Render.Key.Down);
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.True(action);
    }

    [Fact]
    public void List_tools_report_the_one_pressed_and_skip_those_that_do_not_apply()
    {
        var pressed = ListTool.None;
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            var now = ui.ListTools(ListTool.Add | ListTool.Up | ListTool.Down | ListTool.Delete, ListTool.Add | ListTool.Down | ListTool.Delete);
            if (now != ListTool.None) pressed = now;
            ui.EndPanel();
        }
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.Equal(ListTool.Add, pressed);
        // Right from Add: Up doesn't apply (the first row), so Down is next, then Delete.
        Key(Render.Key.Right);
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.Equal(ListTool.Down, pressed);
        Key(Render.Key.Right);
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.Equal(ListTool.Delete, pressed);
    }

    [Fact]
    public void Right_from_a_dropdown_in_a_tool_row_reaches_its_tools()
    {
        string[] outputs = ["Speakers", "Headphones"];
        var index = 0;
        bool test = false, refresh = false;
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            ui.BeginToolRow(2);
            ui.Dropdown("Output", ref index, outputs);
            test |= ui.RowTool(Icon.Volume2, "test");
            refresh |= ui.RowTool(Icon.RefreshCw, "refresh");
            ui.EndToolRow();
            ui.EndPanel();
        }
        Frame(Body);
        Key(Render.Key.Right);
        Frame(Body);
        Key(Render.Key.Enter);
        Frame(Body);
        Assert.Equal(0, index); // (Right went to the tool: it didn't step the output)
        Assert.True(test && !refresh);
    }

    [Fact]
    public void A_choice_with_too_many_options_is_a_dropdown_and_page_tabs_step_with_ctrl_tab()
    {
        string[] notes = ["C", "C#", "D", "D#", "E", "F", "F#", "G"], pages = ["Tones", "Recorder"];
        int note = 0, page = 0;
        void Body(Gui ui)
        {
            ui.PageHeader("Studio");
            ui.PageTabs("pages", ref page, pages);
            ui.BeginPanel(ui.Page);
            ui.Choice("Note", ref note, notes);
            ui.EndPanel();
        }
        Frame(Body);
        // A dropdown shows the chosen one alone (its arrow is an icon), not every option side by side.
        Find("C");
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find("D#"));
        Key(Render.Key.Tab, KeyPress.Command);
        Frame(Body);
        Assert.Equal(1, page);
        Key(Render.Key.Tab, KeyPress.Command);
        Frame(Body);
        Assert.Equal(0, page);
    }

    [Fact]
    public void Tabs_move_with_left_and_right_and_stop_at_the_ends()
    {
        string[] names = ["Theory", "Technique", "Ear"];
        var index = 0;
        var changed = false;
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            changed = ui.Tabs("courses", ref index, names);
            ui.EndPanel();
        }
        Frame(Body);
        Key(Render.Key.Right);
        Frame(Body);
        Assert.True(changed);
        Assert.Equal(1, index);
        Key(Render.Key.Right);
        Frame(Body);
        Key(Render.Key.Right);
        Frame(Body);
        Assert.Equal(2, index);
        Assert.False(changed);
    }

    [Fact]
    public void An_icon_buttons_tip_shows_once_the_pointer_has_rested_on_it_and_goes_with_a_press()
    {
        var button = new RectF(200, 200, 40, 40);
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            ui.IconButton(button, Icon.Plus, "add", tip: "Add a thing");
            ui.EndPanel();
        }
        Pointer(InputKind.PointerMove, 10, 10);
        Pointer(InputKind.PointerMove, 220, 220);
        Frame(Body, dt: 0.1f);
        Assert.True(_ui.ShownTip.IsEmpty); // not at once
        for (var i = 0; i < 6; i++) Frame(Body, dt: 0.1f);
        Assert.Equal("Add a thing", _ui.ShownTip.ToString());
        // Under the button.
        var tip = Find("Add a thing");
        Assert.True(tip.Rect.Y >= button.Bottom);

        Pointer(InputKind.PointerDown, 220, 220);
        Frame(Body, dt: 0.1f);
        Pointer(InputKind.PointerUp, 220, 220);
        for (var i = 0; i < 10; i++) Frame(Body, dt: 0.1f);
        Assert.True(_ui.ShownTip.IsEmpty); // pressed: nothing left to explain while the pointer stays

        Pointer(InputKind.PointerMove, 10, 10);
        Frame(Body, dt: 0.1f);
        Pointer(InputKind.PointerMove, 220, 220);
        for (var i = 0; i < 7; i++) Frame(Body, dt: 0.1f);
        Assert.Equal("Add a thing", _ui.ShownTip.ToString()); // it left and came again
    }

    [Fact]
    public void A_tip_is_not_shown_to_the_keyboard()
    {
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            ui.IconButton(new RectF(200, 200, 40, 40), Icon.Plus, "add", tip: "Add a thing");
            ui.EndPanel();
        }
        Pointer(InputKind.PointerMove, 10, 10);
        Pointer(InputKind.PointerMove, 220, 220);
        Key(Render.Key.Down); // the keyboard is the device in use now
        for (var i = 0; i < 10; i++) Frame(Body, dt: 0.1f);
        Assert.True(_ui.ShownTip.IsEmpty);
    }

    [Fact]
    public void The_delete_key_is_the_delete_tool_of_the_list_that_has_the_focus()
    {
        var pressed = ListTool.None;
        var selected = 0;
        var canDelete = true;
        void Body(Gui ui)
        {
            ui.BeginPanel(Area);
            var list = ui.Id("things");
            var range = ui.BeginList("things", 3, ref selected, 200);
            for (var i = range.First; i < range.End; i++) ui.ListRow(i, out _);
            ui.EndList();
            pressed = ui.ListTools(ListTool.Add | ListTool.Delete, ListTool.Add | (canDelete ? ListTool.Delete : 0), list);
            ui.EndPanel();
        }
        Frame(Body);
        _ui.Focus = _ui.Id("things");
        Key(Render.Key.Delete);
        Frame(Body);
        Assert.Equal(ListTool.Delete, pressed);
        Frame(Body);
        Assert.Equal(ListTool.None, pressed); // once per press

        canDelete = false; // (a built-in thing)
        Key(Render.Key.Delete);
        Frame(Body);
        Assert.Equal(ListTool.None, pressed);

        canDelete = true;
        _ui.Focus = 0; // the focus is elsewhere
        Key(Render.Key.Delete);
        Frame(Body);
        Assert.Equal(ListTool.None, pressed);
    }

    [Fact]
    public void A_mouses_back_button_is_back_and_a_lost_focus_is_told_for_one_frame()
    {
        _ui.Input.Handle(new InputEvent { Kind = InputKind.PointerDown, Button = PointerButton.X1, X = 5, Y = 5 });
        _ui.Input.Handle(new InputEvent { Kind = InputKind.FocusLost });
        bool back = false, lost = false;
        Frame(ui => (back, lost) = (ui.Back(), ui.Input.FocusLost));
        Assert.True(back);
        Assert.True(lost);
        Frame(ui => (back, lost) = (ui.Back(), ui.Input.FocusLost));
        Assert.False(back);
        Assert.False(lost);
    }
}

public class SupportTests
{
    [Fact]
    public void A_missing_string_shows_its_key_and_entries_can_be_replaced()
    {
        var strings = new Strings();
        Assert.Equal("Back", strings["ui.hint.back"]);
        Assert.Equal("menu.play", strings["menu.play"]);
        strings.Add("menu.play", "Play").Add("ui.hint.back", "Zurück");
        Assert.Equal("Play", strings["menu.play"]);
        Assert.Equal("Zurück", strings["ui.hint.back"]);
    }

    [Fact]
    public void String_colours_match_across_instruments_in_both_palettes()
    {
        foreach (var palette in new[] { StringPalette.Standard, StringPalette.ColorBlind })
        {
            Assert.Equal(palette.Color(0, 6), palette.Color(0, 4));  // low E
            Assert.Equal(palette.Color(5, 6), palette.Color(6, 7));  // high e on a 7-string
            var colours = Enumerable.Range(0, 8).Select(s => palette.Color(s, 8)).Distinct().Count();
            Assert.Equal(8, colours);
        }
    }

    [Fact]
    public void Clip_rectangles_nest()
    {
        var list = new DrawList();
        list.PushClip(new RectF(0, 0, 100, 100));
        list.PushClip(new RectF(50, 50, 100, 100));
        list.Rect(new RectF(0, 0, 10, 10), Vector4.One);
        list.PopClip();
        list.Rect(new RectF(0, 0, 10, 10), Vector4.One);
        list.PopClip();
        Assert.Equal(new RectF(50, 50, 50, 50), list[0].Clip);
        Assert.Equal(new RectF(0, 0, 100, 100), list[1].Clip);
        Assert.Throws<InvalidOperationException>(list.PopClip);
    }

    [Fact]
    public void A_sentences_places_are_filled_by_name_and_format()
    {
        (string, object)[] args = [("expected", "E2"), ("cents", -3.4), ("db", -12.26)];
        Assert.Equal("E2: -3 cents, -12.3 dBFS.", Strings.Fill("{expected}: {cents:+0;-0} cents, {db:0.0} dBFS.", args));
        Assert.Equal("-12.26 dB, then E2 and {other}", Strings.Fill("{db} dB, then {expected} and {other}", args)); // an unknown place stays
        Assert.Equal("no places", Strings.Fill("no places", args));
        // A counted sentence has a key for one and a key for any other number.
        Assert.Equal("files.one", Strings.Counted("files", 1));
        Assert.Equal("files.many", Strings.Counted("files", 0));
        Assert.Equal("files.many", Strings.Counted("files", 7));
        Assert.Equal("open {brace", Strings.Fill("open {brace", args));
    }
}
