using NLayer;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Mp3;

/// <summary>
/// An MP3 stream as audio (NLayer). The whole stream is decoded when it is opened and kept as 16-bit samples
/// (about 10 MB a minute): MP3 decoders seek by frames of 1152 samples and land up to 26 ms off, which a chart
/// synced to the music can't have. Seeking here is exact.
/// </summary>
public sealed class Mp3Reader : IAudioReader
{
    private readonly short[] _samples;
    private long _position;

    public Mp3Reader(Stream stream)
    {
        try
        {
            using (stream)
            using (var file = new MpegFile(stream))
            {
                Channels = file.Channels;
                SampleRate = file.SampleRate;
                if (Channels is < 1 or > 2 || SampleRate <= 0) throw new InvalidDataException("no MPEG audio frames");
                var declared = Math.Max(0, file.Length / sizeof(float));
                var samples = new List<short>((int)Math.Min(declared + 4096, int.MaxValue / 2));
                var buffer = new float[16384];
                int n;
                while ((n = file.ReadSamples(buffer.AsSpan())) > 0)
                    for (var i = 0; i < n; i++) samples.Add((short)MathF.Round(Math.Clamp(buffer[i], -1f, 1f) * short.MaxValue));
                _samples = [.. samples];
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or EndOfStreamException or NullReferenceException or IndexOutOfRangeException
                                      || (e is InvalidDataException && _samples is null))
        {
            throw new InvalidDataException($"not a readable MP3 stream: {e.Message}", e);
        }
        if (_samples.Length == 0) throw new InvalidDataException("not a readable MP3 stream: no audio in it");
    }

    public int Channels { get; }
    public int SampleRate { get; }
    public long Frames => _samples.Length / Channels;

    public long Position
    {
        get => _position;
        set => _position = Math.Clamp(value, 0, Frames);
    }

    public int Read(Span<float> buffer)
    {
        var frames = (int)Math.Min(buffer.Length / Channels, Frames - _position);
        var source = _samples.AsSpan((int)(_position * Channels), frames * Channels);
        for (var i = 0; i < source.Length; i++) buffer[i] = source[i] / (float)short.MaxValue;
        _position += frames;
        return frames;
    }

    public void Dispose() { }
}
