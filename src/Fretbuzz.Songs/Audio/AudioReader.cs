using System.Buffers.Binary;
using NVorbis;

namespace Fretbuzz.Songs.Audio;

/// <summary>Decoded audio, read in interleaved float frames. Not thread-safe; one consumer.</summary>
public interface IAudioReader : IDisposable
{
    int Channels { get; }
    int SampleRate { get; }
    /// <summary>Total frames (0 when unknown).</summary>
    long Frames { get; }
    long Position { get; set; }
    /// <summary>Reads up to <c>buffer.Length / Channels</c> frames; returns frames read (0 at the end).</summary>
    int Read(Span<float> buffer);
}

public static class AudioReader
{
    /// <summary>Opens a song's audio for decoding: Ogg Vorbis, Wwise .wem (converted to Ogg in memory) or WAV.</summary>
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
                    return new VorbisAudio(new MemoryStream(WemToOgg.Convert(bytes)));
                }
            }
            case "ogg" or "oga": return new VorbisAudio(stream);
            case "wav": return new WavAudio(stream);
            default:
                stream.Dispose();
                throw new NotSupportedException($"audio format \"{format}\" isn't supported");
        }
    }

    /// <summary>Decodes everything (tests, short files).</summary>
    public static float[] ReadAll(IAudioReader reader)
    {
        var result = new List<float>();
        var buffer = new float[4096 * reader.Channels];
        int n;
        while ((n = reader.Read(buffer)) > 0) result.AddRange(buffer.AsSpan(0, n * reader.Channels));
        return [.. result];
    }
}

internal sealed class VorbisAudio : IAudioReader
{
    private readonly VorbisReader _reader;

    public VorbisAudio(Stream stream)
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

/// <summary>PCM WAV: 16/24/32-bit integer or 32-bit float.</summary>
internal sealed class WavAudio : IAudioReader
{
    private readonly Stream _stream;
    private readonly long _dataStart;
    private readonly int _bytesPerSample;
    private readonly bool _float;
    private byte[] _buffer = [];

    public WavAudio(Stream stream)
    {
        _stream = stream;
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8)) throw new InvalidDataException("not a WAV file");
        Span<byte> chunk = stackalloc byte[8];
        var haveFormat = false;
        while (true)
        {
            stream.ReadExactly(chunk);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (chunk[..4].SequenceEqual("fmt "u8))
            {
                var fmt = new byte[size];
                stream.ReadExactly(fmt);
                var tag = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                Channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(2));
                SampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(4));
                var bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(14));
                if (tag == 0xFFFE && fmt.Length >= 26) tag = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(24));
                _float = tag == 3;
                _bytesPerSample = bits / 8;
                if (!(_float ? bits == 32 : tag == 1 && bits is 16 or 24 or 32) || Channels == 0) throw new NotSupportedException($"unsupported WAV format ({tag}, {bits} bits)");
                haveFormat = true;
            }
            else if (chunk[..4].SequenceEqual("data"u8))
            {
                if (!haveFormat) throw new InvalidDataException("WAV data before fmt");
                _dataStart = stream.Position;
                Frames = Math.Min(size, stream.Length - _dataStart) / (_bytesPerSample * Channels);
                return;
            }
            else stream.Seek(size + (size & 1), SeekOrigin.Current);
        }
    }

    public int Channels { get; }
    public int SampleRate { get; }
    public long Frames { get; }
    private long _position;

    public long Position
    {
        get => _position;
        set
        {
            _position = Math.Clamp(value, 0, Frames);
            _stream.Position = _dataStart + _position * _bytesPerSample * Channels;
        }
    }

    public int Read(Span<float> buffer)
    {
        var frames = (int)Math.Min(buffer.Length / Channels, Frames - _position);
        if (frames <= 0) return 0;
        var bytes = frames * Channels * _bytesPerSample;
        if (_buffer.Length < bytes) _buffer = new byte[bytes];
        _stream.ReadExactly(_buffer, 0, bytes);
        for (var i = 0; i < frames * Channels; i++)
        {
            var s = _buffer.AsSpan(i * _bytesPerSample);
            buffer[i] = _float ? BinaryPrimitives.ReadSingleLittleEndian(s)
                : _bytesPerSample switch
                {
                    2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                    3 => (s[0] | s[1] << 8 | (sbyte)s[2] << 16) / 8388608f,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                };
        }
        _position += frames;
        return frames;
    }

    public void Dispose() => _stream.Dispose();
}
