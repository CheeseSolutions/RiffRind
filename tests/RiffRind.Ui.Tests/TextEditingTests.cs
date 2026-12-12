using RiffRind.Render;
using Xunit;

namespace RiffRind.Ui.Tests;

/// <summary>Editing a line of text: the rules (<see cref="TextBuffer"/>) and the field that maps keys and the pointer onto them.</summary>
public class TextEditingTests
{
    internal sealed class FakeClipboard : IClipboard
    {
        public string Text { get; set; } = "";
    }

    private static readonly Font SharedFont = new(); // metrics only
    private readonly Gui _ui = new(SharedFont) { Animate = false };
    private readonly FakeClipboard _clipboard = new();
    private static readonly RectF Area = new(100, 100, 400, 500);
    private long _now = 1_000_000_000;
    /// <summary>The control below the field is the one a screen opens on (as a list under its search field is).</summary>
    private bool _belowFirst;

    public TextEditingTests() => _ui.Clipboard = _clipboard;

    private bool Screen(TextBuffer text, bool search = false)
    {
        var changed = false;
        _ui.Begin(1280, 720, 1 / 60f);
        _ui.BeginPanel(Area);
        _ui.Button("Above");
        changed = _ui.TextField("Name", text, "A name", search);
        if (_belowFirst) _ui.FocusByDefault();
        _ui.Button("Below");
        _ui.EndPanel();
        _ui.End();
        return changed;
    }

    private void Key(Key key, KeyMods mods = KeyMods.None) => _ui.Input.Handle(new InputEvent { Kind = InputKind.KeyDown, Key = key, Mods = mods });

    private void Type(string text)
    {
        foreach (var rune in text.EnumerateRunes()) _ui.Input.Handle(new InputEvent { Kind = InputKind.Text, Char = rune });
    }

    private void Pointer(InputKind kind, float x, float y) => _ui.Input.Handle(new InputEvent { Kind = kind, X = x, Y = y, TimeNs = _now += 50_000_000 });

    /// <summary>Brings the focus to the field (it is the second control) and starts typing with Enter.</summary>
    private void Edit(TextBuffer text)
    {
        Screen(text);
        Key(Render.Key.Down);
        Screen(text);
        Key(Render.Key.Enter);
        Screen(text);
        Assert.True(_ui.WantsText);
    }

