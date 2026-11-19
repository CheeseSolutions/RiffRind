namespace Fretbuzz.Ui;

/// <summary>One screen of the app: it draws itself with the <see cref="Ui"/> every frame while it is showing.</summary>
public interface IScreen
{
    /// <summary>The screen was pushed: it is on the stack from now on.</summary>
    void Enter() { }

    /// <summary>The screen was popped: let go of what it holds.</summary>
    void Leave() { }

    /// <summary>The screens stop being drawn for a while (something covers the whole window): stop what only runs while showing.</summary>
    void Hide() { }

    /// <summary>
    /// Draws a frame. <paramref name="active"/> is false while another screen is drawn over this one (see
    /// <see cref="DrawsOver"/>): the screen is visible, but the input is not its own.
    /// </summary>
    void Draw(Ui ui, bool active);

    /// <summary>True for a screen that covers only part of the one below (a pause menu, a dialog), which is then drawn first.</summary>
    bool DrawsOver => false;
}

/// <summary>
/// The screens that are open, the top one showing. Push opens a screen over the current one, Pop goes back. A
/// change asked for during a frame takes effect before the next one, so a screen can close itself while it draws.
/// Each screen gets the focus back it had when it was covered.
/// </summary>
public sealed class ScreenStack
{
    private readonly List<(IScreen Screen, uint Focus)> _screens = [];
    private readonly List<(IScreen? Push, int Pop)> _pending = [];

    public int Count => _screens.Count;
    public IScreen? Top => _screens.Count > 0 ? _screens[^1].Screen : null;

    /// <summary>Opens <paramref name="screen"/> over the current one.</summary>
    public void Push(IScreen screen) => _pending.Add((screen, 0));

    /// <summary>Closes the top <paramref name="count"/> screens.</summary>
    public void Pop(int count = 1) => _pending.Add((null, count));

    /// <summary>Applies the changes asked for since the last frame.</summary>
    public void Apply(Ui ui)
    {
        // By index: a screen may ask for more while it enters or leaves.
        for (var i = 0; i < _pending.Count; i++)
        {
            var (push, pop) = _pending[i];
            if (push is not null)
            {
                if (_screens.Count > 0) _screens[^1] = (_screens[^1].Screen, ui.Focus);
                _screens.Add((push, 0));
                ui.Focus = 0; // the new screen's default
                push.Enter();
                continue;
            }
            for (; pop > 0 && _screens.Count > 0; pop--)
            {
                var top = _screens[^1].Screen;
                _screens.RemoveAt(_screens.Count - 1);
                top.Leave();
                ui.Focus = _screens.Count > 0 ? _screens[^1].Focus : 0;
            }
        }
        _pending.Clear();
    }

    /// <summary>Draws the top screen, after the ones it draws over. Call between <see cref="Ui.Begin"/> and <see cref="Ui.End"/>.</summary>
    public void Draw(Ui ui)
    {
        Apply(ui);
        if (_screens.Count == 0) return;
        var first = _screens.Count - 1;
        while (first > 0 && _screens[first].Screen.DrawsOver) first--;
        for (var i = first; i < _screens.Count; i++)
        {
            var active = i == _screens.Count - 1;
            if (!active) ui.BeginDisabled();
            _screens[i].Screen.Draw(ui, active);
            if (!active) ui.EndDisabled();
        }
    }

    /// <summary>Tells every open screen that it won't be drawn for a while (see <see cref="IScreen.Hide"/>).</summary>
    public void Hide()
    {
        foreach (var (screen, _) in _screens) screen.Hide();
    }

    /// <summary>Closes every screen (at exit, while what they hold can still be released).</summary>
    public void Clear(Ui ui)
    {
        Apply(ui);
        Pop(_screens.Count);
        Apply(ui);
    }
}
