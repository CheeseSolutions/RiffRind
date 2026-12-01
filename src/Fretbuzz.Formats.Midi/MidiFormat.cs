using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Formats.Midi;

/// <summary>Plain MIDI files (.mid, .midi) as songs for a keyboard. Not a song folder's notes.mid: that is a Rock Band chart.</summary>
public sealed class MidiFormat : ISongFormat
{
    public bool Accepts(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" && Path.GetFileNameWithoutExtension(path).ToLowerInvariant() != "notes";

    public List<Song> Import(string path, List<string> warnings) => [MidiImporter.Import(path, warnings)];
}
