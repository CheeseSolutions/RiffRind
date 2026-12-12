using RiffRind.Songs.Library;

namespace RiffRind.AppCore;

/// <summary>What the song list is ordered by (the other is the tie-break).</summary>
public enum SongOrder { Title, Artist }

/// <summary>Which songs the list shows and in what order: the screen draws what this decides.</summary>
public static class SongList
{
    /// <summary>
    /// The songs of <paramref name="songs"/> whose title, artist or album contains <paramref name="search"/> (any
    /// case; empty: all), in <paramref name="order"/>. With <paramref name="playableAsSetUp"/> only those of which a
    /// seat's gear can play a part as it is set up now (its tuning; a keyboard plays every keyboard part); without
    /// seats that asks nothing.
    /// </summary>
    public static List<LibraryEntry> Shown(IEnumerable<LibraryEntry> songs, string search, SongOrder order, bool playableAsSetUp,
        MachineSettings machine, IReadOnlyList<Seat> seats)
    {
        var shown = new List<LibraryEntry>();
        foreach (var s in songs)
        {
            if (search.Length > 0 && !s.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                && !s.Artist.Contains(search, StringComparison.OrdinalIgnoreCase) && !s.Album.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (playableAsSetUp && seats.Count > 0 && !seats.Any(seat => s.Parts.Any(t => Instruments.Of(seat.Gear).PlaysAsSetUp(machine, seat.Gear, t)))) continue;
            shown.Add(s);
        }
        if (order == SongOrder.Artist)
        {
            shown.Sort(static (a, b) =>
        {
            var c = string.Compare(a.Artist, b.Artist, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });
        }
        else
        {
            shown.Sort(static (a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        }

        return shown;
    }
}
