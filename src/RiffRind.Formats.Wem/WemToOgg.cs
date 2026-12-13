using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace RiffRind.Formats.Wem;

/// <summary>
/// Converts Wwise RIFF/RIFX Vorbis (.wem, the audio in Rocksmith archives) to a standard Ogg Vorbis stream.
/// A C# port of ww2ogg (Adam Gashlin, BSD 3-clause; see third_party/ww2ogg): Wwise strips the Vorbis headers and
/// codebooks (replacing them with ids into a shared codebook library) and shortens audio packet headers; this
/// rebuilds them. Unlike ww2ogg it also writes correct granule positions (what revorb does afterwards).
/// </summary>
public static class WemToOgg
{
    private static byte[]? _defaultCodebooks;

    /// <summary>The aoTuV 6.03 codebook library Rocksmith 2014 audio uses.</summary>
    public static byte[] DefaultCodebooks => _defaultCodebooks ??= LoadDefaultCodebooks();

    private static byte[] LoadDefaultCodebooks()
    {
        using var s = typeof(WemToOgg).Assembly.GetManifestResourceStream("RiffRind.Formats.Wem.packed_codebooks_aoTuV_603.bin")
                      ?? throw new InvalidOperationException("codebook library resource missing");
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        return bytes;
    }

    /// <param name="codebooks">External codebook library (default: aoTuV 6.03); null with <paramref name="inlineCodebooks"/>.</param>
    /// <param name="inlineCodebooks">The setup packet carries stripped codebooks instead of library ids.</param>
    public static byte[] Convert(ReadOnlySpan<byte> wem, byte[]? codebooks = null, bool inlineCodebooks = false)
    {
        var info = WemInfo.Parse(wem);
        var library = inlineCodebooks ? null : new CodebookLibrary(codebooks ?? DefaultCodebooks);
        var ogg = new OggWriter();
        var data = wem.Slice(info.DataOffset, info.DataSize);

        // Identification header.
        var w = ogg.Packet;
        Header(w, 1);
        w.Write(0, 32);
        w.Write(info.Channels, 8);
        w.Write(info.SampleRate, 32);
        w.Write(0, 32);
        w.Write(info.AvgBytesPerSecond * 8, 32);
        w.Write(0, 32);
        w.Write(info.Blocksize0Pow, 4);
        w.Write(info.Blocksize1Pow, 4);
        w.Write(1, 1);
        ogg.FlushPage(0, last: false);

        // Comment header.
        Header(w, 3);
        var vendor = "converted from Audiokinetic Wwise by RiffRind (ww2ogg port)"u8;
        w.Write((uint)vendor.Length, 32);
        foreach (var b in vendor) w.Write(b, 8);
        w.Write(0, 32);
        w.Write(1, 1);
        ogg.FlushPage(0, last: false);

        // Setup header, rebuilt from Wwise's stripped one.
        var setupSize = ReadPacketHeader(data, info.SetupPacketOffset, info, out var setupPayload, out var setupGranule);
        if (setupGranule != 0) throw new InvalidDataException("setup packet granule != 0");
        var modeBlockflag = RebuildSetup(new BitReader(data.Slice(setupPayload, setupSize)), w, info, library, setupSize);
        ogg.FlushPage(0, last: false);
        if (setupPayload + setupSize != info.FirstAudioPacketOffset) throw new InvalidDataException("the first audio packet doesn't follow the setup packet");

        var modeBits = ILog((uint)modeBlockflag.Length - 1);
        var blocksize = new[] { 1 << info.Blocksize0Pow, 1 << info.Blocksize1Pow };
        var offset = info.FirstAudioPacketOffset;
        var prevBlockflag = false;
        long granule = 0;
        var previousSize = -1;
        while (offset < data.Length)
        {
            var size = ReadPacketHeader(data, offset, info, out var payload, out _);
            var next = payload + size;
            if (next > data.Length) throw new InvalidDataException("audio packet truncated");
            if (size == 0) { offset = next; continue; }
            var packet = data.Slice(payload, size);
            bool blockflag;
            if (info.ModPackets)
            {
                // Rebuild the packet type bit and the window flags Wwise dropped.
                var input = new BitReader(packet);
                var mode = (int)input.Read(modeBits);
                if (mode >= modeBlockflag.Length) throw new InvalidDataException("invalid mode number");
                var remainder = input.Read(8 - modeBits);
                w.Write(0, 1);
                w.Write((uint)mode, modeBits);
                blockflag = modeBlockflag[mode];
                if (blockflag)
                {
                    var nextBlockflag = false;
                    if (next < data.Length)
                    {
                        var nextSize = ReadPacketHeader(data, next, info, out var nextPayload, out _);
                        if (nextSize > 0 && nextPayload < data.Length)
                        {
                            var nextMode = (int)new BitReader(data.Slice(nextPayload, 1)).Read(modeBits);
                            nextBlockflag = nextMode < modeBlockflag.Length && modeBlockflag[nextMode];
                        }
                    }
                    w.Write(prevBlockflag ? 1u : 0, 1);
                    w.Write(nextBlockflag ? 1u : 0, 1);
                }
                w.Write(remainder, 8 - modeBits);
                for (var i = 1; i < packet.Length; i++) w.Write(packet[i], 8);
            }
            else
            {
                var input = new BitReader(packet);
                input.Read(1);
                var mode = (int)input.Read(modeBits);
                blockflag = mode < modeBlockflag.Length && modeBlockflag[mode];
                foreach (var b in packet) w.Write(b, 8);
            }
            prevBlockflag = blockflag;

            // Granule: each packet after the first completes (previous + current) / 4 samples.
            var current = blocksize[blockflag ? 1 : 0];
            if (previousSize >= 0) granule += (previousSize + current) / 4;
            previousSize = current;
            var last = next >= data.Length;
            if (last && info.SampleCount > 0) granule = info.SampleCount;
            ogg.FlushPage(granule, last);
            offset = next;
        }
        return ogg.ToArray();
    }

