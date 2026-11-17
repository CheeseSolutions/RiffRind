using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Formats.GuitarPro;

/// <summary>Guitar Pro 3-7 files, and the other notation formats alphaTab reads with them (MusicXML, alphaTex).</summary>
public sealed class GuitarProFormat : ISongFormat
{
    public bool Accepts(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!AlphaTabImporter.Extensions.Contains(ext)) return false;
        return ext != ".xml" || SongFiles.XmlRoot(path) is "score-partwise" or "score-timewise";
    }

    public List<Song> Import(string path, List<string> warnings) => [AlphaTabImporter.Import(path, warnings)];
}
