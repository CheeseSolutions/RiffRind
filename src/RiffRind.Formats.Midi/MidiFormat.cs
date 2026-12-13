using RiffRind.Songs;
using RiffRind.Songs.Library;

namespace RiffRind.Formats.Midi;

/// <summary>Plain MIDI files (.mid, .midi) as songs for a keyboard. Not a song folder's notes.mid: that is a Rock Band chart.</summary>
public sealed class MidiFormat : ISongFormat
{
    public bool Accepts(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" && !string.Equals(Path.GetFileNameWithoutExtension(path), "notes", StringComparison.OrdinalIgnoreCase);

    public List<Song> Import(string path, List<string> warnings) => [MidiImporter.Import(path, warnings)];
}
