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
        ChordFigure => Math.Min(240, width * 0.5f),
        RhythmFigure => 130,
        _ => 0,
    };

    /// <param name="sounding">The dot being played now (−1: none), drawn brighter.</param>
    public static void Draw(Gui ui, RectF area, Figure figure, LessonContext context, StringPalette palette, bool lowStringOnTop, int sounding = -1)
    {
        switch (figure)
        {
            case NeckFigure neck: DrawNeck(ui, area, neck, context, palette, lowStringOnTop, sounding); break;
            case TabFigure tab: DrawTab(ui, area, tab, context, palette, sounding); break;
            case ChordFigure chords: DrawChords(ui, area, chords, context, sounding); break;
            case RhythmFigure rhythm: DrawRhythm(ui, area, rhythm, sounding); break;
        }
    }

    /// <summary>The marks a figure has, in the order its sound plays them (dots, columns, chords, struck notes).</summary>
    public static int Marks(Figure figure) => figure switch
    {
        NeckFigure n => n.Dots.Count,
        TabFigure t => t.Columns.Count,
        ChordFigure c => c.Chords.Count,
        RhythmFigure r => r.Notes.Count(x => !x.Rest),
        _ => 0,
    };

    private static void DrawChords(Gui ui, RectF area, ChordFigure figure, LessonContext context, int sounding)
    {
        var count = Math.Max(1, figure.Chords.Count);
        var w = Math.Min(area.W / count, area.H * 0.9f);
        var x = area.X + (area.W - w * count) / 2;
        for (var i = 0; i < figure.Chords.Count; i++)
        {
            var (name, shape) = figure.Chords[i];
            var cell = new RectF(x + i * w, area.Y, w, area.H);
            if (i == sounding) ui.Draw.Rect(ui.Px(cell.Inset(4)), ui.Theme.Control, ui.Theme.Radius * ui.Unit);
            ui.ChordDiagram(cell.Inset(8), name, shape.Frets, shape.Fingers, context.LeftHanded);
        }
    }

    private static readonly string[][] Counts =
    [
        ["1", "2", "3", "4", "5", "6", "7"],
        ["&"],
        ["trip", "let"],
        ["e", "&", "a"],
    ];

    private static void DrawRhythm(Gui ui, RectF area, RhythmFigure figure, int sounding)
    {
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(area), theme.Inset, theme.Radius * ui.Unit);
        var beats = figure.BeatsPerBar * figure.Bars;
        var inner = area.Inset(16, 14);
        var lane = new RectF(inner.X, inner.Y + 24, inner.W, 36);
        var perBeat = inner.W / beats;
        var sub = Math.Max(1, figure.Subdivision);
        // The grid: bar lines strong, beats lighter, subdivisions faint, with the counting under it.
        for (var b = 0; b <= beats; b++)
        {
            var x = inner.X + b * perBeat;
            var bar = b % figure.BeatsPerBar == 0;
            ui.Draw.Rect(ui.Px(new RectF(x - (bar ? 1 : 0.5f), lane.Y - 6, bar ? 2 : 1, lane.H + 12)), bar ? theme.TextDim : theme.Control);
            if (b == beats) break;
            var counts = Counts[sub == 2 ? 1 : sub == 3 ? 2 : sub == 4 ? 3 : 1];
            for (var k = 0; k < sub; k++)
            {
                var sx = x + k * perBeat / sub;
                var word = k == 0 ? Counts[0][b % figure.BeatsPerBar] : counts[Math.Min(k - 1, counts.Length - 1)];
                ui.TextIn(new RectF(sx - 20, lane.Bottom + 10, 40, 20), word, k == 0 ? theme.Text : theme.TextDim, TextStyle.Small, Align.Center);
                if (k > 0) ui.Draw.Rect(ui.Px(new RectF(sx, lane.Y + lane.H * 0.3f, 1, lane.H * 0.4f)), theme.Control);
            }
        }
        var struck = 0;
        foreach (var note in figure.Notes)
        {
            var x = inner.X + (float)note.Beat * perBeat;
            var w = Math.Max(6, (float)note.Length * perBeat - 4);
            var box = new RectF(x + 2, lane.Y + 4, w, lane.H - 8);
            if (note.Rest)
            {
                ui.Draw.Border(ui.Px(box), theme.TextDisabled, Math.Max(1, ui.Unit), 6 * ui.Unit);
                continue;
            }
            ui.Draw.Rect(ui.Px(box), struck == sounding ? theme.Text : theme.Accent, 6 * ui.Unit);
            if (note.Stroke != Songs.Stroke.Unknown)
                ui.TextIn(new RectF(x - 8, inner.Y, 24, 22), note.Stroke == Songs.Stroke.Down ? "↓" : "↑", theme.Text, TextStyle.Body, Align.Center);
            struck++;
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
                DotKind.Answer => theme.Text,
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
