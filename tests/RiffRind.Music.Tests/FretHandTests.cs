using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.Music.Tests;

public class FretHandTests
{
    [Theory]
    [InlineData(5, 1, 8, 4, true)]   // a finger per fret
    [InlineData(5, 1, 9, 4, true)]   // index to little finger: one fret stretched
    [InlineData(5, 1, 10, 4, false)] // two: too far
    [InlineData(5, 2, 4, 3, false)]  // crossed: a higher finger on a lower fret
    [InlineData(7, 3, 7, 1, true)]   // one fret
    public void Fits(int fretA, int a, int fretB, int b, bool fits) => Assert.Equal(fits, HandReach.Guitar.Fits(fretA, a, fretB, b)); // (the one rule: a medium hand on a guitar's neck)

    [Fact]
    public void A_barre_stops_open_and_lower_strings_only()
    {
        Assert.True(FretHand.Stops(3, 0));
        Assert.True(FretHand.Stops(3, 2));
        Assert.False(FretHand.Stops(3, 3));
        Assert.False(FretHand.Stops(3, 5));
        Assert.False(FretHand.Stops(3, -1));
    }

    [Fact]
    public void Settle_fingers_each_shape_once_however_often_it_changes()
    {
        int[] e = [0, 2, 2, 1, 0, 0], em = [0, 2, 2, 0, 0, 0];
        var fingers = ChordFingerings.Settle([[e, em, e, em], [[.. em], [.. e]]]);
        Assert.Equal(2, fingers.Count);
        // (Looked up by frets: a copy of a shape is the same shape.)
        Assert.True(fingers.ContainsKey([0, 2, 2, 1, 0, 0]));
        // E to Em lifts one finger: the two shapes share the fingers of the strings they share.
        Assert.Equal(fingers[e][1], fingers[em][1]);
        Assert.Equal(fingers[e][2], fingers[em][2]);
    }

    [Fact]
    public void A_hand_spans_more_frets_where_they_are_narrower()
    {
        var hand = HandReach.Guitar;
        // Index to little finger: a finger per fret at the nut, not five frets; five from the third fret; six at the twelfth.
        Assert.True(hand.Fits(1, 1, 4, 4));
        Assert.False(hand.Fits(1, 1, 5, 4));
        Assert.True(hand.Fits(3, 1, 7, 4));
        Assert.True(hand.Fits(12, 1, 17, 4));
        // Index and ring finger three frets apart: from the fifth fret up (the rock player's box), not at the nut.
        Assert.False(hand.Fits(1, 1, 4, 3));
        Assert.True(hand.Fits(5, 1, 8, 3));
        Assert.Equal(0, hand.Strain(12, 1, 15, 3));
        Assert.True(hand.Strain(5, 1, 8, 3) > 0);
    }

    [Fact]
    public void Fingers_stay_in_fret_order_and_one_finger_on_one_fret()
    {
        var hand = HandReach.Guitar;
        Assert.False(hand.Fits(5, 2, 4, 3));  // crossed: a higher finger on a lower fret
        Assert.True(hand.Fits(7, 3, 7, 1));   // one fret, two fingers (on two strings)
        Assert.True(hand.Fits(7, 1, 7, 1));   // one finger lying across
        Assert.False(hand.Fits(7, 1, 8, 1));
    }

    [Theory]
    [InlineData(HandSize.Small)]
    [InlineData(HandSize.Medium)]
    [InlineData(HandSize.Large)]
    public void Every_hand_holds_a_finger_per_fret_at_the_nut_and_a_larger_one_reaches_further(HandSize size)
    {
        var hand = HandReach.Of(Instrument.Guitar, size);
        Assert.True(hand.Fits(1, 1, 4, 4));
        Assert.True(hand.Most(1, 4) >= HandReach.Of(Instrument.Guitar, HandSize.Small).Most(1, 4));
        Assert.True(hand.Highest(7, 1, 4) >= hand.Highest(1, 1, 4));
        Assert.Equal(size == HandSize.Large, hand.Fits(1, 1, 5, 4));
    }

    [Fact]
    public void The_same_hand_covers_fewer_frets_on_a_bass()
    {
        var guitar = HandReach.Of(Instrument.Guitar);
        var bass = HandReach.Of(Instrument.Bass);
        // 1-2-4: index on the 1st fret, little finger on the 3rd.
        Assert.False(bass.Fits(1, 1, 4, 4));
        Assert.True(bass.Fits(1, 1, 3, 4));
        Assert.True(guitar.Fits(1, 1, 4, 4));
        foreach (var fret in new[] { 1, 5, 9, 12 }) Assert.True(bass.Highest(fret, 1, 4) < guitar.Highest(fret, 1, 4));
    }

    [Fact]
    public void Fingers_crowd_on_frets_narrower_than_they_are()
    {
        var hand = HandReach.Guitar;
        Assert.Equal(0, hand.Crowding(1, 1, 4, 4));
        Assert.True(hand.Crowding(17, 1, 18, 4) > 0);
        Assert.Equal(0, hand.Crowding(7, 1, 7, 2));
    }
}
