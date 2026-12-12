using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace RiffRind.Formats.Psarc;

/// <summary>
/// A PSARC archive (Rocksmith 2014 songs and DLC, but nothing here is Rocksmith-specific). Big-endian header, a table of contents that's AES-encrypted
/// when flag 4 is set, entries split into zlib-compressed blocks. Entry 0 is the manifest: the other entries' names.
/// </summary>
public sealed class PsarcArchive : IDisposable
{
    public sealed record Entry(string Name, long Length, long Offset, int FirstBlock);

    private const int HeaderSize = 32;
    private readonly Stream _stream;
    private readonly bool _ownsStream;
    private readonly int[] _blockSizes;
    private readonly int _blockSize;
    private readonly object _lock = new();

    public IReadOnlyList<Entry> Entries { get; }

    private PsarcArchive(Stream stream, bool ownsStream, List<Entry> entries, int[] blockSizes, int blockSize)
    {
        _stream = stream;
        _ownsStream = ownsStream;
        Entries = entries;
        _blockSizes = blockSizes;
        _blockSize = blockSize;
    }

    public static PsarcArchive Open(string path, byte[]? key) => Open(File.OpenRead(path), key, ownsStream: true);

    /// <param name="key">The PSARC key; needed when the table of contents is encrypted (all Rocksmith archives).</param>
    public static PsarcArchive Open(Stream stream, byte[]? key, bool ownsStream = false)
    {
        try
        {
            Span<byte> header = stackalloc byte[HeaderSize];
            stream.Position = 0;
            stream.ReadExactly(header);
            if (!header[..4].SequenceEqual("PSAR"u8)) throw new InvalidDataException("not a PSARC archive");
            if (!header[8..12].SequenceEqual("zlib"u8)) throw new InvalidDataException($"unsupported compression \"{Encoding.ASCII.GetString(header[8..12])}\"");
            var tocLength = BinaryPrimitives.ReadInt32BigEndian(header[12..]);
            var entrySize = BinaryPrimitives.ReadInt32BigEndian(header[16..]);
            var count = BinaryPrimitives.ReadInt32BigEndian(header[20..]);
            var blockSize = BinaryPrimitives.ReadInt32BigEndian(header[24..]);
            var flags = BinaryPrimitives.ReadInt32BigEndian(header[28..]);
            if (tocLength <= HeaderSize || entrySize < 30 || count <= 0 || blockSize <= 0 || tocLength - HeaderSize < count * entrySize)
                throw new InvalidDataException("damaged PSARC header");

            var toc = new byte[tocLength - HeaderSize];
            stream.ReadExactly(toc);
            if ((flags & 4) != 0)
            {
                if (key is null) throw new MissingKeyException("this archive is encrypted");
                toc = DecryptToc(toc, key);
            }

            // Block size table: as many bytes per entry as it takes to hold the block size (2 for 64 KiB).
            var sizeBytes = blockSize <= 0x10000 ? 2 : blockSize <= 0x1000000 ? 3 : 4;
            var tableStart = count * entrySize;
            var blocks = new int[(toc.Length - tableStart) / sizeBytes];
            for (var i = 0; i < blocks.Length; i++)
            {
                var v = 0;
                for (var b = 0; b < sizeBytes; b++) v = v << 8 | toc[tableStart + i * sizeBytes + b];
                blocks[i] = v;
            }

            var raw = new List<(int Block, long Length, long Offset)>(count);
            for (var i = 0; i < count; i++)
            {
                var e = toc.AsSpan(i * entrySize, entrySize);
                // 16 bytes MD5 of the name, u32 first block, u40 length, u40 offset.
                raw.Add((BinaryPrimitives.ReadInt32BigEndian(e[16..]), ReadU40(e[20..]), ReadU40(e[25..])));
            }

            var archive = new PsarcArchive(stream, ownsStream, [], blocks, blockSize);
            var manifestEntry = new Entry("", raw[0].Length, raw[0].Offset, raw[0].Block);
            if (raw.Any(r => r.Block < 0 || r.Block >= blocks.Length && r.Length > 0 || r.Offset < 0 || r.Offset > stream.Length))
                throw new InvalidDataException(key is null ? "damaged PSARC table" : "the PSARC table doesn't decrypt (wrong \"psarc\" key?)");
            var names = Encoding.UTF8.GetString(archive.Read(manifestEntry)).Split('\n');
            if (names.Length < count - 1) throw new InvalidDataException("the PSARC manifest lists fewer files than the table");
            var entries = new List<Entry>(count - 1);
            for (var i = 1; i < count; i++) entries.Add(new Entry(names[i - 1].TrimEnd('\r'), raw[i].Length, raw[i].Offset, raw[i].Block));
            return new PsarcArchive(stream, ownsStream, entries, blocks, blockSize);
        }
        catch
        {
            if (ownsStream) stream.Dispose();
            throw;
        }
    }

