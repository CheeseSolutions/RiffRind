namespace Fretbuzz.Views.Tests;

public class ViewColorTests
{
    [Fact]
    public void Bass_strings_share_the_guitar_colors()
    {
        Assert.Equal(ViewColors.String(0, 6), ViewColors.String(0, 4));  // low E
        Assert.Equal(ViewColors.String(3, 6), ViewColors.String(3, 4));  // G
        Assert.Equal(ViewColors.String(5, 6), ViewColors.String(6, 7));  // high e on a 7-string
        Assert.NotEqual(ViewColors.String(0, 7), ViewColors.String(1, 7));
    }
}

public class BendLabelTests
{
    [Theory]
    [InlineData(0.5, "¼")]
    [InlineData(1, "½")]
    [InlineData(2, "full")]
    [InlineData(3, "1½")]
    [InlineData(4, "2")]
    public void Bends_are_labelled_in_steps_from_semitones(double semitones, string label)
    {
        Assert.Equal(label, TabView.BendLabel(semitones));
        Assert.Equal("↑" + label, HighwayView.BendLabel(semitones));
    }
}
