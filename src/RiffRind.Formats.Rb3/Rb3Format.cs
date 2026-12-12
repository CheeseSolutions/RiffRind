using RiffRind.Songs;
using RiffRind.Songs.Library;

namespace RiffRind.Formats.Rb3;

/// <summary>Rock Band 3 Pro Guitar/Bass charts: a song folder's notes.mid.</summary>
public sealed class Rb3Format : ISongFormat
{
    public bool Accepts(string path) => Path.GetFileName(path).ToLowerInvariant() is "notes.mid" or "notes.midi";

    public List<Song> Import(string path, List<string> warnings) => [Rb3Importer.Import(path, warnings)];
}
