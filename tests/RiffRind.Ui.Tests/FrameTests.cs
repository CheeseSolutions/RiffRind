using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.Ui.Tests;

/// <summary>The window's own frame: its buttons in the header, the header a handle to move the window by.</summary>
public class FrameTests
{
    private sealed class FakeFrame : IWindowFrame
    {
        public bool Drawn { get; set; } = true;
        public bool Maximized { get; set; }
        public FrameRegions Regions { get; } = new();
        public int Minimized, Toggled, Closed;
        public void Minimize() => Minimized++;
        public void ToggleMaximize() => Toggled++;
        public void Close() => Closed++;
    }

    private static readonly Font SharedFont = new();
    private readonly FakeFrame _frame = new();
    private readonly Gui _ui;

    public FrameTests() => _ui = new Gui(SharedFont) { Animate = false, Frame = _frame };

    private RectF _free;

    private void Header() => Frame(ui => _free = ui.PageHeader("Settings"));

    private void Frame(Action<Gui> body)
    {
        _ui.Begin(1280, 720, 1 / 60f);
        body(_ui);
        _ui.End();
    }

    /// <summary>A unit position as window (here: pixel) coordinates.</summary>
    private (float X, float Y) At(float x, float y) => (x * _ui.Unit, y * _ui.Unit);

    private void Click(float x, float y)
    {
        var (px, py) = At(x, y);
        _ui.Input.Handle(new InputEvent { Kind = InputKind.PointerMove, X = px, Y = py });
        _ui.Input.Handle(new InputEvent { Kind = InputKind.PointerDown, X = px, Y = py, TimeNs = 1 });
        _ui.Input.Handle(new InputEvent { Kind = InputKind.PointerUp, X = px, Y = py, TimeNs = 2 });
    }

    [Fact]
    public void The_header_moves_the_window_but_its_buttons_do_not()
    {
        Header();
        var regions = _frame.Regions;
        var (titleX, titleY) = At(_ui.Width / 2, 20);
        Assert.True(regions.Drags(titleX, titleY));
        var (backX, backY) = At(_ui.Theme.PageMargin + 10, 28); // the way back
        Assert.False(regions.Drags(backX, backY));
        var (closeX, closeY) = At(_ui.Width - 10, 20);
        Assert.False(regions.Drags(closeX, closeY));
        var (bodyX, bodyY) = At(_ui.Width / 2, _ui.Theme.HeaderHeight + 40);
        Assert.False(regions.Drags(bodyX, bodyY));
        // What a screen puts in the header's right part stays clear of the window's buttons.
        Assert.True(_free.Right <= _ui.Width - 3 * 46);
    }

    [Fact]
    public void The_window_buttons_minimize_maximize_and_close()
    {
        Header();
        Click(_ui.Width - 46 * 2.5f, 20);
        Header();
        Click(_ui.Width - 46 * 1.5f, 20);
        Header();
        Click(_ui.Width - 46 * 0.5f, 20);
        Header();
        Assert.Equal((1, 1, 1), (_frame.Minimized, _frame.Toggled, _frame.Closed));
    }

    [Fact]
    public void Without_a_header_only_a_thin_strip_moves_the_window()
    {
        Frame(_ => { });
        var (topX, topY) = At(_ui.Width / 2, 4);
        Assert.True(_frame.Regions.Drags(topX, topY));
        var (lowX, lowY) = At(_ui.Width / 2, 30);
        Assert.False(_frame.Regions.Drags(lowX, lowY));
    }

    [Fact]
    public void Fullscreen_has_no_frame_and_a_native_window_none_of_this()
    {
        _frame.Drawn = false;
        Header();
        Assert.Equal(_ui.Width - _ui.Theme.PageMargin, _free.Right, 2);
        var (x, y) = At(_ui.Width / 2, 20);
        Assert.False(_frame.Regions.Drags(x, y));
    }

    [Fact]
    public void A_frame_with_its_window_buttons_does_not_allocate()
    {
        void Screen()
        {
            _ui.Begin(1920, 1080, 1 / 60f);
            _ui.PageHeader("Settings");
            _ui.BeginPanel(_ui.Page);
            _ui.Button("Play");
            _ui.EndPanel();
            _ui.End();
        }
        for (var i = 0; i < 10; i++) Screen(); // buffers grow, code is compiled
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            _ui.Input.Handle(new InputEvent { Kind = InputKind.PointerMove, X = 1900 - i, Y = 20 });
            Screen();
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
