/// <summary>
/// A list of song files to measure over (<c>tools/fingering-sample.txt</c>, <c>tools/keys-fingering-sample.txt</c>): one
/// a line, a name in the songs folder or a path (<c>~</c> is the home folder); blank lines and lines starting with
/// <c>#</c> don't count.
/// </summary>
internal static class SampleList
{
    public const string Form = """
        A <list file> names a song a line: a file in the songs folder (FRETBUZZ_SONGS; default: Fretbuzz/Songs in the
        user's music folder) or a path (~ is the home folder). Blank lines and lines starting with # don't count.
        """;

    /// <summary>Where the user's songs are: <c>FRETBUZZ_SONGS</c>, or the game's own folder in the user's music.</summary>
    public static string SongsFolder =>
        Environment.GetEnvironmentVariable("FRETBUZZ_SONGS") is { Length: > 0 } folder ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Songs");

    /// <summary>The files of a list, as full paths.</summary>
    public static string[] Read(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return [.. File.ReadLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => Path.Combine(SongsFolder, l == "~" || l.StartsWith("~/") ? home + l[1..] : l))];
    }
}