    private static void Header(BitWriter w, int type)
    {
        w.Write((uint)type, 8);
        foreach (var c in "vorbis"u8) w.Write(c, 8);
    }

    private static int ReadPacketHeader(ReadOnlySpan<byte> data, int offset, WemInfo info, out int payload, out uint granule)
    {
        granule = 0;
        if (offset + 2 > data.Length) throw new InvalidDataException("packet header truncated");
        int size;
        if (info.LittleEndian)
        {
            size = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
            if (!info.NoGranule) granule = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 2)..]);
        }
        else
        {
            size = BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
            if (!info.NoGranule) granule = BinaryPrimitives.ReadUInt32BigEndian(data[(offset + 2)..]);
        }
        payload = offset + (info.NoGranule ? 2 : 6);
        return size;
    }

    /// <summary>Writes the standard setup header; returns each mode's block flag.</summary>
    private static bool[] RebuildSetup(BitReader r, BitWriter w, WemInfo info, CodebookLibrary? library, int size)
    {
        Header(w, 5);
        var codebookCount = (int)r.Read(8) + 1;
        w.Write((uint)codebookCount - 1, 8);
        for (var i = 0; i < codebookCount; i++)
        {
            if (library is null)
            {
                Codebooks.Rebuild(r, w, 0);
            }
            else
            {
                var id = (int)r.Read(10);
                var book = library.Get(id) ?? throw new InvalidDataException($"invalid codebook id {id} (wrong codebook library?)");
                Codebooks.Rebuild(new BitReader(book), w, book.Length);
            }
        }

        // Time domain transforms: one placeholder.
        w.Write(0, 6);
        w.Write(0, 16);

        var floorCount = (int)r.Read(6) + 1;
        w.Write((uint)floorCount - 1, 6);
        for (var i = 0; i < floorCount; i++)
        {
            w.Write(1, 16); // always floor type 1
            var partitions = (int)Copy(r, w, 5);
            var classes = new int[partitions];
            var maxClass = 0;
            for (var j = 0; j < partitions; j++)
            {
                classes[j] = (int)Copy(r, w, 4);
                maxClass = Math.Max(maxClass, classes[j]);
            }
            var dimensions = new int[maxClass + 1];
            for (var j = 0; j <= maxClass; j++)
            {
                dimensions[j] = (int)Copy(r, w, 3) + 1;
                var subclasses = (int)Copy(r, w, 2);
                if (subclasses != 0 && Copy(r, w, 8) >= codebookCount) throw new InvalidDataException("invalid floor1 masterbook");
                for (var k = 0; k < 1 << subclasses; k++)
                    if ((int)Copy(r, w, 8) - 1 >= codebookCount) throw new InvalidDataException("invalid floor1 subclass book");
            }
            Copy(r, w, 2);
            var rangebits = (int)Copy(r, w, 4);
            for (var j = 0; j < partitions; j++)
                for (var k = 0; k < dimensions[classes[j]]; k++) Copy(r, w, rangebits);
        }

        var residueCount = (int)r.Read(6) + 1;
        w.Write((uint)residueCount - 1, 6);
        for (var i = 0; i < residueCount; i++)
        {
            var type = r.Read(2);
            if (type > 2) throw new InvalidDataException("invalid residue type");
            w.Write(type, 16);
            Copy(r, w, 24);
            Copy(r, w, 24);
            Copy(r, w, 24);
            var classifications = (int)Copy(r, w, 6) + 1;
            if (Copy(r, w, 8) >= codebookCount) throw new InvalidDataException("invalid residue classbook");
            var cascade = new uint[classifications];
            for (var j = 0; j < classifications; j++)
            {
                var low = Copy(r, w, 3);
                var high = Copy(r, w, 1) != 0 ? Copy(r, w, 5) : 0;
                cascade[j] = high * 8 + low;
            }
            for (var j = 0; j < classifications; j++)
            {
                for (var k = 0; k < 8; k++)
                    if ((cascade[j] & (1u << k)) != 0 && Copy(r, w, 8) >= codebookCount) throw new InvalidDataException("invalid residue book");
            }
        }

        var mappingCount = (int)r.Read(6) + 1;
        w.Write((uint)mappingCount - 1, 6);
        for (var i = 0; i < mappingCount; i++)
        {
            w.Write(0, 16); // mapping type 0
            var submaps = Copy(r, w, 1) != 0 ? (int)Copy(r, w, 4) + 1 : 1;
            if (Copy(r, w, 1) != 0)
            {
                var steps = (int)Copy(r, w, 8) + 1;
                var bits = ILog((uint)info.Channels - 1);
                for (var j = 0; j < steps; j++)
                {
                    var magnitude = Copy(r, w, bits);
                    var angle = Copy(r, w, bits);
                    if (angle == magnitude || magnitude >= info.Channels || angle >= info.Channels) throw new InvalidDataException("invalid coupling");
                }
            }
            if (Copy(r, w, 2) != 0) throw new InvalidDataException("mapping reserved field nonzero");
            if (submaps > 1)
            {
                for (var j = 0; j < info.Channels; j++)
                    if (Copy(r, w, 4) >= submaps) throw new InvalidDataException("mapping mux >= submaps");
            }

            for (var j = 0; j < submaps; j++)
            {
                Copy(r, w, 8);
                if (Copy(r, w, 8) >= floorCount) throw new InvalidDataException("invalid floor mapping");
                if (Copy(r, w, 8) >= residueCount) throw new InvalidDataException("invalid residue mapping");
            }
        }

        var modeCount = (int)r.Read(6) + 1;
        w.Write((uint)modeCount - 1, 6);
        var flags = new bool[modeCount];
        for (var i = 0; i < modeCount; i++)
        {
            flags[i] = Copy(r, w, 1) != 0;
            w.Write(0, 16);
            w.Write(0, 16);
            if (Copy(r, w, 8) >= mappingCount) throw new InvalidDataException("invalid mode mapping");
        }
        w.Write(1, 1); // framing
        if ((r.BitsRead + 7) / 8 != size) throw new InvalidDataException("the setup packet wasn't read exactly (wrong codebook library?)");
        return flags;
    }

    private static uint Copy(BitReader r, BitWriter w, int bits)
    {
        var v = r.Read(bits);
        w.Write(v, bits);
        return v;
    }

    internal static int ILog(uint v)
    {
        var n = 0;
        while (v != 0) { n++; v >>= 1; }
        return n;
    }
}

