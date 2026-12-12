using System.Numerics;
using RiffRind.Music.Keyboard;
using RiffRind.Render;
using RiffRind.Ui;
using RiffRind.Ui.Keyboard;

namespace RiffRind.App.Panels.Keyboard;

/// <summary>
/// A keyboard drawn flat in a screen: its keys (<see cref="KeyLayout"/>), some lit, some with a word on them. The
/// gear screen's picture of the computer's key rows and the setup's "press a key" use it.
/// </summary>
internal static class KeysFigure
{
    /// <summary>The height a keyboard wants for its width (a white key about 1 : 4.5).</summary>
    public static float HeightFor(float width, in KeyLayout layout) => Math.Clamp(width / (float)layout.Width * 4.5f, 60, 150);

    /// <summary>How long a black key is, of a white one.</summary>
    private const float BlackLength = 0.62f;

    /// <param name="lit">The colour of a key that is lit (null: not lit); for the keys of <paramref name="layout"/>.</param>
    /// <param name="label">A short word on a key (null or empty: none).</param>
    public static void Draw(Gui ui, RectF area, in KeyLayout layout, Func<int, Vector4?> lit, Func<int, string?>? label = null)
    {
        var palette = KeyboardPalette.Standard;
        var white = area.W / (float)layout.Width;
        var gap = Math.Max(1, MathF.Round(ui.Unit));
        ui.Draw.Rect(ui.Px(area), palette.Gap, 3 * ui.Unit);
        for (var pass = 0; pass < 2; pass++)
        {
            for (var pitch = layout.Lowest; pitch <= layout.Highest; pitch++)
            {
                var black = KeyLayout.IsBlack(pitch);
                if (black != (pass == 1)) continue;
                var key = new RectF(area.X + (float)layout.Left(pitch) * white, area.Y, (float)KeyLayout.WidthOf(pitch) * white, black ? area.H * BlackLength : area.H);
                var px = ui.Px(key);
                px = new RectF(px.X + gap / 2, px.Y, px.W - gap, px.H - (black ? 0 : gap));
                var color = lit(pitch) ?? (black ? palette.Black : palette.White);
                ui.Draw.Rect(px, color, 2 * ui.Unit);
                if (label?.Invoke(pitch) is not { Length: > 0 } word) continue;
                var ink = black && lit(pitch) is null ? palette.White : palette.Black;
                var size = ui.Theme.SmallSize;
                ui.TextIn(new RectF(key.X, key.Bottom - size * 1.5f - (black ? 2 : 4), key.W, size * 1.5f), word, ink, TextStyle.Small, Align.Center);
            }
        }
    }
}
