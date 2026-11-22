using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Ui;

/// <summary>One block of a <see cref="Ui.SectionStrip"/>: a named stretch of time and how well it went (0–1; below 0: not played yet).</summary>
public readonly record struct StripBlock(string Name, float Start, float End, float Score = -1);

public sealed partial class Ui
{
    /// <summary>
    /// A song as one bar, a block per section as wide as it is long, for choosing the stretch to practice
    /// (<paramref name="from"/> to <paramref name="to"/>, both included). Left and Right move over the sections;
    /// Confirm (or a click) on a section outside the stretch extends the stretch to it, on one inside it makes
    /// that section alone the stretch. The line under the bar names the section the cursor is on and says what
    /// Confirm would do. True when the stretch changed.
    /// </summary>
    /// <param name="cursor">The section the cursor is on; the caller keeps it between frames.</param>
    /// <param name="position">Where the song is, in the blocks' time; outside every block for none.</param>
    public bool SectionStrip(ReadOnlySpan<char> id, ReadOnlySpan<StripBlock> blocks, ref int from, ref int to, ref int cursor, float position = float.NaN)
    {
        const float barHeight = 44, captionHeight = 22;
        var rect = Reserve(barHeight + captionHeight);
        if (blocks.Length == 0) return false;
        var bar = rect with { H = barHeight };
        var i = Interact(Id(id), bar);
        cursor = Math.Clamp(cursor, 0, blocks.Length - 1);
        int a = Math.Clamp(Math.Min(from, to), 0, blocks.Length - 1), b = Math.Clamp(Math.Max(from, to), 0, blocks.Length - 1);

        float start = blocks[0].Start, length = Math.Max(1e-3f, blocks[^1].End - start);
        float X(float time) => bar.X + bar.W * Math.Clamp((time - start) / length, 0, 1);

        var pick = false;
        if (i.Focused)
        {
            if (Input.Take(NavAction.Left)) cursor = Math.Max(0, cursor - 1);
            if (Input.Take(NavAction.Right)) cursor = Math.Min(blocks.Length - 1, cursor + 1);
        }
        if (i.Hovered || i.ByPointer)
            for (var k = 0; k < blocks.Length; k++)
                if (_pointer.X >= X(blocks[k].Start) && _pointer.X < X(blocks[k].End)) { if (i.ByPointer || Input.PointerPressed) cursor = k; break; }
        if (i.Activated) pick = true;

        var changed = false;
        if (pick)
        {
            var (na, nb) = cursor < a ? (cursor, b) : cursor > b ? (a, cursor) : (cursor, cursor);
            changed = na != a || nb != b;
            (a, b) = (na, nb);
            (from, to) = (a, b);
        }

        // The bar.
        Draw.Rect(Px(bar), Theme.Inset, Theme.Radius * Unit);
        var showCursor = i.Focused || i.Hovered;
        for (var k = 0; k < blocks.Length; k++)
        {
            var block = blocks[k];
            float x0 = X(block.Start), x1 = X(block.End);
            var cell = new RectF(x0 + 1, bar.Y + 3, Math.Max(1, x1 - x0 - 2), bar.H - 6);
            var inside = k >= a && k <= b;
            var fill = inside ? Vector4.Lerp(Theme.Control, Theme.Accent, Disabled ? 0.2f : 0.6f) : Theme.Control;
            Draw.Rect(Px(cell), fill, 3 * Unit);
            if (block.Score >= 0)
            {
                var color = block.Score >= 0.9f ? Theme.Good : block.Score >= 0.7f ? Theme.Warn : Theme.Bad;
                Draw.Rect(Px(new RectF(cell.X, cell.Bottom - 4, cell.W, 4)), color, 2 * Unit);
            }
            if (cell.W >= TextWidth(block.Name, TextStyle.Small) + 8)
                TextIn(cell, block.Name, Disabled ? Theme.TextDisabled : inside ? Theme.Text : Theme.TextDim, TextStyle.Small, Align.Center);
            if (showCursor && k == cursor && !Disabled)
                Draw.Border(Px(cell), i.Focused && FocusVisible ? Theme.Text : Theme.TextDim, MathF.Max(1, MathF.Round(Theme.FocusWidth * Unit)), 3 * Unit);
        }
        if (position >= start && position <= start + length)
            Draw.Rect(Px(new RectF(X(position) - 1, bar.Y, 2, bar.H)), Theme.Text);
        FocusMark(bar, i);

        // Under it: the stretch, or the section under the cursor and what Confirm does with it.
        var caption = new RectF(rect.X + 2, bar.Bottom, rect.W - 4, captionHeight);
        Span<char> text = stackalloc char[160];
        var n = 0;
        if (showCursor && !Disabled)
        {
            var c = blocks[cursor];
            text.TryWrite($"{cursor + 1}. {c.Name}  {(int)c.Start / 60}:{(int)c.Start % 60:00}", out n);
            if (c.Score >= 0 && text[n..].TryWrite($"  ·  {c.Score * 100:0} %", out var more)) n += more;
            var what = cursor < a || cursor > b ? "ui.strip.extend" : a != b ? "ui.strip.only" : "";
            if (what.Length > 0) TextIn(caption, Strings[what], Theme.TextDim, TextStyle.Small, Align.Right);
        }
        else if (a == b) text.TryWrite($"{a + 1}. {blocks[a].Name}", out n);
        else text.TryWrite($"{a + 1}. {blocks[a].Name}  →  {b + 1}. {blocks[b].Name}", out n);
        TextIn(caption, text[..n], Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Small);
        return changed;
    }
}
