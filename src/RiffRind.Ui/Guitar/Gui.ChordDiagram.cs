using RiffRind.Render;

namespace RiffRind.Ui;

public sealed partial class Gui
{
    /// <summary>
    /// A chord box as chord books draw it: the strings stand upright (lowest on the left; on the right when
    /// <paramref name="mirrored"/>, for a left-handed player), the nut is on top, a dot per fretted string with its
    /// finger's number, × over a string that isn't played and a ring over an open one. A finger on several strings
    /// is drawn as a barre. Away from the nut the first fret shown is named beside it ("5fr").
    /// </summary>
    /// <param name="area">Where to draw, in units; the box is centred in it.</param>
    /// <param name="name">Written above the box; empty for none.</param>
    /// <param name="frets">Per string, lowest first: -1 not played, 0 open, else the fret.</param>
    /// <param name="fingers">Per string: 1–4, anything else for none. May be shorter than <paramref name="frets"/> or empty.</param>
    public void ChordDiagram(RectF area, ReadOnlySpan<char> name, ReadOnlySpan<int> frets, ReadOnlySpan<int> fingers = default, bool mirrored = false)
    {
        var n = frets.Length;
        if (n == 0 || area.IsEmpty) return;
        int lowest = int.MaxValue, highest = 0;
        foreach (var f in frets)
        {
            if (f <= 0) continue;
            lowest = Math.Min(lowest, f);
            highest = Math.Max(highest, f);
        }
        // From the nut when the shape is there, else from its lowest fret; four frets or as many as it spans.
        var first = highest <= 4 ? 1 : lowest;
        var rows = Math.Max(4, highest - first + 1);

        var title = name.IsEmpty ? 0 : Theme.Size(TextStyle.Body) * 1.3f;
        var marks = Theme.SmallSize * 1.2f;
        // Room for "5fr", on both sides so the box stays centred, and always, so boxes side by side are the same size.
        var side = Theme.SmallSize * 1.8f;
        var spacing = Math.Min((area.W - 2 * side) / (n + 0.2f), (area.H - title - marks) / (rows + 0.3f) * 0.8f);
        if (spacing <= 2) return;
        var row = spacing / 0.8f;
        var box = new RectF(area.CenterX - spacing * (n - 1) / 2, area.Y + title + marks, spacing * (n - 1), row * rows);
        var ink = Disabled ? Theme.TextDisabled : Theme.Text;
        var line = Disabled ? Theme.Control : Theme.TextDisabled;
        float X(int s) => box.X + spacing * (mirrored ? n - 1 - s : s);

        if (!name.IsEmpty) TextIn(new RectF(area.X, area.Y, area.W, title), name, ink, TextStyle.Body, Align.Center);

        // The grid: frets across, strings down, the nut thick.
        var thin = MathF.Max(1, MathF.Round(Unit));
        for (var r = 0; r <= rows; r++)
        {
            var y = Px(new RectF(box.X, box.Y + r * row, box.W, 0));
            var thick = r == 0 && first == 1 ? MathF.Max(3, MathF.Round(4 * Unit)) : thin;
            Draw.Rect(new RectF(y.X, y.Y - (r == 0 ? thick - thin : 0), y.W + thin, thick), r == 0 && first == 1 ? ink : line);
        }
        for (var s = 0; s < n; s++)
        {
            var x = Px(new RectF(X(s), box.Y, 0, box.H));
            Draw.Rect(new RectF(x.X, x.Y, thin, x.H), line);
        }
        if (first > 1)
        {
            Span<char> text = stackalloc char[8];
            text.TryWrite($"{first}fr", out var length);
            var label = mirrored ? new RectF(box.Right + spacing * 0.6f, box.Y, side, row) : new RectF(box.X - spacing * 0.6f - side, box.Y, side, row);
            TextIn(label, text[..length], Theme.TextDim, TextStyle.Small, mirrored ? Align.Left : Align.Right);
        }

        // Over the nut: × not played, a ring for open.
        var dot = spacing * 0.78f;
        for (var s = 0; s < n; s++)
        {
            if (frets[s] > 0) continue;
            var cell = new RectF(X(s) - marks / 2, box.Y - marks - 3, marks, marks);
            if (frets[s] < 0)
            {
                TextIn(cell, "×", Theme.TextDim, TextStyle.Small, Align.Center);
            }
            else
            {
                var ring = Px(new RectF(X(s) - marks * 0.3f, cell.CenterY - marks * 0.3f + 1, marks * 0.6f, marks * 0.6f));
                Draw.Border(ring, ink, MathF.Max(1, MathF.Round(1.5f * Unit)), ring.W / 2);
            }
        }

        // Barres: a finger on more than one string of a fret, from its lowest string to its highest.
        Span<bool> barred = stackalloc bool[n];
        barred.Clear();
        for (var s = 0; s < n && s < fingers.Length; s++)
        {
            if (barred[s] || frets[s] <= 0 || fingers[s] is < 1 or > 4) continue;
            var to = s;
            for (var o = s + 1; o < n && o < fingers.Length; o++)
                if (fingers[o] == fingers[s] && frets[o] == frets[s]) to = o;
            if (to == s) continue;
            for (var o = s; o <= to; o++)
                if (frets[o] == frets[s]) barred[o] = true;
            float a = Math.Min(X(s), X(to)), b = Math.Max(X(s), X(to));
            var top = box.Y + (frets[s] - first + 0.5f) * row - dot / 2;
            var bar = Px(new RectF(a - dot / 2, top, b - a + dot, dot));
            Draw.Rect(bar, ink, bar.H / 2);
            Number(new RectF(X(s) - dot / 2, top, dot, dot), fingers[s], dot);
        }

        // The dots, with the finger's number.
        for (var s = 0; s < n; s++)
        {
            if (frets[s] <= 0 || barred[s]) continue;
            var cell = new RectF(X(s) - dot / 2, box.Y + (frets[s] - first + 0.5f) * row - dot / 2, dot, dot);
            var px = Px(cell);
            Draw.Rect(px, ink, px.W / 2);
            if (s < fingers.Length && fingers[s] is >= 1 and <= 4) Number(cell, fingers[s], dot);
        }
    }

    /// <summary>A finger's number in a dot of the chord box, in the background's colour.</summary>
    private void Number(RectF cell, int finger, float dot)
    {
        var px = MathF.Round(dot * 0.8f * Unit);
        if (px < 7) return; // too small to read
        ReadOnlySpan<char> digit = [(char)('0' + finger)];
        var r = Px(cell);
        Draw.Text(digit, MathF.Round(r.CenterX - Font.Width(digit, px, 1) / 2), TextTop(r.CenterY, px, 1), px, Theme.Background, 1);
    }
}
