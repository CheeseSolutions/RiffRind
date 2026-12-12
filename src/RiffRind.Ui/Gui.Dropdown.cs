using RiffRind.Render;

namespace RiffRind.Ui;

public sealed partial class Gui
{
    // The open dropdown's list, drawn over everything at the end of the frame.
    private uint _popup;
    private IReadOnlyList<string>? _popupOptions;
    private RectF _popupRect;
    private int _popupHighlight, _popupFirst, _popupVisible, _popupPicked = -1;
    private long _popupFrame;


    /// <summary>
    /// One of many, shown as the chosen one: Confirm (or a click) opens the list under it, where Up and Down move,
    /// Confirm or a click picks and Back closes. Left and Right step through the options without opening it, as a
    /// <see cref="Choice"/> does. True when it changed.
    /// </summary>
    public bool Dropdown(ReadOnlySpan<char> label, ref int index, IReadOnlyList<string> options) => DropdownIn(Reserve(), label, ref index, options);

    private bool DropdownIn(RectF rect, ReadOnlySpan<char> label, ref int index, IReadOnlyList<string> options)
    {
        var id = Id(label);
        var i = Interact(id, rect);
        var area = SettingRow(rect, label, i);
        var count = options.Count;
        var before = index;
        var open = _popup == id;
        if (open)
        {
            _popupFrame = _frame;
            _popupOptions = options;
            if (_popupPicked >= 0)
            {
                index = Math.Clamp(_popupPicked, 0, count - 1);
                ClosePopup();
            }
            else if (!i.Focused && !i.ByPointer)
            {
                ClosePopup();
            }
            else
            {
                if (Input.Take(NavAction.Up)) _popupHighlight = Math.Max(0, _popupHighlight - 1);
                if (Input.Take(NavAction.Down)) _popupHighlight = Math.Min(count - 1, _popupHighlight + 1);
                Input.Take(NavAction.Left);
                Input.Take(NavAction.Right);
                if (Input.Take(NavAction.Back))
                {
                    ClosePopup();
                }
                else if (i.Activated)
                {
                    if (!i.ByPointer) index = Math.Clamp(_popupHighlight, 0, count - 1);
                    ClosePopup();
                }
            }
        }
        else
        {
            var step = 0;
            if (i.Focused && !Current.Tools) // (beside tools, Left and Right lead to them)
            {
                if (Input.Take(NavAction.Left)) step--;
                if (Input.Take(NavAction.Right)) step++;
            }
            if (step != 0 && count > 1) index = Around(index, step, count);
            if (i.Activated && count > 0) OpenPopup(id, area, rect, index, options);
        }

        var color = Disabled ? Theme.TextDisabled : Theme.Text;
        const float arrow = 24;
        if (index >= 0 && index < count) TextIn(new RectF(area.X, area.Y, area.W - arrow, area.H), options[index], color);
        TextIn(new RectF(area.Right - arrow, area.Y, arrow, area.H), _popup == id ? "▴" : "▾", Disabled ? Theme.TextDisabled : Theme.TextDim, TextStyle.Body, Align.Center);
        return index != before;
    }

    private void OpenPopup(uint id, RectF area, RectF row, int index, IReadOnlyList<string> options)
    {
        _popup = id;
        _popupOptions = options;
        _popupFrame = _frame;
        _popupPicked = -1;
        _popupHighlight = Math.Max(0, index);
        // Under the row while it fits, else above it; as many rows as the screen has room for.
        var rowHeight = Theme.RowHeight - 6;
        var below = Content.Bottom - row.Bottom - Theme.Gap;
        var above = row.Y - Theme.Gap;
        var room = Math.Max(below, above);
        _popupVisible = Math.Max(1, Math.Min(options.Count, (int)((room - 8) / rowHeight)));
        var height = _popupVisible * rowHeight + 8;
        var y = below >= height || below >= above ? row.Bottom + 2 : row.Y - 2 - height;
        _popupRect = new RectF(area.X - Theme.Padding / 2, y, area.W + Theme.Padding, height);
        _popupFirst = Math.Clamp(_popupHighlight - _popupVisible / 2, 0, Math.Max(0, options.Count - _popupVisible));
    }

    private void ClosePopup()
    {
        _popup = 0;
        _popupOptions = null;
        _popupPicked = -1;
    }

    /// <summary>Whether the pointer is over the open dropdown's list: the widgets under it don't see it.</summary>
    private bool OverPopup => _popup != 0 && _popupRect.Contains(_pointer.X, _pointer.Y);

    /// <summary>End of frame: the open list over everything, and what the pointer did on it.</summary>
    private void DrawPopup()
    {
        if (_popup == 0) return;
        if (_popupFrame != _frame || _popupOptions is not { } options) { ClosePopup(); return; } // its dropdown is gone
        if (_popupPicked >= 0) return; // picked: the dropdown takes it next frame
        var count = options.Count;
        _popupHighlight = Math.Clamp(_popupHighlight, 0, Math.Max(0, count - 1));
        if (_popupHighlight < _popupFirst) _popupFirst = _popupHighlight;
        if (_popupHighlight >= _popupFirst + _popupVisible) _popupFirst = _popupHighlight - _popupVisible + 1;
        var rowHeight = Theme.RowHeight - 6;
        var inside = Input.PointerInside && _popupRect.Contains(_pointer.X, _pointer.Y);
        if (inside && Input.Wheel != 0)
        {
            _popupFirst = Math.Clamp(_popupFirst - (int)MathF.Round(Input.Wheel * WheelRows), 0, Math.Max(0, count - _popupVisible));
            Input.Wheel = 0;
        }

        Draw.Rect(Px(_popupRect.Inset(-1, -1)), Theme.Inset, (Theme.Radius + 1) * Unit);
        Draw.Rect(Px(_popupRect), Theme.Surface, Theme.Radius * Unit);
        for (var k = 0; k < _popupVisible && _popupFirst + k < count; k++)
        {
            var index = _popupFirst + k;
            var row = new RectF(_popupRect.X + 4, _popupRect.Y + 4 + k * rowHeight, _popupRect.W - 8, rowHeight);
            var hovered = inside && row.Contains(_pointer.X, _pointer.Y);
            if (hovered && Input.Device == NavDevice.Pointer) _popupHighlight = index;
            if (hovered && Input.PointerReleased) _popupPicked = index;
            if (index == _popupHighlight) Draw.Rect(Px(row), Theme.ControlHover, Theme.Radius * Unit);
            TextIn(row.Inset(Theme.Padding / 2, 0), options[index], Theme.Text);
        }
        if (count > _popupVisible)
        {
            // Where the visible rows are in the list.
            var track = new RectF(_popupRect.Right - 6, _popupRect.Y + 4, 3, _popupRect.H - 8);
            var thumb = track with { Y = track.Y + track.H * _popupFirst / count, H = Math.Max(8, track.H * _popupVisible / count) };
            Draw.Rect(Px(thumb), Theme.TextDim, 1.5f * Unit);
        }
        // A press anywhere else closes it (the dropdown's own row toggles it by itself).
        if (Input.PointerPressed && !inside && _active != _popup) ClosePopup();
    }
}
