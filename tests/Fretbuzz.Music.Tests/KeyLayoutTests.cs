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
            Assert.Equal(KeyLayout.BlackWidth, KeyLayout.WidthOf(pitch));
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

/// <summary>How far a hand's fingers reach on the keys (docs/keyboard-hands.md, section 1).</summary>
public sealed class KeyReachTests
{
    [Fact]
    public void The_papers_table_is_the_medium_hands_and_reads_both_ways_round()
    {
        var reach = KeyReach.Of();
        Assert.Equal(new KeyReach.Span(-5, -3, 1, 5, 8, 10), reach.Between(1, 2));
        Assert.Equal(new KeyReach.Span(-1, 1, 7, 10, 13, 15), reach.Between(1, 5));
        Assert.Equal(new KeyReach.Span(1, 1, 1, 2, 2, 4), reach.Between(3, 4));
        Assert.Equal(new KeyReach.Span(1, 1, 1, 2, 3, 5), reach.Between(4, 5));
        // The other way round: from the index back to the thumb is 5 keys inward at most without stretching past relaxed.
        Assert.Equal(new KeyReach.Span(-10, -8, -5, -1, 3, 5), reach.Between(2, 1));
        Assert.Equal(15, reach.Widest);
        // Thumb under the middle finger by up to four keys; an octave between thumb and little finger is comfortable.
        Assert.True(reach.Between(3, 1).Practical(4));
        Assert.False(reach.Between(3, 1).Practical(5));
        Assert.True(reach.Between(1, 5).Comfortable(12));
        Assert.False(reach.Between(2, 3).Practical(6));
    }

    [Fact]
    public void A_bigger_hand_reaches_further_and_two_fingers_still_need_a_key_each()
    {
        var (small, large) = (KeyReach.Of(HandSize.Small), KeyReach.Of(HandSize.Large));
        Assert.True(small.Widest < 15 && large.Widest > 15);
        Assert.True(small.Between(1, 5).Practical(12)); // an octave, every hand
        Assert.False(small.Between(1, 5).Practical(14));
        Assert.True(large.Between(1, 5).Practical(16));
        Assert.Equal(1, small.Between(2, 3).MinPrac);
        Assert.Equal(1, large.Between(2, 3).MinPrac);
    }

    [Fact]
    public void Outward_is_up_the_keys_for_the_right_hand_and_down_for_the_left()
    {
        Assert.Equal(4, KeyReach.Outward(60, 64, rightHand: true));
        Assert.Equal(-4, KeyReach.Outward(60, 64, rightHand: false));
    }

    [Fact]
    public void Keys_are_measured_along_any_keyboard_and_black_keys_are_played_further_in()
    {
        // An octave is seven white keys wherever it starts; C to D is one.
        Assert.Equal(7, KeyLayout.Along(72) - KeyLayout.Along(60), 9);
        Assert.Equal(1, KeyLayout.Along(62) - KeyLayout.Along(60), 9);
        Assert.Equal(new KeyLayout(48, 72).Center(61), KeyLayout.Along(61) - KeyLayout.Along(48) + 0.5, 9);
        // A black key is played behind its front end, a white key alone on its front half, a long finger further in.
        Assert.True(KeyTouch.Depth(KeyTouch.Front, black: true, 3) > KeyLayout.WhiteFrontMm);
        Assert.True(KeyTouch.Depth(KeyTouch.Front, black: false, 3) < KeyLayout.WhiteFrontMm);
        Assert.True(KeyTouch.Depth(KeyTouch.Front, black: false, 1) < KeyTouch.Depth(KeyTouch.Front, black: false, 3));
        // A long finger reaches a black key from the front; with the thumb on one the whole hand is in, and the
        // other fingers play their white keys from there.
        Assert.Equal(KeyTouch.Front, KeyTouch.Line(black: true, 3).Least);
        Assert.True(KeyTouch.Line(black: true, 1).Least > KeyLayout.WhiteFrontMm);
        Assert.True(KeyTouch.Line(black: false, 3).Most >= KeyTouch.Line(black: true, 1).Least);
    }
}