    /// <summary>Where the text box of the field is (units), from the frame drawn last: the first inset rectangle.</summary>
    private RectF Box()
    {
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Rect && c.Color == _ui.Theme.Inset) return c.Rect;
        throw new Xunit.Sdk.XunitException("No text box was drawn.");
    }

    // ---- The rules ---------------------------------------------------------------------------------------------

    [Fact]
    public void Typing_goes_to_the_caret_and_stops_when_the_buffer_is_full()
    {
        var text = new TextBuffer("abc", capacity: 4);
        text.MoveTo(1);
        Assert.True(text.Insert('X'));
        Assert.False(text.Insert('Y'));
        Assert.Equal("aXbc", text.ToString());
        Assert.True(text.Delete(+1));
        Assert.Equal("aXc", text.ToString());
        text.MoveTo(0);
        Assert.False(text.Delete(-1));
    }

    [Fact]
    public void Arrows_move_by_character_or_word_and_select_with_shift()
    {
        var text = new TextBuffer("drop d, open-g");
        text.MoveTo(0);
        text.Move(+1, word: true);
        Assert.Equal(4, text.Cursor); // behind "drop"
        text.Move(+1, word: true);
        Assert.Equal(6, text.Cursor); // behind "d"
        text.Move(+1, word: true, select: true);
        Assert.Equal(", open", text.Selected.ToString());
        text.Move(-1, word: true, select: true);
        Assert.Equal(", ", text.Selected.ToString()); // back to the word's start: the selection shrinks
        text.MoveToEdge(+1);
        text.Move(-1, word: true);
        Assert.Equal(13, text.Cursor); // before "g"
        text.Move(-1, select: true);
        Assert.Equal("-", text.Selected.ToString());
    }

    [Fact]
    public void An_arrow_without_shift_collapses_the_selection_to_that_side()
    {
        var text = new TextBuffer("abcdef");
        text.MoveTo(1);
        text.MoveTo(4, select: true);
        text.Move(-1);
        Assert.Equal((1, false), (text.Cursor, text.HasSelection));
        text.MoveTo(4, select: true);
        text.Move(+1);
        Assert.Equal((4, false), (text.Cursor, text.HasSelection));
    }

    [Fact]
    public void Typing_and_erasing_replace_the_selection()
    {
        var text = new TextBuffer("My tuning");
        text.SelectWord(5);
        Assert.Equal("tuning", text.Selected.ToString());
        text.Insert("tone");
        Assert.Equal("My tone", text.ToString());
        text.SelectAll();
        Assert.True(text.Delete(-1));
        Assert.Equal(0, text.Length);
    }

    [Fact]
    public void Erasing_by_word_takes_the_word_and_the_gap_before_the_caret()
    {
        var text = new TextBuffer("one two  three");
        Assert.True(text.Delete(-1, word: true));
        Assert.Equal("one two  ", text.ToString());
        Assert.True(text.Delete(-1, word: true));
        Assert.Equal("one ", text.ToString());
        text.MoveTo(0);
        Assert.True(text.Delete(+1, word: true));
        Assert.Equal(" ", text.ToString());
    }

    [Fact]
    public void Undo_takes_back_a_run_of_typing_as_one_step_and_redo_brings_it_again()
    {
        var text = new TextBuffer("");
        foreach (var c in "abc") text.Insert(c);
        text.MoveTo(0); // moving the caret ends the run
        foreach (var c in "XY") text.Insert(c);
        Assert.Equal("XYabc", text.ToString());
        Assert.True(text.Undo());
        Assert.Equal("abc", text.ToString());
        Assert.True(text.Undo());
        Assert.Equal("", text.ToString());
        Assert.False(text.Undo());
        Assert.True(text.Redo());
        Assert.True(text.Redo());
        Assert.Equal("XYabc", text.ToString());
        Assert.False(text.Redo());
        // An edit after undoing: nothing to redo any more.
        text.Undo();
        text.Insert('!');
        Assert.False(text.Redo());
        Assert.Equal("!abc", text.ToString()); // the caret is back where the undone typing began
    }

    [Fact]
    public void Undo_forgets_the_oldest_steps_only()
    {
        var text = new TextBuffer("");
        for (var i = 0; i < TextBuffer.UndoSteps + 10; i++)
        {
            text.Insert((char)('a' + i % 26));
            text.MoveTo(text.Length); // every character its own step
        }
        var steps = 0;
        while (text.Undo()) steps++;
        Assert.Equal(TextBuffer.UndoSteps, steps);
        Assert.Equal(10, text.Length);
    }

    [Fact]
    public void A_character_of_two_is_never_split()
    {
        var text = new TextBuffer("a🎸b");
        text.Move(-1);
        text.Move(-1);
        Assert.Equal(1, text.Cursor);
        text.MoveTo(2); // its middle
        Assert.Equal(1, text.Cursor);
        Assert.True(text.Delete(+1));
        Assert.Equal("ab", text.ToString());
        var small = new TextBuffer("", capacity: 1);
        Assert.False(small.Insert("🎸"));
        Assert.Equal(0, small.Length);
    }

    [Fact]
    public void Revert_brings_back_the_kept_text_and_can_be_undone()
    {
        var text = new TextBuffer("Player 1");
        text.Keep();
        text.SelectAll();
        text.Insert("X");
        Assert.True(text.Revert());
        Assert.Equal("Player 1", text.ToString());
        Assert.False(text.Revert());
        Assert.True(text.Undo());
        Assert.Equal("X", text.ToString());
    }

    // ---- The field ---------------------------------------------------------------------------------------------

    [Fact]
    public void Enter_selects_everything_so_typing_replaces_it()
    {
        var text = new TextBuffer("Player 1");
        Edit(text);
        Type("Ann");
        Assert.True(Screen(text));
        Assert.Equal("Ann", text.ToString());
    }

    [Fact]
    public void A_typed_character_at_the_focused_field_starts_typing()
    {
        var text = new TextBuffer("old");
        Screen(text);
        Key(Render.Key.Down);
        Screen(text);
        Screen(text);
        Assert.True(_ui.AcceptsText);
        Assert.False(_ui.WantsText);
        Type("n");
        Assert.True(Screen(text));
        Assert.True(_ui.WantsText);
        Assert.Equal("n", text.ToString());
    }

    [Fact]
    public void Shift_and_ctrl_select_by_word_and_ctrl_backspace_erases_a_word()
    {
        var text = new TextBuffer("one two three");
        Edit(text);
        Key(Render.Key.End);
        Key(Render.Key.Left, KeyMods.Ctrl | KeyMods.Shift);
        Screen(text);
        Assert.Equal("three", text.Selected.ToString());
        Key(Render.Key.Home, KeyMods.Shift);
        Screen(text);
        Assert.Equal("one two three", text.Selected.ToString());
        Key(Render.Key.End);
        Key(Render.Key.Backspace, KeyMods.Ctrl);
        Assert.True(Screen(text));
        Assert.Equal("one two ", text.ToString());
        Key(Render.Key.Home);
        Key(Render.Key.Delete, KeyMods.Ctrl);
        Assert.True(Screen(text));
        Assert.Equal(" two ", text.ToString());
    }

    [Fact]
    public void Copy_cut_and_paste_go_through_the_clipboard()
    {
        var text = new TextBuffer("one two");
        Edit(text);
        Key(Render.Key.End);
        Key(Render.Key.Left, KeyMods.Ctrl | KeyMods.Shift);
        Key(Render.Key.C, KeyMods.Ctrl);
        Screen(text);
        Assert.Equal("two", _clipboard.Text);
        Key(Render.Key.A, KeyMods.Ctrl);
        Key(Render.Key.X, KeyMods.Ctrl);
        Assert.True(Screen(text));
        Assert.Equal(("", "one two"), (text.ToString(), _clipboard.Text));
        Key(Render.Key.V, KeyMods.Ctrl);
        Key(Render.Key.V, KeyMods.Ctrl);
        Screen(text);
        Assert.Equal("one twoone two", text.ToString());
        // Ctrl+Shift+V is not Ctrl+V's business... but Shift+Ctrl+Z is redo.
        Key(Render.Key.Z, KeyMods.Ctrl);
        Screen(text);
        Assert.Equal("one two", text.ToString());
        Key(Render.Key.Z, KeyMods.Ctrl | KeyMods.Shift);
        Screen(text);
        Assert.Equal("one twoone two", text.ToString());
        Key(Render.Key.Z, KeyMods.Ctrl);
        Key(Render.Key.Y, KeyMods.Ctrl);
        Screen(text);
        Assert.Equal("one twoone two", text.ToString());
    }

    [Fact]
    public void Escape_ends_typing_with_the_text_as_it_was()
    {
        var text = new TextBuffer("Guitar");
        Edit(text);
        Type("Bass");
        Screen(text);
        Assert.Equal("Bass", text.ToString());
        Key(Render.Key.Escape);
        Assert.True(Screen(text)); // the text changed back: whoever saves it hears of it
        Assert.False(_ui.WantsText);
        Assert.Equal("Guitar", text.ToString());
    }

    [Fact]
    public void A_click_puts_the_caret_where_it_was_clicked_and_a_drag_selects()
    {
        var text = new TextBuffer("abcdefgh");
        Screen(text);
        var box = Box();
        var y = box.CenterY;
        float X(int index) => box.X + 8 + _ui.TextWidth(text.Span[..index]);
        Pointer(InputKind.PointerMove, X(3) + 1, y);
        Pointer(InputKind.PointerDown, X(3) + 1, y);
        Screen(text);
        Assert.True(_ui.WantsText);
        Assert.Equal((3, false), (text.Cursor, text.HasSelection));
        Pointer(InputKind.PointerMove, X(6) - 1, y);
        Screen(text);
        Assert.Equal("def", text.Selected.ToString());
        Pointer(InputKind.PointerUp, X(6) - 1, y);
        Screen(text);
        Assert.Equal("def", text.Selected.ToString());
    }

    [Fact]
    public void A_double_click_selects_the_word_and_a_triple_click_everything()
    {
        var text = new TextBuffer("drop tuning");
        Screen(text);
        var box = Box();
        var x = box.X + 8 + _ui.TextWidth("drop tu");
        void Click()
        {
            Pointer(InputKind.PointerDown, x, box.CenterY);
            Pointer(InputKind.PointerUp, x, box.CenterY);
            Screen(text);
        }
        Pointer(InputKind.PointerMove, x, box.CenterY);
        Click();
        Assert.False(text.HasSelection);
        Click();
        Assert.Equal("tuning", text.Selected.ToString());
        Click();
        Assert.Equal("drop tuning", text.Selected.ToString());
        _now += 2_000_000_000; // much later: a first click again
        Click();
        Assert.False(text.HasSelection);
    }

    [Fact]
    public void Ctrl_F_goes_to_the_search_field_from_anywhere_on_the_screen()
    {
        var text = new TextBuffer("abc");
        _belowFirst = true;
        Screen(text, search: true);
        Assert.Equal(_ui.Id("Below"), _ui.Focus);
        Key(Render.Key.F, KeyMods.Ctrl);
        Screen(text, search: true);
        Screen(text, search: true);
        Assert.Equal(_ui.Id("Name"), _ui.Focus);
        Assert.True(_ui.WantsText);
        Assert.Equal("abc", text.Selected.ToString());
    }

    [Fact]
    public void An_empty_field_shows_its_placeholder_and_a_long_text_ends_in_dots_at_rest()
    {
        var text = new TextBuffer("");
        Screen(text);
        Assert.Contains(_ui.Draw.Commands.ToArray(), c => c.Kind == DrawKind.Text && _ui.Draw.TextOf(c).SequenceEqual("A name"));
        text.Set(new string('w', 100));
        Screen(text);
        Assert.Contains(_ui.Draw.Commands.ToArray(), c => c.Kind == DrawKind.Text && _ui.Draw.TextOf(c).SequenceEqual("..."));
    }

    [Fact]
    public void Names_beyond_western_europe_and_curly_quotes_have_glyphs()
    {
        // A character without a glyph has no width: it would be a hole in a song's name.
        foreach (var c in "őűłčşğœŽ‘’“”–…") Assert.True(SharedFont.Width(c.ToString(), 20) > 0, $"no glyph for {c}");
        foreach (var c in "őČ") Assert.True(SharedFont.Width(c.ToString(), 20, face: 1) > 0, $"no bold glyph for {c}");
    }

    [Fact]
    public void Editing_does_not_allocate()
    {
        var text = new TextBuffer("some text to edit");
        Edit(text);
        Type("x");
        Key(Render.Key.C, KeyMods.Ctrl); // (nothing selected: nothing copied, the clipboard's string is the only allocation of copying)
        Screen(text); // the undo steps exist from the first edit on
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            Type("ab");
            Key(Render.Key.Left, KeyMods.Ctrl | KeyMods.Shift);
            Key(Render.Key.Backspace);
            Key(Render.Key.Z, KeyMods.Ctrl);
            Screen(text);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