/// <summary>The RIFF header of a Wwise Vorbis file.</summary>
internal sealed record WemInfo
{
    public bool LittleEndian;
    public int Channels, SampleRate;
    public uint AvgBytesPerSecond, SampleCount;
    public int DataOffset, DataSize, SetupPacketOffset, FirstAudioPacketOffset;
    public int Blocksize0Pow, Blocksize1Pow;
    public bool NoGranule, ModPackets;

    public static WemInfo Parse(ReadOnlySpan<byte> f)
    {
        if (f.Length < 12) throw new InvalidDataException("not a Wwise audio file");
        var info = new WemInfo();
        if (f[..4].SequenceEqual("RIFF"u8)) info.LittleEndian = true;
        else if (!f[..4].SequenceEqual("RIFX"u8)) throw new InvalidDataException("not a Wwise audio file (missing RIFF)");
        uint U32(ReadOnlySpan<byte> s) => info.LittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        int U16(ReadOnlySpan<byte> s) => info.LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);

        var riffSize = (long)U32(f[4..]) + 8;
        if (riffSize > f.Length) throw new InvalidDataException("RIFF truncated");
        if (!f[8..12].SequenceEqual("WAVE"u8)) throw new InvalidDataException("missing WAVE");

        int fmt = -1, fmtSize = -1, vorb = -1, vorbSize = -1, data = -1, dataSize = -1;
        long chunk = 12;
        while (chunk < riffSize)
        {
            if (chunk + 8 > riffSize) throw new InvalidDataException("chunk header truncated");
            var type = f.Slice((int)chunk, 4);
            var size = (int)U32(f[((int)chunk + 4)..]);
            if (type.SequenceEqual("fmt "u8)) { fmt = (int)chunk + 8; fmtSize = size; }
            else if (type.SequenceEqual("vorb"u8)) { vorb = (int)chunk + 8; vorbSize = size; }
            else if (type.SequenceEqual("data"u8)) { data = (int)chunk + 8; dataSize = size; }
            chunk += 8L + size;
        }
        if (fmt < 0 || data < 0) throw new InvalidDataException("expected fmt and data chunks");
        if (data + (long)dataSize > f.Length) throw new InvalidDataException("data chunk truncated");
        if (vorb < 0)
        {
            if (fmtSize != 0x42) throw new InvalidDataException("expected a 0x42 fmt chunk when vorb is missing");
            vorb = fmt + 0x18; // the vorb data lives at the end of fmt
        }
        else if (fmtSize is not (0x28 or 0x18 or 0x12))
        {
            throw new InvalidDataException("bad fmt size");
        }

