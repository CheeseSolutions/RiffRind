using Fretbuzz.Dsp;
using Fretbuzz.Formats.Aac;
using Fretbuzz.Formats.Mp3;
using Fretbuzz.Formats.Vorbis;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Formats.Wem;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>Opens a song's backing audio for decoding, by its format: Ogg Vorbis, Wwise .wem (converted to Ogg in memory), MP3, AAC in an MP4 container (.m4a) or WAV.</summary>
public static class SongAudioDecoder
{
    /// <summary>The file extensions of music a user can add to a chart (lower case, without the dot).</summary>
    public static IReadOnlyList<string> FileFormats { get; } = ["mp3", "m4a", "ogg", "oga", "wav"];

    public static IAudioReader Open(SongAudio audio) => Open(audio.Open(), audio.Format);

    /// <summary>Opens an audio file by its extension.</summary>
    public static IAudioReader Open(string path) => Open(File.OpenRead(path), Path.GetExtension(path).TrimStart('.'));

    /// <summary>
    /// Decodes everything into one channel (the average of the channels), for analysis and drawing.
    /// <paramref name="progress"/>: 0–1 when the length is known.
    /// </summary>
    public static (float[] Samples, int SampleRate) ReadMono(IAudioReader reader, Action<float>? progress = null, CancellationToken cancel = default)
    {
        var channels = reader.Channels;
        var result = new List<float>(reader.Frames > 0 ? (int)Math.Min(reader.Frames, int.MaxValue / 2) : 1 << 20);
        var buffer = new float[8192 * channels];
        int n;
        while ((n = reader.Read(buffer)) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            for (var i = 0; i < n; i++)
            {
                var sum = 0f;
                for (var c = 0; c < channels; c++) sum += buffer[i * channels + c];
                result.Add(sum / channels);
            }
            if (reader.Frames > 0) progress?.Invoke(Math.Min(1f, (float)result.Count / reader.Frames));
        }
        return ([.. result], reader.SampleRate);
    }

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
            case "mp3": return new Mp3Reader(stream);
            case "m4a" or "mp4": return new M4aReader(stream);
            default:
                stream.Dispose();
                throw new NotSupportedException($"audio format \"{format}\" isn't supported");
        }
    }
}