    private static long ReadU40(ReadOnlySpan<byte> b) => (long)b[0] << 32 | (long)b[1] << 24 | (long)b[2] << 16 | (long)b[3] << 8 | b[4];

    public Entry? Find(string name) => Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    public byte[] Read(string name) => Read(Find(name) ?? throw new FileNotFoundException($"no \"{name}\" in the archive"));

    public byte[] Read(Entry entry)
    {
        if (entry.Length > int.MaxValue) throw new InvalidDataException("entry too large");
        var result = new byte[entry.Length];
        var written = 0;
        var block = entry.FirstBlock;
        lock (_lock)
        {
            _stream.Position = entry.Offset;
            while (written < result.Length)
            {
                if (block >= _blockSizes.Length) throw new InvalidDataException("entry runs past the block table");
                var stored = _blockSizes[block++];
                var remaining = result.Length - written;
                if (stored == 0)
                {
                    // A full, uncompressed block.
                    var full = Math.Min(_blockSize, remaining);
                    _stream.ReadExactly(result, written, full);
                    written += full;
                    continue;
                }
                var chunk = new byte[stored];
                _stream.ReadExactly(chunk);
                if (stored >= 2 && chunk[0] == 0x78 && (chunk[0] << 8 | chunk[1]) % 31 == 0 && Inflate(chunk, result.AsSpan(written)) is var inflated and > 0)
                {
                    written += inflated;
                }
                else
                {
                    // Stored as is (compression didn't help, or audio that only looks like a zlib header).
                    var raw = Math.Min(stored, remaining);
                    chunk.AsSpan(0, raw).CopyTo(result.AsSpan(written));
                    written += raw;
                }
            }
        }
        return result;
    }

    /// <summary>Inflates one block into <paramref name="output"/>; 0 when it isn't valid zlib data after all.</summary>
    private int Inflate(byte[] chunk, Span<byte> output)
    {
        try
        {
            using var z = new ZLibStream(new MemoryStream(chunk), CompressionMode.Decompress);
            var buffer = new byte[_blockSize];
            var n = 0;
            int r;
            while (n < buffer.Length && (r = z.Read(buffer, n, buffer.Length - n)) > 0) n += r;
            n = Math.Min(n, output.Length);
            buffer.AsSpan(0, n).CopyTo(output);
            return n;
        }
        catch (InvalidDataException) { return 0; }
    }

    /// <summary>Opens an entry as a stream (read into memory).</summary>
    public Stream OpenRead(Entry entry) => new MemoryStream(Read(entry), writable: false);

    public void Dispose()
    {
        if (_ownsStream) _stream.Dispose();
    }

    /// <summary>The table of contents: AES-256, CFB with 128-bit feedback, zero IV.</summary>
    internal static byte[] DecryptToc(ReadOnlySpan<byte> data, byte[] key) => Toc(data, key, encrypt: false);

    /// <summary>Encrypts a table of contents (tests build archives with it).</summary>
    internal static byte[] Toc(ReadOnlySpan<byte> data, byte[] key, bool encrypt)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        var padded = new byte[(data.Length + 15) / 16 * 16];
        data.CopyTo(padded);
        var iv = new byte[16];
        var result = encrypt ? aes.EncryptCfb(padded, iv, PaddingMode.None, 128) : aes.DecryptCfb(padded, iv, PaddingMode.None, 128);
        return result[..data.Length];
    }
}

/// <summary>A Rocksmith file needs a key the user hasn't provided.</summary>
/// <summary>The archive is encrypted and no key was given.</summary>
public sealed class MissingKeyException(string message) : Exception(message);