        if (U16(f[fmt..]) != 0xFFFF) throw new InvalidDataException("not Wwise Vorbis (codec id)");
        info.Channels = U16(f[(fmt + 2)..]);
        info.SampleRate = (int)U32(f[(fmt + 4)..]);
        info.AvgBytesPerSecond = U32(f[(fmt + 8)..]);
        if (info.Channels is < 1 or > 8 || info.SampleRate <= 0) throw new InvalidDataException("bad channel count or sample rate");

        switch (vorbSize)
        {
            case -1 or 0x2A or 0x32 or 0x34: break;
            case 0x28 or 0x2C: throw new InvalidDataException("old Wwise Vorbis (with a header triad) isn't supported");
            default: throw new InvalidDataException("bad vorb size");
        }
        info.SampleCount = U32(f[vorb..]);
        int setupAt;
        if (vorbSize is -1 or 0x2A)
        {
            info.NoGranule = true;
            var modSignal = U32(f[(vorb + 4)..]);
            info.ModPackets = modSignal is not (0x4A or 0x4B or 0x69 or 0x70);
            setupAt = vorb + 0x10;
        }
        else
        {
            setupAt = vorb + 0x18;
        }

        info.SetupPacketOffset = (int)U32(f[setupAt..]);
        info.FirstAudioPacketOffset = (int)U32(f[(setupAt + 4)..]);
        var uidAt = vorbSize is -1 or 0x2A ? vorb + 0x24 : vorb + 0x2C;
        info.Blocksize0Pow = f[uidAt + 4];
        info.Blocksize1Pow = f[uidAt + 5];
        info.DataOffset = data;
        info.DataSize = dataSize;
        return info;
    }
}

