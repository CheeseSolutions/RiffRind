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

    /// <summary>
    /// The album art an archive of one song carries (gfxassets/album_art/…_256.dds; the largest there is). An archive
    /// of several songs (songs.psarc) gives none yet: which picture is whose is in the manifests.
    /// </summary>
    public byte[]? Art(string path, int index)
    {
        if (keys().Keys is not { } k) return null;
        try
        {
            using var archive = PsarcArchive.Open(path, k.Psarc);
            PsarcArchive.Entry? best = null;
            var count = 0;
            foreach (var entry in archive.Entries)
            {
                if (!entry.Name.Contains("album_art/", StringComparison.OrdinalIgnoreCase) || !entry.Name.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Name.EndsWith("_256.dds", StringComparison.OrdinalIgnoreCase)) count++;
                if (best is null || entry.Length > best.Length) best = entry;
            }
            return best is not null && count <= 1 ? archive.Read(best) : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or MissingKeyException or UnauthorizedAccessException or NotSupportedException) { return null; }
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
