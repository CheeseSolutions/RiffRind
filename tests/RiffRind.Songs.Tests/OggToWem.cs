using System.Buffers.Binary;
using RiffRind.Formats.Wem;

namespace RiffRind.Songs.Tests;

/// <summary>
/// The reverse of <see cref="WemToOgg"/> for tests: packs a standard Ogg Vorbis stream the way Wwise does (stripped
/// setup header, codebooks inline or as ids into a library built from the stream, 2-byte packet headers, optionally
/// "modified" packets without the type bit and window flags).
/// </summary>
internal static class OggToWem
{
    public sealed record Result(byte[] Wem, byte[] Library);

    public static Result Convert(byte[] ogg, bool modPackets, bool inlineCodebooks)
    {
        var packets = Demux(ogg);
        var id = packets[0];
        var channels = id[11];
        var rate = BinaryPrimitives.ReadInt32LittleEndian(id.AsSpan(12));
        var bitrate = BinaryPrimitives.ReadInt32LittleEndian(id.AsSpan(20));
        var bs0 = id[28] & 15;
        var bs1 = id[28] >> 4;

        var setup = new BitReader(packets[2]);
        for (var i = 0; i < 7; i++) setup.Read(8); // type + "vorbis"
        var stripped = new BitWriter();
        var library = new List<byte[]>();
        var modeFlags = StripSetup(setup, stripped, channels, inlineCodebooks, library);
        var setupBytes = stripped.Take();
        var modeBits = WemToOgg.ILog((uint)modeFlags.Length - 1);

        var data = new MemoryStream();
        void Packet(byte[] p)
        {
            Span<byte> size = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)p.Length);
            data.Write(size);
            data.Write(p);
        }
        Packet(setupBytes);
        var firstAudio = (int)data.Length;
        foreach (var p in packets.Skip(3))
        {
            if (!modPackets || p.Length == 0) { Packet(p); continue; }
            var r = new BitReader(p);
            r.Read(1);
            var mode = r.Read(modeBits);
            if (modeFlags[mode]) r.Read(2);
            var w = new BitWriter();
            w.Write(mode, modeBits);
            var total = p.Length * 8L;
            while (r.BitsRead < total) w.Write(r.Read(1), 1);
            Packet(w.Take());
        }
        var samples = GranuleEnd(ogg);

        var wem = new MemoryStream();
        var fmt = new byte[0x42];
        BinaryPrimitives.WriteUInt16LittleEndian(fmt, 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(2), channels);
        BinaryPrimitives.WriteInt32LittleEndian(fmt.AsSpan(4), rate);
        BinaryPrimitives.WriteInt32LittleEndian(fmt.AsSpan(8), bitrate / 8);
        BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(16), 0x42 - 0x12);
        var vorb = fmt.AsSpan(0x18);
        BinaryPrimitives.WriteUInt32LittleEndian(vorb, (uint)samples);
        BinaryPrimitives.WriteUInt32LittleEndian(vorb[4..], modPackets ? 0xD9u : 0x4Au);
        BinaryPrimitives.WriteInt32LittleEndian(vorb[0x10..], 0);
        BinaryPrimitives.WriteInt32LittleEndian(vorb[0x14..], firstAudio);
        BinaryPrimitives.WriteUInt32LittleEndian(vorb[0x24..], 0x12345678);
        vorb[0x28] = (byte)bs0;
        vorb[0x29] = (byte)bs1;
        var body = data.ToArray();
        void Chunk(string name, byte[] content)
        {
            wem.Write(System.Text.Encoding.ASCII.GetBytes(name));
            Span<byte> size = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(size, content.Length);
            wem.Write(size);
            wem.Write(content);
        }
        wem.Write("RIFF"u8);
        wem.Write(new byte[4]);
        wem.Write("WAVE"u8);
        Chunk("fmt ", fmt);
        Chunk("data", body);
        var bytes = wem.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        return new Result(bytes, Library(library));
    }

    private static byte[] Library(List<byte[]> books)
    {
        var s = new MemoryStream();
        var offsets = new List<int>();
        foreach (var b in books) { offsets.Add((int)s.Length); s.Write(b); }
        var table = (int)s.Length;
        offsets.Add(table);
        foreach (var o in offsets) { var b = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, o); s.Write(b); }
        return s.ToArray();
    }

    private static long GranuleEnd(byte[] ogg)
    {
        long granule = 0;
        for (var i = 0; i + 27 <= ogg.Length;)
        {
            granule = Math.Max(granule, BinaryPrimitives.ReadInt64LittleEndian(ogg.AsSpan(i + 6)));
            var segments = ogg[i + 26];
            var size = 0;
            for (var k = 0; k < segments; k++) size += ogg[i + 27 + k];
            i += 27 + segments + size;
        }
        return granule;
    }

    public static List<byte[]> Demux(byte[] ogg)
    {
        var packets = new List<byte[]>();
        var current = new List<byte>();
        for (var i = 0; i + 27 <= ogg.Length;)
        {
            if (!ogg.AsSpan(i, 4).SequenceEqual("OggS"u8)) throw new InvalidDataException("bad page");
            var segments = ogg[i + 26];
            var pos = i + 27 + segments;
            for (var k = 0; k < segments; k++)
            {
                var len = ogg[i + 27 + k];
                current.AddRange(ogg.AsSpan(pos, len));
                pos += len;
                if (len < 255) { packets.Add([.. current]); current.Clear(); }
            }
            i = pos;
        }
        return packets;
    }

    private static bool[] StripSetup(BitReader r, BitWriter w, int channels, bool inline, List<byte[]> library)
    {
        uint Copy(int bits) { var v = r.Read(bits); w.Write(v, bits); return v; }
        var books = (int)Copy(8) + 1;
        for (var i = 0; i < books; i++)
        {
            if (inline)
            {
                StripCodebook(r, w);
            }
            else
            {
                var book = new BitWriter();
                StripCodebook(r, book);
                // Library entries hold bits / 8 + 1 bytes: an extra zero byte when the bits fill the last byte.
                var bits = book.BitCount;
                var bytes = book.Take();
                library.Add(bits % 8 == 0 ? [.. bytes, 0] : bytes);
                w.Write((uint)i, 10);
            }
        }
        var times = (int)r.Read(6) + 1;
        for (var i = 0; i < times; i++) if (r.Read(16) != 0) throw new InvalidDataException("time domain value");
        var floors = (int)Copy(6) + 1;
        for (var i = 0; i < floors; i++)
        {
            if (r.Read(16) != 1) throw new NotSupportedException("floor 0");
            var partitions = (int)Copy(5);
            var classes = new int[partitions];
            for (var j = 0; j < partitions; j++) classes[j] = (int)Copy(4);
            var dims = new int[(classes.Length == 0 ? 0 : classes.Max()) + 1];
            for (var j = 0; j < dims.Length; j++)
            {
                dims[j] = (int)Copy(3) + 1;
                var sub = (int)Copy(2);
                if (sub != 0) Copy(8);
                for (var k = 0; k < 1 << sub; k++) Copy(8);
            }
            Copy(2);
            var range = (int)Copy(4);
            for (var j = 0; j < partitions; j++) for (var k = 0; k < dims[classes[j]]; k++) Copy(range);
        }
        var residues = (int)Copy(6) + 1;
        for (var i = 0; i < residues; i++)
        {
            w.Write(r.Read(16), 2);
            Copy(24); Copy(24); Copy(24);
            var classifications = (int)Copy(6) + 1;
            Copy(8);
            var cascade = new uint[classifications];
            for (var j = 0; j < classifications; j++)
            {
                var low = Copy(3);
                var high = Copy(1) != 0 ? Copy(5) : 0;
                cascade[j] = high * 8 + low;
            }
            foreach (var c in cascade) for (var k = 0; k < 8; k++) if ((c & 1u << k) != 0) Copy(8);
        }
        var mappings = (int)Copy(6) + 1;
        for (var i = 0; i < mappings; i++)
        {
            r.Read(16);
            var submaps = Copy(1) != 0 ? (int)Copy(4) + 1 : 1;
            if (Copy(1) != 0)
            {
                var steps = (int)Copy(8) + 1;
                var bits = WemToOgg.ILog((uint)channels - 1);
                for (var j = 0; j < steps; j++) { Copy(bits); Copy(bits); }
            }
            Copy(2);
            if (submaps > 1) for (var j = 0; j < channels; j++) Copy(4);
            for (var j = 0; j < submaps; j++) { Copy(8); Copy(8); Copy(8); }
        }
        var modes = (int)Copy(6) + 1;
        var flags = new bool[modes];
        for (var i = 0; i < modes; i++)
        {
            flags[i] = Copy(1) != 0;
            r.Read(16); r.Read(16);
            Copy(8);
        }
        return flags;
    }

    private static void StripCodebook(BitReader r, BitWriter w)
    {
        if (r.Read(24) != 0x564342) throw new InvalidDataException("codebook sync");
        var dims = r.Read(16);
        var entries = r.Read(24);
        w.Write(dims, 4);
        w.Write(entries, 14);
        var ordered = r.Read(1);
        w.Write(ordered, 1);
        if (ordered != 0)
        {
            w.Write(r.Read(5), 5);
            uint current = 0;
            while (current < entries)
            {
                var bits = WemToOgg.ILog(entries - current);
                var n = r.Read(bits);
                w.Write(n, bits);
                current += n;
            }
        }
        else
        {
            var sparse = r.Read(1);
            w.Write(5, 3);
            w.Write(sparse, 1);
            for (var i = 0; i < entries; i++)
            {
                if (sparse != 0)
                {
                    var present = r.Read(1);
                    w.Write(present, 1);
                    if (present == 0) continue;
                }
                w.Write(r.Read(5), 5);
            }
        }
        var lookup = r.Read(4);
        if (lookup > 1) throw new NotSupportedException("lookup type 2");
        w.Write(lookup, 1);
        if (lookup == 1)
        {
            w.Write(r.Read(32), 32);
            w.Write(r.Read(32), 32);
            var len = r.Read(4);
            w.Write(len, 4);
            w.Write(r.Read(1), 1);
            var q = Codebooks.QuantVals(entries, dims);
            for (var i = 0; i < q; i++) w.Write(r.Read((int)len + 1), (int)len + 1);
        }
    }
}