/// <summary>Wwise's packed codebook library: codebooks back to back, then a table of u32 offsets (the last is the table's own offset).</summary>
internal sealed class CodebookLibrary
{
    private readonly byte[] _data;
    private readonly int[] _offsets;

    public CodebookLibrary(byte[] file)
    {
        var table = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(file.Length - 4));
        if (table <= 0 || table >= file.Length) throw new InvalidDataException("bad codebook library");
        _offsets = new int[(file.Length - table) / 4];
        for (var i = 0; i < _offsets.Length; i++) _offsets[i] = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(table + i * 4));
        _data = file;
    }

    public int Count => _offsets.Length - 1;

    public byte[]? Get(int id) => id >= 0 && id < Count ? _data[_offsets[id].._offsets[id + 1]] : null;
}

internal static class Codebooks
{
    /// <summary>Stripped Wwise codebook → standard Vorbis codebook. <paramref name="size"/> 0: inline, don't check.</summary>
    public static void Rebuild(BitReader r, BitWriter w, int size)
    {
        var dimensions = r.Read(4);
        var entries = r.Read(14);
        w.Write(0x564342, 24);
        w.Write(dimensions, 16);
        w.Write(entries, 24);
        var ordered = r.Read(1);
        w.Write(ordered, 1);
        if (ordered != 0)
        {
            w.Write(r.Read(5), 5);
            uint current = 0;
            while (current < entries)
            {
                var bits = WemToOgg.ILog(entries - current);
                var number = r.Read(bits);
                w.Write(number, bits);
                current += number;
            }
            if (current > entries) throw new InvalidDataException("codebook entry count out of range");
        }
        else
        {
            var lengthBits = (int)r.Read(3);
            var sparse = r.Read(1);
            if (lengthBits is 0 or > 5) throw new InvalidDataException("nonsense codeword length");
            w.Write(sparse, 1);
            for (var i = 0; i < entries; i++)
            {
                var present = true;
                if (sparse != 0)
                {
                    var p = r.Read(1);
                    w.Write(p, 1);
                    present = p != 0;
                }
                if (present) w.Write(r.Read(lengthBits), 5);
            }
        }
        var lookup = r.Read(1);
        w.Write(lookup, 4);
        if (lookup == 1)
        {
            w.Write(r.Read(32), 32);
            w.Write(r.Read(32), 32);
            var valueLength = r.Read(4);
            w.Write(valueLength, 4);
            w.Write(r.Read(1), 1);
            var quantvals = QuantVals(entries, dimensions);
            for (var i = 0; i < quantvals; i++) w.Write(r.Read((int)valueLength + 1), (int)valueLength + 1);
        }
        // A library entry is exactly as long as its bits (plus one byte when they fill the last one).
        if (size != 0 && r.BitsRead / 8 + 1 != size) throw new InvalidDataException("codebook size mismatch");
    }

