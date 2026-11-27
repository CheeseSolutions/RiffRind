using SharpJaad.AAC;
using SharpJaad.MP4;
using SharpJaad.MP4.API;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Aac;

/// <summary>
/// AAC audio in an MP4 container (.m4a, .mp4) as audio (SharpJaad). Like MP3, the whole stream is decoded when it
/// is opened and kept as 16-bit samples (about 10 MB a minute), so that seeking is exact to the frame: a chart
/// synced to the music needs that.
/// </summary>
public sealed class M4aReader : IAudioReader
{
    private readonly short[] _samples;
    private long _position;

    public M4aReader(Stream stream)
    {
        var samples = new List<short>();
        try
        {
            using (stream)
            {
                var container = new MP4Container(stream);
                var track = container.GetMovie().GetTracks().OfType<AudioTrack>().FirstOrDefault()
                            ?? throw new InvalidDataException("no audio track");
                var decoder = new Decoder(track.GetDecoderSpecificInfo());
                var buffer = new SampleBuffer();
                buffer.SetBigEndian(false);
                while (track.HasMoreFrames())
                {
                    var frame = track.ReadNextFrame();
                    if (frame is null) break;
                    decoder.DecodeFrame(frame.GetData(), buffer);
                    if (buffer.BitsPerSample != 16) throw new InvalidDataException($"{buffer.BitsPerSample}-bit AAC output");
                    // HE-AAC doubles the rate the container declares: the decoder's output says what it really is.
                    Channels = buffer.Channels;
                    SampleRate = buffer.SampleRate;
                    var bytes = buffer.Data;
                    for (var i = 0; i + 1 < bytes.Length; i += 2) samples.Add((short)(bytes[i] | bytes[i + 1] << 8));
                }
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or NullReferenceException or IndexOutOfRangeException or InvalidCastException
                                      || (e is InvalidDataException && samples.Count == 0))
        {
            // A file cut short still plays what it has.
            if (samples.Count == 0 || Channels is < 1 or > 2) throw new InvalidDataException($"not a readable M4A (AAC) stream: {e.Message}", e);
        }
        if (samples.Count == 0 || Channels is < 1 or > 2 || SampleRate <= 0) throw new InvalidDataException("not a readable M4A (AAC) stream: no mono or stereo audio in it");
        _samples = [.. samples];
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
