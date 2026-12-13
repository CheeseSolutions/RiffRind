using System.Text;

namespace S6.Latency;

/// <summary>Minimal RIFF/WAVE reader/writer: PCM 16/24/32-bit and float32, returns the first channel.</summary>
internal static class Wav
{
    public static (float[] Samples, int Rate) ReadMono(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") throw new InvalidDataException("not RIFF");
        r.ReadUInt32();
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE") throw new InvalidDataException("not WAVE");
        int format = 0, channels = 0, rate = 0, bits = 0;
        while (r.BaseStream.Position < r.BaseStream.Length)
        {
            var id = Encoding.ASCII.GetString(r.ReadBytes(4));
            var size = r.ReadUInt32();
            if (id == "fmt ")
            {
                format = r.ReadUInt16(); channels = r.ReadUInt16(); rate = (int)r.ReadUInt32();
                r.ReadUInt32(); r.ReadUInt16(); bits = r.ReadUInt16();
                if (format == 0xFFFE && size >= 40) { r.ReadBytes(8); format = r.ReadUInt16(); r.ReadBytes((int)size - 26); }
                else
                {
                    r.ReadBytes((int)size - 16);
                }
            }
            else if (id == "data")
            {
                // pw-record may write 0xFFFFFFFF as the size of a stream it was still writing.
                var bytes = size == uint.MaxValue || size > r.BaseStream.Length - r.BaseStream.Position
                    ? r.BaseStream.Length - r.BaseStream.Position : size;
                var data = r.ReadBytes((int)bytes);
                var frameBytes = channels * bits / 8;
                var n = data.Length / frameBytes;
                var s = new float[n];
                for (var i = 0; i < n; i++)
                {
                    var o = i * frameBytes;
                    s[i] = (format, bits) switch
                    {
                        (3, 32) => BitConverter.ToSingle(data, o),
                        (1, 16) => BitConverter.ToInt16(data, o) / 32768f,
                        (1, 24) => ((data[o] << 8 | data[o + 1] << 16 | data[o + 2] << 24) >> 8) / 8388608f,
                        (1, 32) => BitConverter.ToInt32(data, o) / 2147483648f,
                        _ => throw new NotSupportedException($"format {format}/{bits} bit"),
                    };
                }
                return (s, rate);
            }
            else
            {
                r.ReadBytes((int)size + (int)(size & 1));
            }
        }
        throw new InvalidDataException("no data chunk");
    }

    public static void WriteMonoFloat(string path, float[] samples, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + samples.Length * 4); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)1); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)32);
        w.Write("data"u8); w.Write(samples.Length * 4);
        foreach (var s in samples) w.Write(s);
    }
}
