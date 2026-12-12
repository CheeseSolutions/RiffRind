using RiffRind.Render;
using Xunit;

namespace RiffRind.Ui.Tests;

/// <summary>Scrolling: one wheel step everywhere, a view that eases to where it is going, a scrollbar dragged from where it was grabbed.</summary>
public class ScrollTests
{
    private static readonly Font SharedFont = new(); // metrics only
    private readonly Gui _ui = new(SharedFont);
    private static readonly RectF Area = new(100, 100, 400, 400);
    private const int Rows = 1000;
    private int _selected;

    private ListRange List(float dt = 1 / 60f)
    {
        _ui.Begin(1280, 720, dt);
        _ui.BeginPanel(Area);
        var range = _ui.BeginList("rows", Rows, ref _selected, 400);
        _ui.EndList();
        _ui.EndPanel();
        _ui.End();
        return range;
    }

    private void Pointer(InputKind kind, float x, float y) => _ui.Input.Handle(new InputEvent { Kind = kind, X = x, Y = y });

    /// <summary>The scrollbar's thumb (units), from the frame drawn last: the last rectangle of the bar's width.</summary>
    private RectF Thumb()
    {
        RectF thumb = default;
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Rect && MathF.Abs(c.Rect.W - _ui.Theme.ScrollbarWidth) < 0.01f) thumb = c.Rect;
        return thumb;
    }

    [Fact]
    public void A_wheel_step_scrolls_three_rows_and_the_view_eases_there()
    {
        List();
        Pointer(InputKind.PointerMove, 200, 200);
        _ui.Input.Handle(new InputEvent { Kind = InputKind.Wheel, Y = -1 });
        var first = List().First;
        Assert.InRange(first, 0, Gui.WheelRows - 1); // on its way
        for (var k = 0; k < 60; k++) first = List().First;
        Assert.Equal(Gui.WheelRows, first);
    }

    [Fact]
    public void Nothing_eases_when_nothing_animates()
    {
        _ui.Animate = false;
        List();
        Pointer(InputKind.PointerMove, 200, 200);
        _ui.Input.Handle(new InputEvent { Kind = InputKind.Wheel, Y = -2 });
        Assert.Equal(2 * Gui.WheelRows, List().First);
    }

    [Fact]
    public void A_thumb_is_dragged_from_where_it_was_grabbed()
    {
        _ui.Animate = false;
        List();
        var thumb = Thumb();
        Assert.True(thumb.H >= 24);
        // Grabbed near its lower end: it doesn't jump to put its middle under the pointer.
        var x = thumb.CenterX;
        var grab = thumb.Bottom - 2;
        Pointer(InputKind.PointerMove, x, grab);
        Pointer(InputKind.PointerDown, x, grab);
        Assert.Equal(0, List().First);
        Pointer(InputKind.PointerMove, x, grab + 100);
        List();
        Assert.Equal(thumb.Y + 100, Thumb().Y, 0.5f);
        Pointer(InputKind.PointerUp, x, grab + 100);
        List();
        Assert.Equal(thumb.Y + 100, Thumb().Y, 0.5f);
    }

    [Fact]
    public void A_press_on_the_track_brings_the_thumbs_middle_there()
    {
        _ui.Animate = false;
        List();
        var thumb = Thumb();
        Pointer(InputKind.PointerMove, thumb.CenterX, 400);
        Pointer(InputKind.PointerDown, thumb.CenterX, 400);
        List();
        Assert.Equal(400, Thumb().CenterY, 0.5f);
    }
}
