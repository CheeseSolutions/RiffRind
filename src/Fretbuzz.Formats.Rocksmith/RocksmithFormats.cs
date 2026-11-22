using Fretbuzz.Formats.Psarc;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Formats.Rocksmith;

/// <summary>Rocksmith 2014 archives (.psarc: DLC, CDLC, songs.psarc). They need the user's keys.</summary>
/// <param name="keys">The user's keys, or why there are none (asked on every import: the user may add them any time).</param>
public sealed class RocksmithPsarcFormat(Func<(RocksmithKeys? Keys, string? Error)> keys) : ISongFormat
{
    public bool Accepts(string path) => Path.GetExtension(path).Equals(".psarc", StringComparison.OrdinalIgnoreCase);

    public List<Song> Import(string path, List<string> warnings)
    {
        var (k, error) = keys();
        if (k is null) throw new SongImportBlockedException(error ?? "Rocksmith songs need the Rocksmith 2014 keys");
        try { return RocksmithImporter.Import(path, k, warnings); }
        catch (MissingKeyException e) { throw new SongImportBlockedException(e.Message); }
    }
}

/// <summary>A Rocksmith CDLC project folder: one song, one XML file per arrangement.</summary>
public sealed class RocksmithXmlFormat : ISongFormat
{
    public bool Accepts(string path) =>
        Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase) && SongFiles.XmlRoot(path) == "song";

    /// <summary>All arrangement files of the folder.</summary>
    public IReadOnlyList<string> FilesOf(string path) =>
        [.. Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, "*.xml").Where(Accepts).Order(StringComparer.Ordinal)];

    public List<Song> Import(string path, List<string> warnings)
    {
        if (RocksmithXml.ImportFolder(FilesOf(path), warnings) is not { } song) return [];
        // The words, from a vocals file next to the arrangements.
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, "*.xml").Order(StringComparer.Ordinal))
        {
            if (SongFiles.XmlRoot(file) != "vocals" || Path.GetFileNameWithoutExtension(file).EndsWith("jvocals", StringComparison.OrdinalIgnoreCase)) continue;
            try { song.Lyrics = RocksmithXml.ReadLyrics(file); }
            catch (Exception e) when (e is System.Xml.XmlException or FormatException or IOException) { warnings.Add($"{Path.GetFileName(file)}: {e.Message}"); }
            break;
        }
        return [song];
    }
}
