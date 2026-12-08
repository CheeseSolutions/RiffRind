using Fretbuzz.Render;

namespace Fretbuzz.Ui;

// Scrolling, in one place: a list, a scroll area and an open dropdown move by the same wheel step, ease the same
// way and share one scrollbar.
public sealed partial class Gui
{
    /// <summary>The rows one step of the wheel scrolls, wherever it scrolls.</summary>
    public const int WheelRows = 3;
    /// <summary>A scrolled view covers half of what is left to its target in this time (seconds).</summary>
    private const float ScrollHalfLife = 0.035f;
    /// <summary>Closer than this (units) the view is there.</summary>
    private const float ScrollArrived = 0.5f;
    private const float MinScrollThumb = 24;

    /// <summary>The id of a part of widget <paramref name="id"/> (its scrollbar): one no label hashes to by adding one.</summary>
    private static uint Part(uint id, uint part)
    {
        var hash = ((id ^ part) * 16777619u) ^ (id >> 13);
        return hash == 0 ? 1 : hash;
    }
    private const uint ScrollbarPart = 0x5C2011BA;

    /// <summary>
    /// One frame of a scrolled view of <paramref name="content"/> units seen through <paramref name="view"/>: the
    /// wheel over it moves the target by rows of <paramref name="rowHeight"/>, the target stays in range, and the
    /// offset eases to it (at once when nothing animates).
    /// </summary>
    private void Scroll(ref WidgetState state, RectF view, float content, float rowHeight)
    {
        if (Hit(view) && Input.Wheel != 0)
        {
            state.Target -= Input.Wheel * rowHeight * WheelRows;
            Input.Wheel = 0;
        }
        var max = Math.Max(0, content - view.H);
        state.Target = Math.Clamp(state.Target, 0, max);
        var left = state.Target - state.Offset;
        state.Offset = !Animate || MathF.Abs(left) < ScrollArrived ? state.Target : state.Offset + left * (1 - MathF.Pow(0.5f, _dt / ScrollHalfLife));
        state.Offset = Math.Clamp(state.Offset, 0, max);
    }

    /// <summary>Scrolls a view so that <paramref name="from"/>..<paramref name="to"/> of its content is in it (<paramref name="height"/> units high).</summary>
    private static void ScrollIntoView(ref WidgetState state, float from, float to, float height)
    {
        if (from < state.Target) state.Target = from;
        else if (to > state.Target + height) state.Target = to - height;
    }

    /// <summary>
    /// A vertical scrollbar in <paramref name="track"/> for <paramref name="content"/> units seen through
    /// <paramref name="view"/> units. The thumb is dragged from where it was grabbed; a press on the track beside
    /// it brings the thumb's middle there.
    /// </summary>
    private void Scrollbar(uint id, RectF track, ref WidgetState scrolled, float content, float view)
    {
        var max = Math.Max(0, content - view);
        if (max <= 0) return;
        var thumb = Math.Max(MinScrollThumb, track.H * view / content);
        var travel = track.H - thumb;
        var at = track.Y + travel * scrolled.Offset / max;
        var over = _disabled == 0 && Hit(track);
        ref var state = ref State(id);
        if (over && Input.PointerPressed)
        {
            _active = id;
            // Where on the thumb it was grabbed (its middle, when the press was beside it).
            state.Offset = _pointer.Y >= at && _pointer.Y <= at + thumb ? _pointer.Y - at : thumb / 2;
        }
        var dragged = _active == id && Input.PointerDown;
        if (dragged && travel > 0)
        {
            // The view follows the hand: no easing.
            scrolled.Offset = scrolled.Target = Math.Clamp((_pointer.Y - state.Offset - track.Y) / travel, 0, 1) * max;
            at = track.Y + travel * scrolled.Offset / max;
        }
        Draw.Rect(Px(track), Theme.Inset, track.W * Unit / 2);
        Draw.Rect(Px(new RectF(track.X, at, track.W, thumb)), dragged ? Theme.TextDim : over ? Theme.TextDisabled : Theme.ControlActive, track.W * Unit / 2);
    }

    // ---- Rules several controls share ----------------------------------------------------------------------------

    /// <summary>A controller that doesn't repeat (the guitar) crosses a range in this many steps at most.</summary>
    private const int CoarseSteps = 24;

    /// <summary>The step a key moves a value over <paramref name="range"/>: <paramref name="keyStep"/>, larger for a controller that doesn't repeat.</summary>
    private float KeyStep(float keyStep, float range) => Input.Device == NavDevice.Guitar ? Math.Max(keyStep, range / CoarseSteps) : keyStep;

    /// <summary>
    /// Confirm grabs a value control and lets it go again (while it is grabbed, every arrow changes the value: for
    /// controllers without left and right). True while it is grabbed.
    /// </summary>
    private bool Grabbed(uint id, in Interaction i)
    {
        if (_adjusting == id && !i.Focused) _adjusting = 0;
        if (i.Activated && !i.ByPointer) _adjusting = _adjusting == id ? 0 : id;
        return _adjusting == id;
    }

    /// <summary>The option <paramref name="step"/> places on from <paramref name="index"/>, around the ends.</summary>
    private static int Around(int index, int step, int count) => ((index + step) % count + count) % count;

    /// <summary>Which way an activation steps through options: on, except a click on the left half of <paramref name="area"/>.</summary>
    private int StepOf(in Interaction i, RectF area) => i.ByPointer && _pointer.X < area.CenterX ? -1 : 1;
}
