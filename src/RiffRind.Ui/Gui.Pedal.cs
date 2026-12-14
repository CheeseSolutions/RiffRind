using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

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
    /// <paramref name="keyStep"/> until Confirm or Back lets go; the pointer drags it up and down, the wheel turns it,
    /// both a quarter as far with Shift held. A double-click sets it back to <paramref name="rest"/> (where it stands
    /// as it comes; none given: nothing). <paramref name="arc"/> colours the lit part of the scale. True when it changed.
    /// </summary>
    /// <summary>A knob's scale: where it starts (degrees, counter-clockwise from 3 o'clock: 7 o'clock), how far it turns, and its stroke (units).</summary>
    private const float KnobFrom = 225, KnobSweep = 270, KnobScaleGap = 5, KnobScaleWidth = 3;
    /// <summary>How far the pointer travels (units) to turn a knob from one end to the other.</summary>
    private const float KnobTravel = 160;

    public bool Knob(RectF rect, ReadOnlySpan<char> label, ref float value, float keyStep, ReadOnlySpan<char> text, Vector4 arc, float rest = float.NaN)
    {
        var id = Id(label);
        var i = Interact(id, rect);
        var next = value;
        var grabbed = Grabbed(id, i);
        if (grabbed)
        {
            var move = KeyStep(keyStep, 1);
            if (Input.Take(NavAction.Up)) next += move;
            if (Input.Take(NavAction.Right)) next += move;
            if (Input.Take(NavAction.Down)) next -= move;
            if (Input.Take(NavAction.Left)) next -= move;
            if (Input.Take(NavAction.Back)) _adjusting = 0;
        }
        if (!Disabled)
        {
            ref var state = ref State(id);
            var share = Input.Fine ? NavInput.FineShare : 1;
            if (i.Hovered && Input.PointerPressed)
            {
                // (Offset: the value the drag has reached, kept apart from what the caller rounds it to.)
                state.Offset = value;
                state.Content = _pointer.Y;
                if (Input.PressCount == 2 && !float.IsNaN(rest)) state.Offset = next = rest;
            }
            else if (i.Held)
            {
                state.Offset = Math.Clamp(state.Offset + (state.Content - _pointer.Y) / KnobTravel * share, 0, 1);
                state.Content = _pointer.Y;
                next = state.Offset;
            }
            if (i.Hovered && Input.Wheel != 0)
            {
                next += Input.Wheel * keyStep * share;
                Input.Wheel = 0;
            }
        }
        next = Math.Clamp(next, 0, 1);
        var changed = next != value;
        value = next;

        var small = Theme.SmallSize * 1.3f;
        // (Lettering on the enclosure: the gear's own, the same in every variant.)
        var dim = Disabled ? Theme.TextDisabled : Theme.GearText;
        TextIn(new RectF(rect.X, rect.Y + 2, rect.W, small), Visible(label), grabbed ? Theme.Accent : dim, TextStyle.Small, Align.Center);
        TextIn(new RectF(rect.X, rect.Bottom - small - 2, rect.W, small), text, Disabled ? Theme.TextDisabled : Theme.GearText with { W = 0.8f }, TextStyle.Small, Align.Center);
        var d = Math.Max(12, Math.Min(rect.W - 22, rect.H - 2 * small - 14));
        var cx = rect.CenterX;
        var cy = rect.Y + 2 + small + 6 + d / 2;
        // The scale: an arc from 7 to 5 o'clock, lit up to the value.
        var lit = Disabled ? Theme.TextDisabled : grabbed ? Theme.Accent : arc;
        float pcx = cx * Unit, pcy = cy * Unit;
        var ring = (d / 2 + KnobScaleGap) * Unit;
        var stroke = MathF.Max(2, MathF.Round(KnobScaleWidth * Unit));
        var degrees = KnobFrom - KnobSweep * value;
        Draw.Arc(pcx, pcy, ring, KnobFrom - KnobSweep, KnobFrom, Theme.GearShade, stroke);
        if (value > 0.004f) Draw.Arc(pcx, pcy, ring, degrees, KnobFrom, lit, stroke);
        // The cap: its shadow on the enclosure, a rim, a face lit from above, and the pointer.
        var cap = Px(new RectF(cx - d / 2, cy - d / 2, d, d));
        Draw.Shadow(cap, Theme.Shadow, cap.W / 2, 6 * Unit, 0, 3 * Unit);
        var rim = i.Hovered || (i.Focused && FocusVisible) ? Theme.KnobRimLit : Theme.KnobRim;
        Draw.Gradient(cap, Theme.Lighter(rim, 0.2f), Theme.Darker(rim, 0.25f), cap.W / 2);
        var face = Px(new RectF(cx - d / 2 + 2.5f, cy - d / 2 + 2.5f, d - 5, d - 5));
        Draw.Gradient(face, Theme.Lighter(Theme.KnobFace, 0.14f), Theme.KnobFace, face.W / 2);
        var angle = degrees * MathF.PI / 180;
        float ux = MathF.Cos(angle), uy = -MathF.Sin(angle), reach = d / 2 * Unit;
        Draw.Line(pcx + ux * reach * 0.3f, pcy + uy * reach * 0.3f, pcx + ux * reach * 0.8f, pcy + uy * reach * 0.8f,
            Disabled ? Theme.TextDisabled : Theme.KnobMark, MathF.Max(2, MathF.Round(d * 0.08f * Unit)));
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
        Dot(cx, ledY, ledSize, on && !Disabled ? led : Theme.LedOff);
        var d = Math.Max(16, Math.Min(rect.W - 8, rect.H - ledSize - 14));
        var cy = rect.Y + ledSize + 10 + d / 2;
        var metal = i.Held ? Theme.MetalHeld : i.Hovered || (i.Focused && FocusVisible) ? Theme.MetalLit : Theme.Metal;
        // The nut on the enclosure, then the button, lit from above (pressed: lower, darker).
        var nut = Px(new RectF(cx - d / 2, cy - d / 2, d, d));
        Draw.Shadow(nut, Theme.Shadow, nut.W / 2, 8 * Unit, 0, 3 * Unit);
        Draw.Gradient(nut, Theme.Lighter(metal, 0.25f), Theme.Darker(metal, 0.3f), nut.W / 2);
        Dot(cx, cy, d * 0.74f, Theme.Darker(metal, 0.45f));
        var button = Px(new RectF(cx - d * 0.31f, cy - d * 0.31f + (i.Held ? 1 : 0), d * 0.62f, d * 0.62f));
        Draw.Gradient(button, Theme.Lighter(metal, i.Held ? 0.05f : 0.3f), Theme.Darker(metal, 0.15f), button.W / 2);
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
            index = Around(index, StepOf(i, rect), count);
            changed = true;
        }
        var small = Theme.SmallSize * 1.3f;
        TextIn(new RectF(rect.X, rect.Y + 2, rect.W, small), Visible(label), Disabled ? Theme.TextDisabled : Theme.GearText, TextStyle.Small, Align.Center);
        var window = new RectF(rect.X + 6, rect.Y + small + 6, rect.W - 12, Math.Max(16, rect.H - small - 20));
        Draw.Rect(Px(window), i.Hovered || (i.Focused && FocusVisible) ? Theme.ReadoutLit : Theme.Readout, 4 * Unit);
        if (index >= 0 && index < count)
            TextIn(window.Inset(4, 0), options[index], Disabled ? Theme.TextDisabled : Theme.ReadoutText, TextStyle.Small, Align.Center);
        if (count is > 1 and <= 12)
        {
            const float spacing = 8;
            var x0 = rect.CenterX - (count - 1) * spacing / 2;
            for (var k = 0; k < count; k++) Dot(x0 + k * spacing, rect.Bottom - 6, k == index ? 4 : 2.5f, k == index ? Theme.GearText : Theme.GearShade);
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
