using System.Numerics;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.Ui.Tests;

/// <summary>Text is centred by what the font's letters measure, not by a number that suits one font.</summary>
public class TextAlignmentTests
{
    private static readonly Font SharedFont = new(); // metrics only
    private readonly Gui _ui = new(SharedFont) { Animate = false };

    private DrawCommand TextOf(TextStyle style, RectF rect, Align align = Align.Left)
    {
        _ui.Begin(1280, 720, 1 / 60f);
        _ui.TextIn(rect, "Hxgp", Vector4.One, style, align);
        _ui.End();
        foreach (var c in _ui.Draw.Commands) if (c.Kind == DrawKind.Text) return c;
        throw new InvalidOperationException("no text was drawn");
    }

    [Theory]
    [InlineData(TextStyle.Title)]
    [InlineData(TextStyle.Heading)]
    public void Capitals_stand_in_the_middle_of_their_box(TextStyle style)
    {
        var rect = new RectF(100, 100, 400, 60);
        var c = TextOf(style, rect);
        var look = _ui.Theme.Look(style);
        Assert.True(look.Capitals);
        var baseline = c.Rect.Y + SharedFont.Ascent(c.Face, c.Px);
        var middle = baseline - SharedFont.CapHeight(c.Face, c.Px) / 2;
        Assert.InRange(middle, rect.CenterY - 1, rect.CenterY + 1);
    }

    [Theory]
    [InlineData(TextStyle.Body)]
    [InlineData(TextStyle.Small)]
    public void Mixed_text_has_its_capitals_and_small_letters_around_the_middle(TextStyle style)
    {
        var rect = new RectF(100, 100, 400, 40);
        var c = TextOf(style, rect);
        var baseline = c.Rect.Y + SharedFont.Ascent(c.Face, c.Px);
        // The middle is above the small letters' middle and below the capitals': neither looks pushed away.
        Assert.InRange(rect.CenterY, baseline - SharedFont.CapHeight(c.Face, c.Px) / 2 - 1, baseline - SharedFont.XHeight(c.Face, c.Px) / 2 + 1);
    }

    [Fact]
    public void Every_face_knows_its_letters_heights()
    {
        for (var face = 0; face < SharedFont.Faces; face++)
        {
            Assert.InRange(SharedFont.CapHeight(face, 100), 40, 80);
            Assert.InRange(SharedFont.XHeight(face, 100), 25, SharedFont.CapHeight(face, 100));
        }
    }

    [Fact]
    public void A_word_set_wide_is_centred_on_its_letters()
    {
        // The room after the last letter is not part of the word: left and right of it are the same.
        var rect = new RectF(100, 100, 400, 60);
        var c = TextOf(TextStyle.Title, rect, Align.Center);
        var look = _ui.Theme.Look(TextStyle.Title);
        var tracking = look.Tracking * c.Px;
        Assert.True(tracking > 0);
        var inked = SharedFont.Width("HXGP", c.Px, c.Face, tracking, upper: false);
        Assert.InRange(c.Rect.X - rect.X, (rect.W - inked) / 2 - 1, (rect.W - inked) / 2 + 1);
        Assert.Equal(SharedFont.Width("HXGP", c.Px, c.Face) + 3 * tracking, inked, 3);
    }

    [Fact]
    public void A_meter_stands_in_the_columns_of_the_rows_around_it()
    {
        // A setting row's label and a meter's label start under each other.
        _ui.Begin(1280, 720, 1 / 60f);
        _ui.BeginPanel(new RectF(100, 100, 400, 400));
        var on = true;
        _ui.Toggle("Mute", ref on);
        _ui.Meter("Level", 0.5f);
        _ui.EndPanel();
        _ui.End();
        var lefts = new List<float>();
        foreach (var c in _ui.Draw.Commands)
            if (c.Kind == DrawKind.Text && _ui.Draw.TextOf(c) is var t && (t.SequenceEqual("Mute") || t.SequenceEqual("Level"))) lefts.Add(c.Rect.X);
        Assert.Equal(2, lefts.Count);
        Assert.Equal(lefts[0], lefts[1]);
    }

    [Fact]
    public void A_glyph_is_made_at_the_size_it_is_shown_at()
    {
        using var font = new Font();
        var sized = font.Sized;
        foreach (var px in new[] { 14, 17, 36 })
        {
            Assert.True(sized.TryGet(font.SizedFont(0, 'H'), 'H', px, 0, out var h));
            // As high as the face says a capital is at this size, to the pixel: not a larger one scaled down.
            Assert.InRange(h.H, font.CapHeight(0, px) - 1, font.CapHeight(0, px) + 1.5f);
            Assert.Equal(-h.H, h.Top); // it stands on the baseline
        }
        // The same glyph again is the same place in the atlas; a part of a pixel further right is another one.
        Assert.True(sized.TryGet(0, 'H', 17, 0, out var first));
        Assert.True(sized.TryGet(0, 'H', 17, 0, out var again));
        Assert.True(sized.TryGet(0, 'H', 17, 1, out var shifted));
        Assert.Equal(first, again);
        Assert.NotEqual((first.X, first.Y), (shifted.X, shifted.Y));
        // A space takes no room; symbols come from the symbols font; no glyph, no font.
        Assert.True(sized.TryGet(0, ' ', 17, 0, out var space));
        Assert.Equal(0, space.W);
        Assert.Equal(font.Faces, font.SizedFont(1, '\u2192'));
        Assert.Equal(-1, font.SizedFont(0, '\u4E2D'));
    }

    [Fact]
    public void Music_symbols_are_baked_by_their_em()
    {
        using var font = new Font();
        const float em = 40; // a staff 40 pixels high: a space is 10
        // A black notehead (U+E0A4) is a space high and sits on its line; the G clef (U+E050) reaches far above
        // its G line and a little below the staff; whole-bar rests and flats are there too.
        var head = font.MusicBox(0xE0A4, em);
        Assert.InRange(head.Y1 - head.Y0, 9, 11.5f);
        Assert.InRange((head.Y0 + head.Y1) / 2, -1, 1);
        Assert.InRange(font.MusicWidth(0xE0A4, em), 10, 14);
        var clef = font.MusicBox(0xE050, em);
        Assert.InRange(-clef.Y0, 40, 60);
        Assert.InRange(clef.Y1, 15, 30);
        Assert.True(font.MusicBox(0xE4E3, em).Y1 > font.MusicBox(0xE4E3, em).Y0);
        Assert.True(font.MusicBox(0xE260, em).Y1 > font.MusicBox(0xE260, em).Y0);
    }

    [Fact]
    public void A_full_atlas_says_so_and_starts_again()
    {
        using var font = new Font();
        var sized = font.Sized;
        var made = 0;
        for (var px = 20; px <= SizedGlyphs.MaxPx && !sized.Full; px++)
        {
            for (var c = 'A'; c <= 'z' && !sized.Full; c++)
                for (var bin = 0; bin < SizedGlyphs.Bins; bin++) if (sized.TryGet(0, c, px, bin, out _)) made++;
        }

        Assert.True(sized.Full);
        Assert.True(made > 1000);
        Assert.True(sized.TryGet(0, 'A', 20, 0, out _));   // what is there stays usable
        sized.Clear();
        Assert.False(sized.Full);
        Assert.True(sized.TryGet(0, 'Q', 119, 2, out var q));
        Assert.True(q.W > 0);
    }
}
