using Fretbuzz.Songs.Import;
using Fretbuzz.Songs.Rocksmith;

namespace Fretbuzz.Songs.Library;

/// <summary>Picks the importer for a file. One file can hold several songs (songs.psarc).</summary>
public static class SongImporter
{
    public enum Kind { None, Psarc, RocksmithXml, AlphaTab, Rb3 }

    /// <summary>What a file is, by name and (for .xml) its root element.</summary>
    public static Kind Detect(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        var ext = Path.GetExtension(name);
        if (ext == ".psarc") return Kind.Psarc;
        if (name is "notes.mid" or "notes.midi") return Kind.Rb3;
        if (ext == ".xml") return XmlRoot(path) switch
        {
            "song" => Kind.RocksmithXml,
            "score-partwise" or "score-timewise" => Kind.AlphaTab,
            _ => Kind.None,
        };
        return AlphaTabImporter.Extensions.Contains(ext) ? Kind.AlphaTab : Kind.None;
    }

    private static string? XmlRoot(string path)
    {
        try
        {
            using var reader = System.Xml.XmlReader.Create(path, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });
            return reader.MoveToContent() == System.Xml.XmlNodeType.Element ? reader.LocalName : null;
        }
        catch (Exception e) when (e is System.Xml.XmlException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <param name="keys">Rocksmith keys; null when the user hasn't provided them (PSARC files then fail with an explanation).</param>
    public static List<Song> Import(string path, RocksmithKeys? keys, List<string> warnings, string? keysError = null)
    {
        switch (Detect(path))
        {
            case Kind.Psarc:
                if (keys is null) throw new MissingKeyException(keysError ?? "Rocksmith songs need the Rocksmith 2014 keys");
                return RocksmithImporter.Import(path, keys, warnings);
            case Kind.RocksmithXml:
                // A CDLC project folder: all arrangement files of the song together.
                var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
                var files = Directory.EnumerateFiles(folder, "*.xml").Where(f => Detect(f) == Kind.RocksmithXml);
                return RocksmithXml.ImportFolder(files, warnings) is { } song ? [song] : [];
            case Kind.AlphaTab:
                return [AlphaTabImporter.Import(path, warnings)];
            case Kind.Rb3:
                return [Rb3Importer.Import(path, warnings)];
            default:
                throw new NotSupportedException($"{Path.GetFileName(path)} isn't a song file Fretbuzz knows");
        }
    }
}
