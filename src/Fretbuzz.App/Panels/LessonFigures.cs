using System.Numerics;
using Fretbuzz.Learn;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Panels;

/// <summary>
/// Draws a lesson's figures (<see cref="Figure"/>): the neck with dots, a line of tab. In the player's string
/// colours, mirrored for a left-handed player, the low string where their highway has it.
/// </summary>
internal static class LessonFigures
{
    /// <summary>The figure's height for <paramref name="width"/> units of width.</summary>
    public static float Height(Figure figure, LessonContext context, float width) => figure switch
    {
        NeckFigure => Math.Min(Gui.FretboardHeight(context.Strings), width * 0.42f),
        TabFigure => 26 * context.Strings + 20,
        _ => 0,
    };

    /// <param name="sounding">The dot being played now (−1: none), drawn brighter.</param>
    public static void Draw(Gui ui, RectF area, Figure figure, LessonContext context, StringPalette palette, bool lowStringOnTop, int sounding = -1)
    {
        switch (figure)
        {
            case NeckFigure neck: DrawNeck(ui, area, neck, context, palette, lowStringOnTop, sounding); break;
            case TabFigure tab: DrawTab(ui, area, tab, context, palette, sounding); break;
        }
    }

    private static void DrawNeck(Gui ui, RectF area, NeckFigure figure, LessonContext context, StringPalette palette, bool lowStringOnTop, int sounding)
    {
        var theme = ui.Theme;
        var strings = context.Strings;
        var layout = ui.Fretboard(area, strings, Math.Max(3, figure.Frets), context.LeftHanded, lowStringOnTop);
        for (var s = 0; s < strings; s++)
        {
            var lit = figure.Lit is null || figure.Lit.Contains(s);
            var color = palette.Color(s, strings);
            ui.FretboardString(layout, s, lit ? color : color with { W = 0.45f }, lit ? 0.6f : 0);
            if (figure.StringNames) ui.FretboardPeg(layout, s, context.StringName(s), color, lit);
        }
        for (var i = 0; i < figure.Dots.Count; i++)
        {
            var dot = figure.Dots[i];
            if (dot.String < 0 || dot.String >= strings) continue;
            var color = dot.Kind switch
            {
                DotKind.Root => theme.Warn,
                DotKind.Dim => Vector4.Lerp(palette.Color(dot.String, strings), theme.Background, 0.55f),
                _ => palette.Color(dot.String, strings),
            };
            if (i == sounding) color = Vector4.Lerp(color, theme.Text, 0.6f);
            ui.FretboardDot(layout, dot.String, dot.Fret, color, dot.Label);
        }
    }

    private static void DrawTab(Gui ui, RectF area, TabFigure figure, LessonContext context, StringPalette palette, int sounding)
    {
        var theme = ui.Theme;
        var strings = context.Strings;
        var gap = 26f;
        var top = area.Y + 10;
        var names = 34f;
        var x0 = area.X + names;
        var width = area.W - names - 8;
        ui.Draw.Rect(ui.Px(area), theme.Inset, theme.Radius * ui.Unit);
        // The highest string is the top line, as tab is written.
        float LineY(int s) => top + gap * (strings - 1 - s) + gap / 2;
        for (var s = 0; s < strings; s++)
        {
            var y = LineY(s);
            ui.TextIn(new RectF(area.X + 6, y - gap / 2, names - 10, gap), context.StringName(s), palette.Color(s, strings), TextStyle.Small, Align.Center);
            ui.Draw.Rect(ui.Px(new RectF(x0, y - 0.75f, width, 1.5f)), palette.Color(s, strings) with { W = 0.55f });
        }
        var count = Math.Max(1, figure.Columns.Count);
        var step = width / (count + 1);
        Span<char> text = stackalloc char[4];
        for (var i = 0; i < figure.Columns.Count; i++)
        {
            var (s, fret) = figure.Columns[i];
            if (s < 0 || s >= strings) continue;
            var x = x0 + step * (i + 1);
            var cell = new RectF(x - 13, LineY(s) - 11, 26, 22);
            ui.Draw.Rect(ui.Px(cell), i == sounding ? palette.Color(s, strings) : theme.Inset, 4 * ui.Unit);
            fret.TryFormat(text, out var n);
            ui.TextIn(cell, text[..n], i == sounding ? theme.Background : theme.Text, TextStyle.Body, Align.Center);
        }
    }
}
