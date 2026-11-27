using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Ui;

/// <summary>
/// Controls that look like the hardware they stand for (knobs, footswitches, rotary selectors), placed at a rectangle
/// the caller lays out, for screens drawn as objects rather than forms (the pedalboard). Arrows move the focus
/// between them as between any widgets, so a knob is turned after Confirm grabs it.
/// </summary>
public sealed partial class Gui
{
    /// <summary>
    /// A button at <paramref name="rect"/> instead of the next place in the layout; true in the frame it is activated.
    /// </summary>
    public bool Button(RectF rect, ReadOnlySpan<char> label, TextStyle style = TextStyle.Body)
    {
        var i = Interact(Id(label), rect);
        Draw.Rect(Px(rect), Fill(i), Theme.Radius * Unit);
        TextIn(rect.Inset(Math.Min(Theme.Padding, rect.W / 6), 0), Visible(label), Disabled ? Theme.TextDisabled : Theme.Text, style, Align.Center);
        FocusMark(rect, i);
        return i.Activated;
    }

    /// <summary>
    /// An area at <paramref name="rect"/> that the pointer grabs and drags sideways, and the wheel turns (not
    /// focusable: keys are the caller's). <paramref name="x"/> is where the pointer is (units),
    /// <paramref name="dx"/> how far it moved since the last frame while it holds the area, <paramref name="wheel"/>
    /// the wheel's steps over it. True while it is held.
    /// </summary>
    public bool DragArea(ReadOnlySpan<char> id, RectF rect, out float x, out float dx, out float wheel)
    {
        var uid = Id(id);
        var i = Interact(uid, rect, focusable: false);
        x = _pointer.X;
        dx = wheel = 0;
        if (Disabled) return false;
        ref var state = ref State(uid);
        if (i.Hovered && Input.PointerPressed) state.Offset = _pointer.X;
        if (i.Held)
        {
            dx = _pointer.X - state.Offset;
            state.Offset = _pointer.X;
        }
        if (i.Hovered && Input.Wheel != 0)
        {
            wheel = Input.Wheel;
            Input.Wheel = 0;
        }
        return i.Held;
    }

    /// <summary>
    /// A knob over 0..1 (<paramref name="value"/>) in <paramref name="rect"/>: its name above, <paramref name="text"/>
    /// (the value as the caller words it) below. Confirm grabs it, then any arrow turns it by
    /// <paramref name="keyStep"/> until Confirm or Back lets go; the pointer drags it up and down, the wheel turns it.
    /// <paramref name="arc"/> colours the lit part of the scale. True when it changed.
    /// </summary>
    public bool Knob(RectF rect, ReadOnlySpan<char> label, ref float value, float keyStep, ReadOnlySpan<char> text, Vector4 arc)
    {
        var id = Id(label);
        var i = Interact(id, rect);
        var next = value;
        if (_adjusting == id && !i.Focused) _adjusting = 0;
        if (i.Activated && !i.ByPointer) _adjusting = _adjusting == id ? 0 : id;
        var grabbed = _adjusting == id;
        if (grabbed)
        {
            // A controller that doesn't repeat (the guitar) turns in larger steps.
            var move = Input.Device == NavDevice.Guitar ? Math.Max(keyStep, 1 / 24f) : keyStep;
            if (Input.Take(NavAction.Up)) next += move;
            if (Input.Take(NavAction.Right)) next += move;
            if (Input.Take(NavAction.Down)) next -= move;
            if (Input.Take(NavAction.Left)) next -= move;
            if (Input.Take(NavAction.Back)) _adjusting = 0;
        }
        if (!Disabled)
        {
            ref var state = ref State(id);
            if (i.Hovered && Input.PointerPressed)
            {
                state.Offset = value;
                state.Content = _pointer.Y;
            }
            if (i.Held) next = state.Offset + (state.Content - _pointer.Y) / 160f;
            if (i.Hovered && Input.Wheel != 0)
            {
                next += Input.Wheel * keyStep;
                Input.Wheel = 0;
            }
        }
        next = Math.Clamp(next, 0, 1);
        var changed = next != value;
        value = next;

        var small = Theme.SmallSize * 1.3f;
        var dim = Disabled ? Theme.TextDisabled : Theme.Text;
        TextIn(new RectF(rect.X, rect.Y + 2, rect.W, small), Visible(label), grabbed ? Theme.Accent : dim, TextStyle.Small, Align.Center);
        TextIn(new RectF(rect.X, rect.Bottom - small - 2, rect.W, small), text, Disabled ? Theme.TextDisabled : Theme.Text with { W = 0.8f }, TextStyle.Small, Align.Center);
        var d = Math.Max(12, Math.Min(rect.W - 22, rect.H - 2 * small - 14));
        var cx = rect.CenterX;
        var cy = rect.Y + 2 + small + 6 + d / 2;
        // The scale: dots from 7 to 5 o'clock, lit up to the value.
        const int dots = 21;
        var ring = d / 2 + 5;
        var lit = Disabled ? Theme.TextDisabled : grabbed ? Theme.Accent : arc;
        for (var k = 0; k < dots; k++)
        {
            var f = k / (float)(dots - 1);
            var a = (225 - 270 * f) * MathF.PI / 180;
            var on = f <= value + 1e-4f;
            Dot(cx + MathF.Cos(a) * ring, cy - MathF.Sin(a) * ring, on ? 3.2f : 2.4f, on ? lit : new Vector4(0, 0, 0, 0.35f));
        }
        // The cap with a pointer line (dots along the radius: the draw list has no lines).
        Dot(cx, cy, d, i.Hovered || (i.Focused && FocusVisible) ? new Vector4(0.92f, 0.92f, 0.94f, 1) : new Vector4(0.78f, 0.79f, 0.82f, 1));
        Dot(cx, cy, d - 4, new Vector4(0.09f, 0.09f, 0.1f, 1));
        var angle = (225 - 270 * value) * MathF.PI / 180;
        for (var r = 0.2f; r <= 0.76f; r += 0.08f)
            Dot(cx + MathF.Cos(angle) * d / 2 * r, cy - MathF.Sin(angle) * d / 2 * r, Math.Max(2.5f, d * 0.07f), Disabled ? Theme.TextDisabled : new Vector4(0.95f, 0.95f, 0.95f, 1));
        FocusMark(rect, i);
        return changed;
    }

