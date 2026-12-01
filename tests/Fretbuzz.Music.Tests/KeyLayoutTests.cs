using Fretbuzz.Music.Keyboard;

namespace Fretbuzz.Music.Tests;

public sealed class KeyLayoutTests
{
    [Fact]
    public void An_octave_is_seven_white_keys_wide_with_five_black_ones_between()
    {
        var octave = new KeyLayout(60, 71);
        Assert.Equal(7, octave.Width, 9);
        Assert.Equal(12, octave.Count);
        Assert.Equal([61, 63, 66, 68, 70], Enumerable.Range(60, 12).Where(KeyLayout.IsBlack));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], new[] { 60, 62, 64, 65, 67, 69, 71 }.Select(p => (int)octave.Left(p)));
    }

    [Fact]
    public void A_black_key_lies_over_the_border_of_its_neighbours()
    {
        var keys = new KeyLayout(48, 72);
        foreach (var pitch in Enumerable.Range(48, 25).Where(KeyLayout.IsBlack))
        {
            var border = keys.Left(pitch + 1);
            Assert.InRange(keys.Left(pitch), border - KeyLayout.BlackWidth, border);
            Assert.InRange(keys.Center(pitch), border - 0.11, border + 0.11);
            Assert.Equal(KeyLayout.BlackWidth, keys.WidthOf(pitch));
        }
    }

    [Fact]
    public void A_stretch_ends_on_white_keys_and_octaves_start_on_c()
    {
        var grown = new KeyLayout(61, 70);
        Assert.Equal((60, 71), (grown.Lowest, grown.Highest));
        var octaves = KeyLayout.Octaves(50, 77);
        Assert.Equal((48, 84), (octaves.Lowest, octaves.Highest));
        Assert.Equal((60, 84), (KeyLayout.Octaves(64, 65).Lowest, KeyLayout.Octaves(64, 65).Highest));
        Assert.True(octaves.Has(84));
        Assert.False(octaves.Has(85));
    }

    [Fact]
    public void A_piano_has_fifty_two_white_keys()
    {
        var piano = new KeyLayout(KeyLayout.PianoLowest, KeyLayout.PianoHighest);
        Assert.Equal(88, piano.Count);
        Assert.Equal(52, piano.Width, 9);
    }
}
