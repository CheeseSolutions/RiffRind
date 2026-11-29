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
}
