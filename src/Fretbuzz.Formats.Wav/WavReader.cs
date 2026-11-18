using System.Buffers.Binary;
using Fretbuzz.Dsp;

namespace Fretbuzz.Formats.Wav;

/// <summary>
/// Streams a WAV file: PCM 16/24/32-bit or IEEE float 32/64-bit, plain or WAVE_FORMAT_EXTENSIBLE. Seekable when the
/// stream is. Throws <see cref="InvalidDataException"/> for a broken file, <see cref="NotSupportedException"/> for
/// another encoding.
/// </summary>
public sealed class WavReader : IAudioReader
{
    private readonly Stream _stream;
    private readonly long _dataStart;
    private readonly int _bytesPerSample;
    private readonly bool _float;
    private byte[] _buffer = [];
    private long _position;

    public WavReader(Stream stream)
    {
        _stream = stream;
        try
        {
            Span<byte> header = stackalloc byte[12];
            if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
                || !header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8)) throw new InvalidDataException("not a WAV file");
            Span<byte> chunk = stackalloc byte[8];
            var haveFormat = false;
            while (true)
            {
                stream.ReadExactly(chunk);
                var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
                if (chunk[..4].SequenceEqual("fmt "u8))
                {
                    if (size < 16) throw new InvalidDataException("WAV fmt chunk too short");
                    var fmt = new byte[size + (size & 1)];
                    stream.ReadExactly(fmt);
                    var tag = BinaryPrimitives.ReadUInt16LittleEndian(fmt);
                    Channels = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(2));
                    SampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(4));
                    var bits = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(14));
                    if (tag == 0xFFFE && size >= 26) tag = BinaryPrimitives.ReadUInt16LittleEndian(fmt.AsSpan(24)); // subformat GUID's first two bytes
                    _float = tag == 3;
                    _bytesPerSample = bits / 8;
                    if (Channels < 1 || SampleRate < 1) throw new InvalidDataException("WAV without channels or sample rate");
                    if (!(_float ? bits is 32 or 64 : tag == 1 && bits is 16 or 24 or 32))
                        throw new NotSupportedException($"unsupported WAV encoding (format {tag}, {bits} bits)");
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
        catch (EndOfStreamException)
        {
            stream.Dispose();
            throw new InvalidDataException("missing fmt or data chunk");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public int Channels { get; }
    public int SampleRate { get; }
    public long Frames { get; }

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
            buffer[i] = (_float, _bytesPerSample) switch
            {
                (true, 4) => BinaryPrimitives.ReadSingleLittleEndian(s),
                (true, _) => (float)BinaryPrimitives.ReadDoubleLittleEndian(s),
                (_, 2) => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                (_, 3) => (s[0] | s[1] << 8 | (sbyte)s[2] << 16) / 8388608f,
                _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
            };
        }
        _position += frames;
        return frames;
    }

    public void Dispose() => _stream.Dispose();
}

/// <summary>Whole-file WAV reads.</summary>
public static class WavFile
{
    /// <summary>Reads a WAV file mixed down to mono (see <see cref="WavReader"/> for the encodings).</summary>
    public static (float[] Samples, int SampleRate) ReadMono(string path) => ReadMono(File.OpenRead(path));

    public static (float[] Samples, int SampleRate) ReadMono(Stream stream)
    {
        using var reader = new WavReader(stream);
        var all = reader.ReadAll();
        var channels = reader.Channels;
        var mono = new float[all.Length / channels];
        for (var f = 0; f < mono.Length; f++)
        {
            double sum = 0;
            for (var c = 0; c < channels; c++) sum += all[f * channels + c];
            mono[f] = (float)(sum / channels);
        }
        return (mono, reader.SampleRate);
    }
}
