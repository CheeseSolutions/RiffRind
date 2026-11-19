using Fretbuzz.Render;

namespace Fretbuzz.Ui.Tests;

public class ScreenStackTests
{
    private sealed class Screen(string name, List<string> log, bool over = false) : IScreen
    {
        public Action? OnDraw;
        public bool WasActive;
        public void Enter() => log.Add($"enter {name}");
        public void Leave() => log.Add($"leave {name}");
        public bool DrawsOver => over;

        public void Draw(Ui ui, bool active)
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

    private readonly Ui _ui = new(new Font());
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
        Frame();
        Assert.Equal(["draw songs"], _log);
        Frame();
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