    public static uint QuantVals(uint entries, uint dimensions)
    {
        if (dimensions == 0) return 0;
        var bits = WemToOgg.ILog(entries);
        var vals = (long)(entries >> (int)((bits - 1) * (dimensions - 1) / dimensions));
        while (true)
        {
            long acc = 1, acc1 = 1;
            for (var i = 0; i < dimensions; i++) { acc *= vals; acc1 *= vals + 1; }
            if (acc <= entries && acc1 > entries) return (uint)vals;
            vals += acc > entries ? -1 : 1;
        }
    }
}

/// <summary>Reads bits LSB first, as Vorbis packs them.</summary>
internal sealed class BitReader(ReadOnlySpan<byte> data)
{
    private readonly byte[] _data = data.ToArray();
    public long BitsRead { get; private set; }

    public uint Read(int bits)
    {
        uint v = 0;
        for (var i = 0; i < bits; i++)
        {
            var byteIndex = (int)(BitsRead >> 3);
            if (byteIndex >= _data.Length) throw new InvalidDataException("ran out of bits");
            if ((_data[byteIndex] >> (int)(BitsRead & 7) & 1) != 0) v |= 1u << i;
            BitsRead++;
        }
        return v;
    }
}

/// <summary>Collects one packet's bits LSB first.</summary>
internal sealed class BitWriter
{
    private readonly List<byte> _bytes = [];
    private int _bits;

    public int BitCount => _bits;

    public void Write(int value, int bits) => Write(unchecked((uint)value), bits);

    public void Write(uint value, int bits)
    {
        for (var i = 0; i < bits; i++)
        {
            if ((_bits & 7) == 0) _bytes.Add(0);
            if ((value >> i & 1) != 0) _bytes[^1] |= (byte)(1 << (_bits & 7));
            _bits++;
        }
    }

    public byte[] Take()
    {
        var result = _bytes.ToArray();
        _bytes.Clear();
        _bits = 0;
        return result;
    }
}

/// <summary>Writes each packet on its own Ogg page (stream serial 1).</summary>
[SuppressMessage("Design", "CA1001", Justification = "A MemoryStream holds no resource to release.")]
internal sealed class OggWriter
{
    private readonly MemoryStream _out = new();
    private uint _sequence;
    public BitWriter Packet { get; } = new();

    public void FlushPage(long granule, bool last)
    {
        var payload = Packet.Take();
        if (payload.Length > 255 * 255) throw new InvalidDataException("packet too large for one Ogg page");
        var segments = payload.Length / 255 + 1;
        var page = new byte[27 + segments + payload.Length];
        "OggS"u8.CopyTo(page);
        page[5] = (byte)((_sequence == 0 ? 2 : 0) | (last ? 4 : 0));
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), granule);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(14), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(18), _sequence++);
        page[26] = (byte)segments;
        for (var i = 0; i < segments; i++) page[27 + i] = (byte)(i < segments - 1 ? 255 : payload.Length % 255);
        payload.CopyTo(page, 27 + segments);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(22), OggCrc.Compute(page));
        _out.Write(page);
    }

    public byte[] ToArray() => _out.ToArray();
}

internal static class OggCrc
{
    private static readonly uint[] Table = Build();

    private static uint[] Build()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var r = i << 24;
            for (var k = 0; k < 8; k++) r = (r & 0x80000000) != 0 ? r << 1 ^ 0x04C11DB7 : r << 1;
            t[i] = r;
        }
        return t;
    }

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0;
        foreach (var b in data) crc = crc << 8 ^ Table[(crc >> 24) ^ b];
        return crc;
    }
}
