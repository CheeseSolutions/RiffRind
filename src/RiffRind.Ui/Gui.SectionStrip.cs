using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

/// <summary>One block of a <see cref="Gui.SectionStrip"/>: a named stretch of time and a mark under it (how well it went).</summary>
public readonly record struct StripBlock(string Name, float Start, float End, StripMark Mark = StripMark.None);

/// <summary>The bar under a <see cref="StripBlock"/>: none, or the theme's good, warning or bad colour.</summary>
public enum StripMark { None, Bad, Warn, Good }

public sealed partial class Gui
{
    /// <summary>
    /// A song as one bar, a block per section as wide as it is long, with two handles that choose the stretch to
    /// practice (<paramref name="from"/> to <paramref name="to"/>, both included). The handles snap to the sections'
    /// edges. Left and Right move the active handle a section; Confirm switches to the other handle; a pointer drags
    /// whichever handle is nearer. The line under the bar names the stretch and says which handle moves. True when
    /// the stretch changed.
    /// </summary>
    /// <param name="handle">0: the start handle moves, 1: the end handle; the caller keeps it between frames.</param>
    /// <param name="position">Where the song is, in the blocks' time; outside every block for none.</param>
    public bool SectionStrip(ReadOnlySpan<char> id, ReadOnlySpan<StripBlock> blocks, ref int from, ref int to, ref int handle, float position = float.NaN)
    {
        const float barHeight = 44, captionHeight = 22, knobWidth = 10;
        var rect = Reserve(barHeight + captionHeight);
        if (blocks.Length == 0) return false;
        var bar = rect with { X = rect.X + knobWidth / 2, W = rect.W - knobWidth, H = barHeight };
        var i = Interact(Id(id), rect with { H = barHeight });
        handle = Math.Clamp(handle, 0, 1);
        var last = blocks.Length - 1;
        int a = Math.Clamp(Math.Min(from, to), 0, last), b = Math.Clamp(Math.Max(from, to), 0, last);
        int oldA = a, oldB = b;

        var (start, length) = StripSpan(blocks);
        float X(float time) => StripX(bar, start, length, time);

        if (i.Focused)
        {
            var step = (Input.Take(NavAction.Left) ? -1 : 0) + (Input.Take(NavAction.Right) ? 1 : 0);
            if (handle == 0) a = Math.Clamp(a + step, 0, b);
            else b = Math.Clamp(b + step, a, last);
            if (i.Activated && !i.ByPointer) handle = 1 - handle;
        }
        // The handle nearer to where the pointer went down follows it from edge to edge.
        if (i.Hovered && Input.PointerPressed) handle = MathF.Abs(_pointer.X - X(blocks[a].Start)) <= MathF.Abs(_pointer.X - X(blocks[b].End)) ? 0 : 1;
        if (i.Held || i.ByPointer)
        {
            if (handle == 0)
            {
                var best = 0;
                for (var k = 1; k <= b; k++)
                    if (MathF.Abs(_pointer.X - X(blocks[k].Start)) < MathF.Abs(_pointer.X - X(blocks[best].Start))) best = k;
                a = best;
            }
            else
            {
                var best = last;
                for (var k = a; k < last; k++)
                    if (MathF.Abs(_pointer.X - X(blocks[k].End)) < MathF.Abs(_pointer.X - X(blocks[best].End))) best = k;
                b = best;
            }
        }
        var changed = a != oldA || b != oldB;
        if (changed) (from, to) = (a, b);

        DrawStrip(bar, blocks, a, b, position);
        // The two handles at the stretch's edges; the one that moves is the brighter.
        var active = (i.Focused || i.Hovered || i.Held) && !Disabled;
        for (var h = 0; h < 2; h++)
        {
            var x = h == 0 ? X(blocks[a].Start) : X(blocks[b].End);
            var color = Disabled ? Theme.TextDisabled : active && h == handle ? Theme.Text : Vector4.Lerp(Theme.TextDim, Theme.Accent, 0.5f);
            Draw.Rect(Px(new RectF(x - knobWidth / 2, bar.Y - 3, knobWidth, bar.H + 6)), color, knobWidth / 2 * Unit);
        }
        FocusMark(rect with { H = barHeight }, i);

        // Under it: the stretch, and which handle Left and Right move.
        var caption = new RectF(rect.X + 2, bar.Bottom, rect.W - 4, captionHeight);
        Span<char> text = stackalloc char[160];
        int n;
        ClockTime s0 = new(blocks[a].Start), s1 = new(blocks[b].End);
        if (a == b) text.TryWrite($"{a + 1}. {blocks[a].Name}   {s0} – {s1}", out n);
        else text.TryWrite($"{a + 1}. {blocks[a].Name}  →  {b + 1}. {blocks[b].Name}   {s0} – {s1}", out n);
        TextIn(caption, text[..n], Disabled ? Theme.TextDisabled : Theme.Text, TextStyle.Small);
        if (i.Focused && !Disabled)
            TextIn(caption, Strings[handle == 0 ? "ui.strip.start" : "ui.strip.end"], Theme.TextDim, TextStyle.Small, Align.Right);
        return changed;
    }

    /// <summary>A song as one bar to look at: a block per section with how it went (<see cref="StripBlock.Mark"/>).</summary>
    /// <param name="position">Where the song is, in the blocks' time; outside every block for none.</param>
    public void SectionBar(ReadOnlySpan<StripBlock> blocks, float position = float.NaN)
    {
        var bar = Reserve(30);
        if (blocks.Length > 0) DrawStrip(bar, blocks, -1, -1, position);
    }

    private static (float Start, float Length) StripSpan(ReadOnlySpan<StripBlock> blocks) => (blocks[0].Start, Math.Max(1e-3f, blocks[^1].End - blocks[0].Start));
    private static float StripX(in RectF bar, float start, float length, float time) => bar.X + bar.W * Math.Clamp((time - start) / length, 0, 1);

    /// <summary>The sections as blocks, those from <paramref name="a"/> to <paramref name="b"/> lit, and the place in the song.</summary>
    private void DrawStrip(in RectF bar, ReadOnlySpan<StripBlock> blocks, int a, int b, float position)
    {
        var (start, length) = StripSpan(blocks);
        Draw.Rect(Px(bar), Theme.Inset, Theme.Radius * Unit);
        for (var k = 0; k < blocks.Length; k++)
        {
            var block = blocks[k];
            float x0 = StripX(bar, start, length, block.Start), x1 = StripX(bar, start, length, block.End);
            var cell = new RectF(x0 + 1, bar.Y + 3, Math.Max(1, x1 - x0 - 2), bar.H - 6);
            var inside = k >= a && k <= b;
            var fill = inside ? Vector4.Lerp(Theme.Control, Theme.Accent, Disabled ? 0.2f : 0.6f) : Theme.Control;
            Draw.Rect(Px(cell), fill, 3 * Unit);
            if (block.Mark != StripMark.None)
            {
                var color = block.Mark switch { StripMark.Good => Theme.Good, StripMark.Warn => Theme.Warn, _ => Theme.Bad };
                Draw.Rect(Px(new RectF(cell.X, cell.Bottom - 4, cell.W, 4)), color, 2 * Unit);
            }
            if (cell.W >= TextWidth(block.Name, TextStyle.Small) + 8)
                TextIn(cell, block.Name, Disabled ? Theme.TextDisabled : inside ? Theme.Text : Theme.TextDim, TextStyle.Small, Align.Center);
        }
        if (position >= start && position <= start + length)
            Draw.Rect(Px(new RectF(StripX(bar, start, length, position) - 1, bar.Y, 2, bar.H)), Theme.Text);
    }
}
