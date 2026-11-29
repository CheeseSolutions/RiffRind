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
        KeyFigure => Math.Min(360, width * 0.62f),
        ScaleFigure => 120,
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
            case KeyFigure key: DrawKey(ui, area, key, sounding); break;
            case ScaleFigure scale: DrawScale(ui, area, scale, sounding); break;
        }
    }

    /// <summary>
    /// Which mark of a figure sounds at <paramref name="now"/> seconds into its sound (−1: none): from its mark times,
    /// or one mark per attack (a chord's notes are one) when it has as many attacks as marks.
    /// </summary>
    public static int Sounding(Figure figure, double now)
    {
        if (figure.Sound is not { } sound) return -1;
        if (figure.MarkTimes is { Count: > 0 } times)
        {
            var last = times.Count > 1 ? times[^1] - times[^2] : 1;
            for (var i = times.Count - 1; i >= 0; i--)
                if (now >= times[i]) return i == times.Count - 1 && now > times[i] + last ? -1 : i;
            return -1;
        }
        var notes = sound.Tracks[0].Notes;
        var attacks = 0;
        for (var i = 0; i < notes.Count; i++) if (i == 0 || notes[i].Time > notes[i - 1].Time + 1e-6) attacks++;
        // Attacks past the marks (an interval's two notes played together at the end) light none.
        var marks = Marks(figure);
        if (attacks < marks) return -1;
        var index = -1;
        for (var i = 0; i < notes.Count && notes[i].Time <= now; i++)
            if (i == 0 || notes[i].Time > notes[i - 1].Time + 1e-6) index++;
        return index < marks ? index : -1;
    }

    /// <summary>The marks a figure has, in the order its sound plays them (dots, columns, chords, struck notes).</summary>
    public static int Marks(Figure figure) => figure switch
    {
        NeckFigure n => n.Dots.Count,
        TabFigure t => t.Columns.Count,
        ChordFigure c => c.Chords.Count,
        RhythmFigure r => r.Notes.Count(x => !x.Rest),
        KeyFigure k => k.Played?.Count ?? 0,
        ScaleFigure s => s.Notes.Count,
        _ => 0,
    };

    /// <summary>
    /// The circle of fifths: the twelve major keys outside, their relative minors inside, C at the top. The key's own
    /// chords (its I, IV, V and their relative minors ii, iii, vi) are lit and carry their numerals; vii° is named
    /// beside the wheel. The chord sounding now is brightest.
    /// </summary>
    private static void DrawKey(Gui ui, RectF area, KeyFigure figure, int sounding)
    {
        var theme = ui.Theme;
        var key = figure.Key;
        var major = key.Minor ? key.Relative : key;
        var size = Math.Min(area.W * 0.62f, area.H);
        var center = new Vector2(area.X + size / 2, area.Y + area.H / 2);
        var disc = Math.Min(46, size * 0.15f);
        var outer = size / 2 - disc / 2 - 2;
        var inner = outer - disc * 1.12f;
        var fifths = Music.Harmony.Fifths;
        var own = Music.Harmony.ChordsOf(key);
        Music.ChordSymbol? now = sounding >= 0 && figure.Played is { } played && sounding < played.Count ? played[sounding] : null;
        for (var i = 0; i < 12; i++)
        {
            var angle = MathF.PI * 2 * i / 12 - MathF.PI / 2;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var pc = fifths[i];
            for (var ring = 0; ring < 2; ring++)
            {
                var minor = ring == 1;
                var root = minor ? (pc + 9) % 12 : pc;
                var chord = new Music.ChordSymbol(root, minor ? Music.ChordQuality.All[1] : Music.ChordQuality.Major);
                var inKey = Array.IndexOf(own, chord) >= 0;
                var p = center + dir * (minor ? inner : outer);
                var r = minor ? disc * 0.86f : disc;
                var cell = new RectF(p.X - r / 2, p.Y - r / 2, r, r);
                var tonic = chord.Root == key.Tonic && minor == key.Minor;
                var lit = now is { } n && n.Root == chord.Root && n.Quality.IsMinor == minor;
                var fill = lit ? theme.Text : tonic ? theme.Warn : inKey ? theme.Accent : theme.Inset;
                ui.Draw.Rect(ui.Px(cell), fill, r / 2 * ui.Unit);
                var flats = new Music.MusicalKey(root, minor).PrefersFlats || (!minor && root == 6 && major.PrefersFlats);
                var name = Music.Notes.PitchClass(root, flats, signs: true) + (minor ? "m" : "");
                var ink = inKey || lit ? theme.Background : theme.TextDim;
                if (!inKey) ui.TextIn(cell, name, ink, TextStyle.Small, Align.Center);
                else
                {
                    // The key's own chords carry their numeral under the name.
                    ui.TextIn(cell with { H = r * 0.58f }, name, ink, TextStyle.Small, Align.Center);
                    ui.TextIn(cell with { Y = cell.Y + r * 0.46f, H = r * 0.44f }, key.Numeral(chord), ink, TextStyle.Small, Align.Center);
                }
            }
        }
        // Beside the wheel: the key, its chords in order with their numerals.
        var x = area.X + size + 12;
        var w = area.Right - x;
        if (w < 120) return;
        var y = area.Y + 8;
        ui.TextIn(new RectF(x, y, w, 26), key.Name(), theme.Warn, TextStyle.Heading);
        y += 34;
        var flatsKey = key.PrefersFlats;
        foreach (var chord in own)
        {
            var lit = now is { } n && n.Root == chord.Root && n.Quality.IsMinor == chord.Quality.IsMinor;
            ui.TextIn(new RectF(x, y, 56, 22), key.Numeral(chord), lit ? theme.Text : theme.TextDim, TextStyle.Body);
            ui.TextIn(new RectF(x + 60, y, w - 60, 22), Music.Harmony.Spell(key, chord.Root) + chord.Quality.Suffix, lit ? theme.Text : theme.Accent, TextStyle.Body);
            y += 24;
        }
    }

    /// <summary>A scale as a row of notes to the octave, degrees under them and the step between each pair.</summary>
    private static void DrawScale(Gui ui, RectF area, ScaleFigure figure, int sounding)
    {
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(area), theme.Inset, theme.Radius * ui.Unit);
        var count = figure.Notes.Count;
        var cell = Math.Min(64, (area.W - 24) / count);
        var x0 = area.X + (area.W - cell * count) / 2;
        var y = area.Y + 20;
        for (var i = 0; i < count; i++)
        {
            var box = new RectF(x0 + i * cell + 6, y, cell - 12, cell - 12 > 44 ? 44 : cell - 12);
            var root = i == 0 || i == count - 1;
            var fill = i == sounding ? theme.Text : root ? theme.Warn : theme.Accent;
            ui.Draw.Rect(ui.Px(box), fill, 8 * ui.Unit);
            ui.TextIn(box, figure.Notes[i], theme.Background, TextStyle.Body, Align.Center);
            if (i < figure.Degrees.Count)
                ui.TextIn(new RectF(box.X, box.Bottom + 6, box.W, 20), figure.Degrees[i], theme.TextDim, TextStyle.Small, Align.Center);
            if (i < figure.Steps.Count)
            {
                var step = figure.Steps[i] switch { 1 => "H", 2 => "W", 3 => "1½", var n => n.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                ui.TextIn(new RectF(box.Right - 4, y - 18, 20, 18), step, theme.Text, TextStyle.Small, Align.Center);
            }
        }
    }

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
