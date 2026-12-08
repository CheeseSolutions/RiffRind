using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.Ui.Tests;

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
        var inked = SharedFont.Width("HXGP", c.Px, c.Face, tracking, upper: false) ;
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
}
