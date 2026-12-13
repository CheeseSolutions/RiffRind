using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

/// <summary>The window the UI draws the frame of: a borderless one, its buttons in the app's header (CheeseHub theming.md).</summary>
public interface IWindowFrame
{
    /// <summary>The frame is the app's to draw now: a borderless window that isn't fullscreen.</summary>
    bool Drawn { get; }
    bool Maximized { get; }
    /// <summary>Where dragging moves the window; written by <see cref="Gui"/> every frame.</summary>
    FrameRegions Regions { get; }
    void Minimize();
    void ToggleMaximize();
    void Close();
}

/// <summary>
/// The window's own frame: minimize, maximize and close at the right end of the header band, the band's empty parts
/// a handle to move the window by (double-click: maximize), a thin strip at the top for screens without a header
/// (its buttons show when the pointer comes near), and an outline round a window that isn't maximized.
/// </summary>
public sealed partial class Gui
{
    /// <summary>The window, when the app draws its frame; null for a native one (tests, tools).</summary>
    public IWindowFrame? Frame { get; set; }

    /// <summary>A window button's width, in units (as high as the band it is in).</summary>
    private const float CaptionWidth = 46;
    /// <summary>Screens without a header: the strip at the top that moves the window, and how near the pointer comes before the buttons show.</summary>
    private const float StripHeight = 10, StripReveal = 44;
    private const int MaxFrameHoles = FrameRegions.MaxHoles - 4;

    private readonly RectF[] _frameHoles = new RectF[MaxFrameHoles];
    private int _frameHoleCount;
    private float _pointerScale = 1;
    /// <summary>The band the window's buttons were put in this frame (a header's).</summary>
    private RectF _captionBand;

    private bool FrameDrawn => Frame is { Drawn: true };

    /// <summary>Units this frame to window units (what the window's hit test is asked in).</summary>
    private RectF ToWindow(RectF r)
    {
        var k = Unit / _pointerScale;
        return new RectF(r.X * k, r.Y * k, r.W * k, r.H * k);
    }

    /// <summary>Remembers a widget near the top: a press on it is the widget's, not a drag of the window.</summary>
    private void FrameHole(RectF rect)
    {
        if (!FrameDrawn || rect.Y > Theme.BannerHeight + Theme.HeaderHeight) return;
        if (_clipDepth > 0)
        {
            var clip = _clips[_clipDepth - 1];
            var x = Math.Max(rect.X, clip.X);
            var y = Math.Max(rect.Y, clip.Y);
            var right = Math.Min(rect.Right, clip.Right);
            var bottom = Math.Min(rect.Bottom, clip.Bottom);
            if (right <= x || bottom <= y) return;
            rect = new RectF(x, y, right - x, bottom - y);
        }
        if (_frameHoleCount < MaxFrameHoles) _frameHoles[_frameHoleCount++] = rect;
    }

    /// <summary>
    /// The window's buttons at the right end of a header's <paramref name="band"/>; returns the room left of them
    /// (all of the band without a frame to draw).
    /// </summary>
    /// <param name="onPanel">The band is the amp's panel (the banner): the buttons take its lettering's colour.</param>
    private float CaptionButtons(RectF band, bool onPanel = false)
    {
        if (!FrameDrawn) return band.W;
        _captionBand = band;
        DrawCaptionButtons(band, onPanel);
        return band.W - 3 * CaptionWidth;
    }

    private void DrawCaptionButtons(RectF band, bool onPanel = false)
    {
        var frame = Frame!;
        var x = band.Right - 3 * CaptionWidth;
        for (var k = 0; k < 3; k++)
        {
            var button = new RectF(x + k * CaptionWidth, band.Y, CaptionWidth, band.H);
            var hovered = Input.PointerInside && button.Contains(_pointer.X, _pointer.Y) && !OverPopup;
            var close = k == 2;
            if (hovered) Draw.Rect(Px(button), close ? Theme.Bad : onPanel ? Theme.PanelText with { W = 0.12f } : Theme.ControlHover);
            var size = 16f;
            var ink = hovered && close ? Theme.OnAccent : onPanel ? Theme.PanelText : Theme.Text;
            var icon = k == 0 ? Ui.Icon.Minus : k == 2 ? Ui.Icon.X : frame.Maximized ? Ui.Icon.Copy : Ui.Icon.Square;
            Icon(icon, new RectF(button.CenterX - size / 2, button.CenterY - size / 2, size, size), ink);
            if (hovered && Input.PointerPressed)
            {
                if (k == 0) frame.Minimize();
                else if (k == 1) frame.ToggleMaximize();
                else frame.Close();
            }
        }
    }

    /// <summary>Last in a frame: the strip and the outline, and what the window's hit test is to know.</summary>
    private void EndFrame()
    {
        if (Frame is not { } frame) return;
        var regions = frame.Regions;
        regions.Clear();
        if (!frame.Drawn) return;
        RectF band;
        if (_headerHeight > 0)
        {
            band = new RectF(0, 0, Width, _headerHeight);
        }
        else
        {
            // No header: a thin handle at the top, and the buttons over the screen while the pointer is near it.
            band = new RectF(0, 0, Width, StripHeight);
            if (Input.PointerInside && _pointer.Y < StripReveal && !OverPopup)
            {
                var strip = new RectF(Width - 3 * CaptionWidth, 0, 3 * CaptionWidth, StripReveal * 0.8f);
                Draw.Rect(Px(strip), Theme.Surface with { W = 0.92f }, Corners.Bottom(Theme.Radius * Unit));
                DrawCaptionButtons(strip);
                _captionBand = strip;
            }
        }
        regions.SetDrag(ToWindow(band));
        for (var i = 0; i < _frameHoleCount; i++) regions.AddHole(ToWindow(_frameHoles[i]));
        if (_captionBand.W > 0) regions.AddHole(ToWindow(_captionBand with { X = _captionBand.Right - 3 * CaptionWidth, W = 3 * CaptionWidth }));

        // A double-click on the handle maximizes (or restores) the window, where the system leaves it to the app.
        if (Input.PointerPressed && Input.PressCount == 2 && regions.Drags(_pointer.X * Unit / _pointerScale, _pointer.Y * Unit / _pointerScale)) frame.ToggleMaximize();

        if (!frame.Maximized) Draw.Border(Px(Screen), Theme.Border, Line);
    }
}
