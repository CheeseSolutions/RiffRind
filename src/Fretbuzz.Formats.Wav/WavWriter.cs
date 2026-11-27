using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Formats.Wav;

/// <summary>
/// Streams 32-bit float WAV (WAVE_FORMAT_IEEE_FLOAT with a fact chunk). The header is rewritten by
/// <see cref="Flush"/> and on dispose, so a file cut short by a crash is still readable up to the last flush.
/// Not thread-safe: one writer thread.
/// </summary>
public sealed class WavWriter : IAudioSink
{
    private const int HeaderBytes = 58; // RIFF(12) + fmt (8 + 18) + fact (8 + 4) + data header (8)
    /// <summary>RIFF sizes are 32-bit: stop well before 4 GiB.</summary>
    public const long MaxDataBytes = uint.MaxValue - 1024;

    private readonly FileStream _file;
    public int Channels { get; }
    public int SampleRate { get; }
    public long Frames { get; private set; }
    public string Path { get; }
    string IAudioSink.Name => Path;
    public bool IsFull => (Frames + 1) * Channels * sizeof(float) > MaxDataBytes;

    /// <summary>
    /// Opens sinks as new WAV files in <paramref name="folder"/> (created if needed), each named
    /// <c>&lt;prefix&gt;&lt;name&gt;.wav</c>: for a recorder that is given its sinks (<c>TakeRecorder</c>).
    /// </summary>
    public static Func<string, int, IAudioSink> InFolder(string folder, string prefix, int sampleRate) => (name, channels) =>
    {
        Directory.CreateDirectory(folder);
        return new WavWriter(System.IO.Path.Combine(folder, prefix + name + ".wav"), channels, sampleRate);
    };

    public WavWriter(string path, int channels, int sampleRate)
    {
        if (channels < 1) throw new ArgumentOutOfRangeException(nameof(channels));
        Path = path;
        Channels = channels;
        SampleRate = sampleRate;
        _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 18);
        _file.Write(Header());
    }

    /// <summary>Appends interleaved frames; returns how many fit (fewer only at the size limit).</summary>
    public int Write(ReadOnlySpan<float> interleaved)
    {
        var frames = interleaved.Length / Channels;
        var room = (MaxDataBytes / (Channels * sizeof(float))) - Frames;
        frames = (int)Math.Min(frames, Math.Max(0, room));
        _file.Write(MemoryMarshal.AsBytes(interleaved[..(frames * Channels)]));
        Frames += frames;
        return frames;
    }

    /// <summary>Writes buffered data and updates the sizes in the header.</summary>
    public void Flush()
    {
        var end = _file.Position;
        _file.Position = 0;
        _file.Write(Header());
        _file.Position = end;
        _file.Flush(flushToDisk: false);
    }

    private byte[] Header()
    {
        var h = new byte[HeaderBytes];
        var data = Frames * Channels * sizeof(float);
        var s = h.AsSpan();
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)(HeaderBytes - 8 + data));
        "WAVE"u8.CopyTo(s[8..]);
        "fmt "u8.CopyTo(s[12..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], 18);
        BinaryPrimitives.WriteUInt16LittleEndian(s[20..], 3);                       // IEEE float
        BinaryPrimitives.WriteUInt16LittleEndian(s[22..], (ushort)Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..], (uint)SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..], (uint)(SampleRate * Channels * sizeof(float)));
        BinaryPrimitives.WriteUInt16LittleEndian(s[32..], (ushort)(Channels * sizeof(float)));
        BinaryPrimitives.WriteUInt16LittleEndian(s[34..], 32);
        BinaryPrimitives.WriteUInt16LittleEndian(s[36..], 0);                       // cbSize
        "fact"u8.CopyTo(s[38..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[42..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(s[46..], (uint)Math.Min(Frames, uint.MaxValue));
        "data"u8.CopyTo(s[50..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[54..], (uint)data);
        return h;
    }

    public void Dispose()
    {
        try { Flush(); }
        finally { _file.Dispose(); }
    }
}
