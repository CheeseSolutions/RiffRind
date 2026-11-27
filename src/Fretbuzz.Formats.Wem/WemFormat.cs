using Fretbuzz.Audio.Sources;
using Fretbuzz.Formats.Vorbis;

namespace Fretbuzz.Formats.Wem;

/// <summary>Wwise .wem as a decoder (<see cref="AudioDecoders"/>): rebuilt into Ogg Vorbis in memory, then decoded. Found inside songs, not picked by a user.</summary>
public static class WemFormat
{
    public static AudioFormat Audio { get; } = new(["wem"], Open, UserFiles: false);

    private static IAudioReader Open(Stream stream)
    {
        using (stream)
        {
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return new OggVorbisReader(new MemoryStream(WemToOgg.Convert(bytes)));
        }
    }
}
