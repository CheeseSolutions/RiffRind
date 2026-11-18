using Fretbuzz.Dsp;
using Fretbuzz.Formats.Vorbis;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Formats.Wem;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>Opens a song's backing audio for decoding, by its format: Ogg Vorbis, Wwise .wem (converted to Ogg in memory) or WAV.</summary>
public static class SongAudioDecoder
{
    public static IAudioReader Open(SongAudio audio) => Open(audio.Open(), audio.Format);

    public static IAudioReader Open(Stream stream, string format)
    {
        switch (format.ToLowerInvariant())
        {
            case "wem":
            {
                using (stream)
                {
                    var bytes = new byte[stream.Length];
                    stream.ReadExactly(bytes);
                    return new OggVorbisReader(new MemoryStream(WemToOgg.Convert(bytes)));
                }
            }
            case "ogg" or "oga": return new OggVorbisReader(stream);
            case "wav": return new WavReader(stream);
            default:
                stream.Dispose();
                throw new NotSupportedException($"audio format \"{format}\" isn't supported");
        }
    }
}
