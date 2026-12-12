using RiffRind.Songs.Library;

namespace RiffRind.AppCore.Tests;

public sealed class SongListTests
{
    private static readonly LibraryEntry[] Songs =
    [
        new() { Path = "/a", Title = "Zebra", Artist = "abba", Album = "First" },
        new() { Path = "/b", Title = "apple", Artist = "Zed", Album = "Second" },
        new() { Path = "/c", Title = "Mango", Artist = "Abba", Album = "Fruit" },
    ];

    [Fact]
    public void The_list_is_searched_in_title_artist_and_album_and_ordered_by_either()
    {
        var machine = new MachineSettings();
        string[] Titles(string search, SongOrder order) => [.. SongList.Shown(Songs, search, order, false, machine, []).Select(s => s.Title)];
        Assert.Equal(["apple", "Mango", "Zebra"], Titles("", SongOrder.Title));
        Assert.Equal(["Mango", "Zebra", "apple"], Titles("", SongOrder.Artist)); // the artist first, then the title
        Assert.Equal(["Mango", "Zebra"], Titles("ABBA", SongOrder.Title));
        Assert.Equal(["apple"], Titles("second", SongOrder.Title));
        Assert.Equal(["Mango"], Titles("fruit", SongOrder.Artist));
        Assert.Empty(Titles("nothing", SongOrder.Title));
        // (Without a seat "playable as set up" asks nothing.)
        Assert.Equal(3, SongList.Shown(Songs, "", SongOrder.Title, true, machine, []).Count);
    }
}
