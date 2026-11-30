using Fretbuzz.Audio.Files;
using Fretbuzz.Songs;

namespace Fretbuzz.Play.Playback;

public static class SongAudioExtensions
{
    /// <summary>Opens a song's backing audio for decoding, by its format.</summary>
    public static IAudioReader Open(this AudioDecoders decoders, SongAudio audio) => decoders.Open(audio.Open(), audio.Format);
}
