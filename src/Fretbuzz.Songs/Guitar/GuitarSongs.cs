namespace Fretbuzz.Songs.Guitar;

public static class GuitarSongs
{
    /// <summary>
    /// The song's guitar and bass parts, in the song's order. Not indexed like <see cref="Song.Parts"/> once a song has
    /// other parts too: for code that only knows guitars (tools, tests), not for picking a player's part.
    /// </summary>
    public static IReadOnlyList<GuitarPart> GuitarParts(this Song song) => [.. song.Parts.OfType<GuitarPart>()];
}
