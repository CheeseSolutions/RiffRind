using Fretbuzz.Music.Guitar;
using Fretbuzz.Music;

namespace Fretbuzz.Music.Tests;

public class FretHandTests
{
    [Theory]
    [InlineData(5, 1, 8, 4, true)]   // a finger per fret
    [InlineData(5, 1, 9, 4, true)]   // index to little finger: one fret stretched
    [InlineData(5, 1, 10, 4, false)] // two: too far
    [InlineData(5, 2, 4, 3, false)]  // crossed: a higher finger on a lower fret
    [InlineData(7, 3, 7, 1, true)]   // one fret
    public void Fits(int fretA, int a, int fretB, int b, bool fits) => Assert.Equal(fits, FretHand.Fits(fretA, a, fretB, b));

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
    public void The_fret_rule_reaches_the_same_everywhere()
    {
        foreach (var fret in new[] { 1, 5, 12, 17 })
        {
            Assert.Equal(4, HandReach.Frets.Most(fret, 3));
            Assert.Equal(2, HandReach.Frets.Most(fret, 1));
            Assert.False(HandReach.Frets.Stretches(fret, 3, 3));
            Assert.True(HandReach.Frets.Stretches(fret, 3, 4));
        }
    }

    [Theory]
    [InlineData(HandSize.Small, 5)]
    [InlineData(HandSize.Medium, 3)]
    [InlineData(HandSize.Large, 1)]
    public void A_real_hand_stretches_as_the_fret_rule_at_its_reference_fret_less_below_more_above(HandSize size, int reference)
    {
        var hand = HandReach.RealHand(Instrument.Guitar, size);
        Assert.Equal(4, hand.Most(reference, 3));                       // index to little finger: four frets with the stretch
        Assert.False(hand.Stretches(reference, 3, 3));                  // a finger per fret is no stretch there
        Assert.True(hand.Stretches(reference, 3, 4));
        Assert.True(hand.Most(1, 3) <= 4 && hand.Most(15, 3) > 4);      // the wide frets at the nut, the narrow ones high up
        Assert.True(hand.Most(15, 3) <= FretHand.Reach(3) + HandReach.MostBeyond);
        Assert.True(hand.Most(1, 3) >= 3);                              // a finger per fret at the first fret, even a small hand
    }

    [Fact]
    public void The_same_hand_covers_fewer_frets_on_a_bass()
    {
        var guitar = HandReach.RealHand(Instrument.Guitar, HandSize.Medium);
        var bass = HandReach.RealHand(Instrument.Bass, HandSize.Medium);
        Assert.Equal(2, bass.Most(1, 3));                               // 1-2-4: index on the 1st fret, little finger on the 3rd
        foreach (var fret in new[] { 1, 5, 9, 12 }) Assert.True(bass.Most(fret, 3) < guitar.Most(fret, 3) || bass.Most(fret, 3) == 1);
        Assert.False(FretHand.Fits(1, 1, 4, 4, bass));
        Assert.True(FretHand.Fits(1, 1, 3, 4, bass));
        Assert.True(FretHand.Fits(1, 1, 4, 4, guitar));
    }
}
