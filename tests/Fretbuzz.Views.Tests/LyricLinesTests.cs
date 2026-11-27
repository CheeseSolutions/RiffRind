using Fretbuzz.Songs;

namespace Fretbuzz.Views.Tests;

public sealed class LyricLinesTests
{
    private static readonly Lyric[] Sung =
    [
        Lyric.FromRocksmith(10, 0.4, "Here"), Lyric.FromRocksmith(10.5, 0.4, "I"), Lyric.FromRocksmith(11, 0.3, "am-"),
        Lyric.FromRocksmith(11.4, 0.6, "gain+"), Lyric.FromRocksmith(13, 0.5, "rock"), Lyric.FromRocksmith(13.6, 0.5, "you+"),
        Lyric.FromRocksmith(40, 1, "later"),
    ];

    [Fact]
    public void Syllables_become_lines_with_joined_words()
    {
        var lines = new LyricLines(Sung);
        Assert.Equal(3, lines.Count);
        Assert.Equal("Here I amgain", lines[0].Text);
        Assert.Equal("rock you", lines[1].Text);
        Assert.Equal((10, 12), (lines[0].Start, lines[0].End));
    }

    [Fact]
    public void A_line_shows_shortly_before_it_is_sung_and_fills_as_it_goes()
    {
        var lines = new LyricLines(Sung);
        Assert.Equal(-1, lines.At(5, out _));
        Assert.Equal(0, lines.At(9, out var sung));
        Assert.Equal(0, sung);
        Assert.Equal(0, lines.At(10.6, out sung));
        Assert.Equal("Here I".Length, sung);
        Assert.Equal(0, lines.At(11.5, out sung));
        Assert.Equal("Here I amgain".Length, sung);
        Assert.Equal(1, lines.At(13.1, out sung));
        Assert.Equal("rock".Length, sung);
        Assert.Equal(-1, lines.At(20, out _)); // between verses
        Assert.Equal(2, lines.At(40.5, out _));
        Assert.Equal(0, lines.At(10.1, out _)); // back again after a seek
    }

    [Fact]
    public void Words_without_line_marks_break_at_silences_and_at_a_length()
    {
        var words = Enumerable.Range(0, 40).Select(i => new Lyric(i * 0.5, 0.4, "word")).Append(new Lyric(60, 1, "end")).ToArray();
        var lines = new LyricLines(words);
        Assert.True(lines.Count >= 4);
        Assert.All(Enumerable.Range(0, lines.Count), i => Assert.True(lines[i].Text.Length <= 70));
        Assert.Equal("end", lines[lines.Count - 1].Text);
        Assert.Equal(0, new LyricLines([]).Count);
    }
}