    /// <summary>
    /// A stomp switch with its LED above it: Confirm or a click turns <paramref name="on"/> over. True when it changed.
    /// </summary>
    public bool Footswitch(RectF rect, ReadOnlySpan<char> label, ref bool on, Vector4 led)
    {
        var i = Interact(Id(label), rect);
        if (i.Activated) on = !on;
        var cx = rect.CenterX;
        const float ledSize = 10;
        var ledY = rect.Y + 4 + ledSize / 2;
        if (on && !Disabled) Dot(cx, ledY, ledSize * 2.2f, led with { W = 0.25f });
        Dot(cx, ledY, ledSize, on && !Disabled ? led : new Vector4(0.12f, 0.05f, 0.05f, 1));
        var d = Math.Max(16, Math.Min(rect.W - 8, rect.H - ledSize - 14));
        var cy = rect.Y + ledSize + 10 + d / 2;
        var metal = i.Held ? new Vector4(0.55f, 0.56f, 0.6f, 1) : i.Hovered || (i.Focused && FocusVisible) ? new Vector4(0.9f, 0.91f, 0.94f, 1) : new Vector4(0.74f, 0.75f, 0.79f, 1);
        Dot(cx, cy + 2, d, new Vector4(0, 0, 0, 0.35f)); // its shadow
        Dot(cx, cy, d, metal);
        Dot(cx, cy, d * 0.72f, Vector4.Lerp(metal, new Vector4(0, 0, 0, 1), 0.18f));
        Dot(cx, cy, d * 0.56f, metal);
        FocusMark(rect, i);
        return i.Activated;
    }

    /// <summary>
    /// A rotary selector: its name above, the chosen option in a window, a dot per position. Confirm or a click
    /// turns it to the next option (a click on its left half to the one before). True when it changed.
    /// </summary>
    public bool Selector(RectF rect, ReadOnlySpan<char> label, ref int index, IReadOnlyList<string> options)
    {
        var i = Interact(Id(label), rect);
        var count = options.Count;
        var changed = false;
        if (i.Activated && count > 1)
        {
            var step = i.ByPointer && _pointer.X < rect.CenterX ? -1 : 1;
            index = ((index + step) % count + count) % count;
            changed = true;
        }
        var small = Theme.SmallSize * 1.3f;
        TextIn(new RectF(rect.X, rect.Y + 2, rect.W, small), Visible(label), Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Small, Align.Center);
        var window = new RectF(rect.X + 6, rect.Y + small + 6, rect.W - 12, Math.Max(16, rect.H - small - 20));
        Draw.Rect(Px(window), i.Hovered || (i.Focused && FocusVisible) ? new Vector4(0.16f, 0.16f, 0.18f, 1) : new Vector4(0.08f, 0.08f, 0.09f, 1), 4 * Unit);
        if (index >= 0 && index < count)
            TextIn(window.Inset(4, 0), options[index], Disabled ? Theme.TextDisabled : new Vector4(1, 0.86f, 0.55f, 1), TextStyle.Small, Align.Center);
        if (count is > 1 and <= 12)
        {
            const float spacing = 8;
            var x0 = rect.CenterX - (count - 1) * spacing / 2;
            for (var k = 0; k < count; k++) Dot(x0 + k * spacing, rect.Bottom - 6, k == index ? 4 : 2.5f, k == index ? Theme.Text : new Vector4(0, 0, 0, 0.4f));
        }
        FocusMark(rect, i);
        return changed;
    }

    /// <summary>A filled circle of <paramref name="size"/> units across, centred on (x, y).</summary>
    public void Dot(float x, float y, float size, Vector4 color)
    {
        var r = Px(new RectF(x - size / 2, y - size / 2, size, size));
        Draw.Rect(r, color, Math.Min(r.W, r.H) / 2);
    }
}
