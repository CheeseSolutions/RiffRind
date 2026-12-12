namespace RiffRind.Songs.Library;

/// <summary>
/// A song file format the library can import (implemented by the RiffRind.Formats.* projects; the app chooses which
/// ones it offers). Importers translate their format into <see cref="Song"/> and nothing else.
/// </summary>
public interface ISongFormat
{
    /// <summary>Whether <paramref name="path"/> is a file of this format (by name, or by peeking into it).</summary>
    bool Accepts(string path);

    /// <summary>
    /// The files that together make up the song(s) at <paramref name="path"/>: what a scan stamps for changes and
    /// doesn't offer again (a Rocksmith CDLC project folder holds one song in several XML files).
    /// </summary>
    IReadOnlyList<string> FilesOf(string path) => [path];

    /// <summary>
    /// Imports every song in <paramref name="path"/> (archives can hold several). Throws <see cref="InvalidDataException"/>,
    /// <see cref="NotSupportedException"/>, <see cref="IOException"/> and the like for files it can't read, and
    /// <see cref="SongImportBlockedException"/> when the user has to set something up first.
    /// </summary>
    List<Song> Import(string path, List<string> warnings);

    /// <summary>
    /// The cover of song <paramref name="index"/> of <paramref name="path"/> as the file holds it (the bytes of a
    /// PNG, JPEG or DDS picture), or null: the format has none, this song has none, or it can't be read now.
    /// Never throws for a file it can't read: a cover is an extra.
    /// </summary>
    byte[]? Art(string path, int index) => null;
}

/// <summary>Picking the format for a file from the formats the app offers.</summary>
public static class SongFormats
{
    /// <summary>The first format that accepts <paramref name="path"/>, or null.</summary>
    public static ISongFormat? FormatOf(this IReadOnlyList<ISongFormat> formats, string path)
    {
        foreach (var format in formats)
            if (format.Accepts(path)) return format;
        return null;
    }

    /// <summary>Imports every song in <paramref name="path"/> with the format that accepts it (see <see cref="ISongFormat.Import"/>).</summary>
    public static List<Song> Import(this IReadOnlyList<ISongFormat> formats, string path, List<string> warnings) =>
        (formats.FormatOf(path) ?? throw new NotSupportedException($"{Path.GetFileName(path)} isn't a song file RiffRind knows")).ImportNamed(path, warnings);

    /// <summary>
    /// Imports <paramref name="path"/> with this format, every song with a title: one whose file gives none (scores
    /// exported without their header) is called after its file ("The_Entertainer_-_Scott_Joplin.mxl": "The
    /// Entertainer - Scott Joplin"). How the library and everything else imports: a song is never nameless on a list.
    /// </summary>
    public static List<Song> ImportNamed(this ISongFormat format, string path, List<string> warnings)
    {
        var songs = format.Import(path, warnings);
        foreach (var song in songs)
            if (string.IsNullOrWhiteSpace(song.Info.Title)) song.Info = song.Info with { Title = TitleFromFile(path) };
        return songs;
    }

    /// <summary>A title made of a file's name: no folder, no extension, underscores as spaces.</summary>
    public static string TitleFromFile(string path) =>
        string.Join(' ', Path.GetFileNameWithoutExtension(path).Split(['_', ' '], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Song <paramref name="index"/> of a file as the game plays it: on the music the user added, if any (ADR 0015).
    /// The library's <see cref="SongLibrary.Open"/> for a file that isn't in a library (tools, tests).
    /// </summary>
    public static Song OpenAsPlayed(this IReadOnlyList<ISongFormat> formats, string path, int index = 0)
    {
        var songs = formats.Import(path, []);
        if (index >= songs.Count) throw new InvalidDataException($"{Path.GetFileName(path)} has {songs.Count} songs, not {index + 1}");
        return Sync.AddedAudioFile.Apply(songs[index], path, Sync.AddedAudioFile.Load(path, index));
    }
}

/// <summary>A file can't be imported until the user sets something up (e.g. Rocksmith keys). Scans retry it.</summary>
public sealed class SongImportBlockedException(string message) : Exception(message);

/// <summary>Helpers for <see cref="ISongFormat.Accepts"/>.</summary>
public static class SongFiles
{
    /// <summary>The root element of an XML file, or null if it isn't readable XML.</summary>
    public static string? XmlRoot(string path)
    {
        try
        {
            using var reader = System.Xml.XmlReader.Create(path, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });
            return reader.MoveToContent() == System.Xml.XmlNodeType.Element ? reader.LocalName : null;
        }
        catch (Exception e) when (e is System.Xml.XmlException or IOException or UnauthorizedAccessException) { return null; }
    }
}
