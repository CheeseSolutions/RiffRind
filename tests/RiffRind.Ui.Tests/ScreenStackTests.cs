using RiffRind.Render;
using RiffRind.Ui.Guitar;

namespace RiffRind.Ui.Tests;

public class ScreenStackTests
{
    private sealed class Screen(string name, List<string> log, bool over = false) : IScreen
    {
        public Action? OnDraw;
        public bool WasActive;
        public void Enter() => log.Add($"enter {name}");
        public void Leave() => log.Add($"leave {name}");
        public bool DrawsOver => over;

        public void Draw(Gui ui, bool active)
        {
            WasActive = active;
            log.Add($"draw {name}");
            ui.BeginPanel(new RectF(0, 0, 200, 300));
            ui.Button($"{name} one");
            ui.Button($"{name} two");
            ui.EndPanel();
            OnDraw?.Invoke();
        }
    }

    private readonly Gui _ui = new(new Font());
    private readonly ScreenStack _stack = new();
    private readonly List<string> _log = [];

    private void Frame()
    {
        _log.Clear();
        _ui.Begin(1280, 720, 1 / 60f);
        _stack.Draw(_ui);
        _ui.End();
    }

    private void Key(Key key) => _ui.Input.Handle(new InputEvent { Kind = InputKind.KeyDown, Key = key });

    [Fact]
    public void Only_the_top_screen_is_drawn_and_a_pop_goes_back()
    {
        var menu = new Screen("menu", _log);
        var songs = new Screen("songs", _log);
        _stack.Push(menu);
        Frame();
        Assert.Equal(["enter menu", "draw menu"], _log);
        _stack.Push(songs);
        Frame();
        Assert.Equal(["enter songs", "draw songs"], _log);
        songs.OnDraw = () => _stack.Pop(); // closes itself while drawing: this frame still completes
        Assert.False(_stack.Changing);
        Frame();
        Assert.Equal(["draw songs"], _log);
        Assert.True(_stack.Changing); // it has yet to leave: what it lets go of then isn't to be opened before
        Frame();
        Assert.False(_stack.Changing);
        Assert.Equal(["leave songs", "draw menu"], _log);
        Assert.Same(menu, _stack.Top);
    }

    [Fact]
    public void A_screen_gets_its_focus_back()
    {
        _stack.Push(new Screen("menu", _log));
        Frame();
        Key(Render.Key.Down);
        Frame();
        Assert.Equal(_ui.Id("menu two"), _ui.Focus);
        _stack.Push(new Screen("songs", _log));
        Frame();
        Frame();
        Assert.Equal(_ui.Id("songs one"), _ui.Focus);
        _stack.Pop();
        Frame();
        Assert.Equal(_ui.Id("menu two"), _ui.Focus);
    }

    [Fact]
    public void A_screen_that_draws_over_shows_the_one_below_without_giving_it_input()
    {
        var play = new Screen("play", _log);
        var pause = new Screen("pause", _log, over: true);
        _stack.Push(play);
        _stack.Push(pause);
        Frame();
        Assert.Equal(["enter play", "enter pause", "draw play", "draw pause"], _log);
        Assert.False(play.WasActive);
        Assert.True(pause.WasActive);
        Key(Render.Key.Down);
        Frame();
        Assert.Equal(_ui.Id("pause two"), _ui.Focus); // the covered screen's buttons can't be focused
        _stack.Pop(2);
        Frame();
        Assert.Equal(0, _stack.Count);
        _stack.Clear(_ui);
    }
}

public class GuitarButtonTests
{
    private static string Map(int strings) =>
        string.Join(' ', Enumerable.Range(0, strings).Select(s => GuitarButtons.Action(s, strings)?.ToString() ?? "-"));

    [Fact]
    public void The_lowest_string_goes_back_the_highest_confirms_and_the_ones_between_move()
    {
        Assert.Equal("Back Up Down Confirm", Map(4));
        Assert.Equal("Back Up Down Right Confirm", Map(5));
        Assert.Equal("Back Up Down Left Right Confirm", Map(6));
        Assert.Equal("Back - Up Down Left Right Confirm", Map(7));
        Assert.Equal("Back - - Up Down Left Right Confirm", Map(8));
        Assert.Equal(1, GuitarButtons.String(NavAction.Up, 6));
        Assert.Equal(-1, GuitarButtons.String(NavAction.Left, 4));
    }

    [Fact]
    public void A_slider_is_adjusted_with_up_and_down_after_confirm()
    {
        var ui = new Gui(new Font());
        var value = 0f;
        void Frame(NavAction? action)
        {
            if (action is { } a) ui.Input.Push(a);
            ui.Begin(1280, 720, 1 / 60f);
            ui.BeginPanel(new RectF(0, 0, 400, 400));
            ui.Slider("Volume", ref value, 0, 48, 1);
            ui.Button("Below");
            ui.EndPanel();
            ui.End();
        }
        Frame(null);
        Frame(NavAction.Confirm);
        Frame(NavAction.Up);
        Assert.Equal(2, value);               // a guitar moves in 24ths of the range
        Assert.Equal(ui.Id("Volume"), ui.Focus);
        Frame(NavAction.Down);
        Assert.Equal(0, value);
        Frame(NavAction.Confirm);             // done adjusting: Down moves on
        Frame(NavAction.Down);
        Frame(null);
        Assert.Equal(ui.Id("Below"), ui.Focus);
    }

    [Fact]
    public void The_hint_bar_shows_the_strings_in_their_colours()
    {
        var ui = new Gui(new Font()) { GuitarStrings = ["E", "A", "D", "G", "B", "E"] };
        NavHint[] hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select")];
        ui.Input.Push(NavAction.Down);
        ui.Begin(1280, 720, 1 / 60f);
        ui.HintBar(hints);
        ui.End();
        var texts = new List<string>();
        var colours = new List<System.Numerics.Vector4>();
        foreach (var c in ui.Draw.Commands)
        {
            if (c.Kind == DrawKind.Text) texts.Add(ui.Draw.TextOf(c).ToString());
            if (c.Kind == DrawKind.Rect && c.Rect.W < 30 && c.Rect.Y > 600) colours.Add(c.Color);
        }
        Assert.Equal(["A", "D", "Move", "E", "Select"], texts);
        Assert.Equal([ui.Theme.Strings.Color(1, 6), ui.Theme.Strings.Color(2, 6), ui.Theme.Strings.Color(5, 6)], colours);
    }
}
