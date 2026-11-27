using NVorbis;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Vorbis;

/// <summary>Decodes an Ogg Vorbis stream (NVorbis). Seekable.</summary>
public sealed class OggVorbisReader : IAudioReader
{
    private readonly VorbisReader _reader;

    public OggVorbisReader(Stream stream)
    {
        try { _reader = new VorbisReader(stream, closeOnDispose: true); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or InvalidDataException or EndOfStreamException)
        {
            stream.Dispose();
            throw new InvalidDataException($"not a readable Ogg Vorbis stream: {e.Message}", e);
        }
    }

    public int Channels => _reader.Channels;
    public int SampleRate => _reader.SampleRate;
    public long Frames => _reader.TotalSamples;
    public long Position { get => _reader.SamplePosition; set => _reader.SamplePosition = value; }
    public int Read(Span<float> buffer) => _reader.ReadSamples(buffer[..(buffer.Length / Channels * Channels)]) / Channels;
    public void Dispose() => _reader.Dispose();
}
