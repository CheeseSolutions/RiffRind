namespace Fretbuzz.Game.Tests;

public sealed class WaitModeTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 2, false)]   // a dyad needs both strings
    [InlineData(2, 3, true)]    // a string of three or four may go unheard
    [InlineData(1, 3, false)]
    [InlineData(3, 4, true)]
    [InlineData(2, 4, false)]
    [InlineData(4, 5, true)]    // three quarters of a bigger chord
    [InlineData(3, 5, false)]
    [InlineData(5, 6, true)]
    [InlineData(4, 6, false)]
    public void A_group_counts_as_played_when_enough_of_its_strings_were_heard(int hits, int strings, bool played) =>
        Assert.Equal(played, PlayDetection.Enough(hits, strings));
}
