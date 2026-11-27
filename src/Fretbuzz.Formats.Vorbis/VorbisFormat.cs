using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Vorbis;

/// <summary>Ogg Vorbis as a decoder the app can offer (<see cref="AudioDecoders"/>).</summary>
public static class VorbisFormat
{
    public static AudioFormat Audio { get; } = new(["ogg", "oga"], stream => new OggVorbisReader(stream));
}
