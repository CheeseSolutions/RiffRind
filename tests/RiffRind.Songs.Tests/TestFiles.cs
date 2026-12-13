using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using RiffRind.Formats.Psarc;
using RiffRind.Formats.Rocksmith;

namespace RiffRind.Songs.Tests;

/// <summary>
/// Builds Rocksmith files in the real layouts, encrypted with random keys made up per test run (never real keys).
/// </summary>
internal static class TestFiles
{
    public static RocksmithKeys RandomKeys() => new(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));

    /// <summary>A PSARC with the given files; blocks of <paramref name="blockSize"/>, compressed when that helps.</summary>
    [SuppressMessage("Security", "CA5351", Justification = "The PSARC format names its entries by MD5; this builds test files in that format, nothing is secured by it.")]
    public static byte[] Psarc(IReadOnlyList<(string Name, byte[] Data)> files, byte[]? key, int blockSize = 65536)
    {
        var all = new List<byte[]> { Encoding.UTF8.GetBytes(string.Join("\n", files.Select(f => f.Name))) };
        all.AddRange(files.Select(f => f.Data));
        var blockSizes = new List<int>();
        var body = new MemoryStream();
        var entries = new List<(int Block, long Length, long Offset)>();
        foreach (var data in all)
        {
            entries.Add((blockSizes.Count, data.Length, body.Position));
            for (var o = 0; o < data.Length; o += blockSize)
            {
                var chunk = data.AsSpan(o, Math.Min(blockSize, data.Length - o));
                var z = new MemoryStream();
                using (var zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true)) zs.Write(chunk);
                if (z.Length < chunk.Length) { body.Write(z.ToArray()); blockSizes.Add((int)z.Length); }
                else if (chunk.Length == blockSize) { body.Write(chunk); blockSizes.Add(0); }
                else { body.Write(chunk); blockSizes.Add(chunk.Length); }
            }
        }
        const int entrySize = 30;
        var toc = new byte[all.Count * entrySize + blockSizes.Count * 2];
        var tocLength = 32 + toc.Length;
        for (var i = 0; i < all.Count; i++)
        {
            var e = toc.AsSpan(i * entrySize);
            MD5.HashData(Encoding.UTF8.GetBytes(i == 0 ? "" : files[i - 1].Name)).CopyTo(e);
            BinaryPrimitives.WriteInt32BigEndian(e[16..], entries[i].Block);
            WriteU40(e[20..], entries[i].Length);
            WriteU40(e[25..], tocLength + entries[i].Offset);
        }
        for (var i = 0; i < blockSizes.Count; i++) BinaryPrimitives.WriteUInt16BigEndian(toc.AsSpan(all.Count * entrySize + i * 2), (ushort)blockSizes[i]);
        if (key is not null) toc = PsarcArchive.Toc(toc, key, encrypt: true);

        var file = new MemoryStream();
        var header = new byte[32];
        "PSAR"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 0x00010004);
        "zlib"u8.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), tocLength);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), entrySize);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), all.Count);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(24), blockSize);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(28), key is null ? 0 : 4);
        file.Write(header);
        file.Write(toc);
        body.Position = 0;
        body.CopyTo(file);
        return file.ToArray();
    }

    private static void WriteU40(Span<byte> b, long v)
    {
        for (var i = 4; i >= 0; i--) { b[i] = (byte)v; v >>= 8; }
    }

    /// <summary>SNG binary data (uncompressed) from the parsed form, every section in the game's layout.</summary>
    public static byte[] SngData(Sng sng)
    {
        var w = new W();
        w.Array(sng.Beats, b => { w.F(b.Time); w.I16(b.Measure); w.I16(b.Beat); w.I(b.PhraseIteration); w.I(b.Mask); });
        w.Array(sng.Phrases, p => { w.U8(p.Solo ? 1 : 0); w.U8(0); w.U8(p.Ignore ? 1 : 0); w.U8(0); w.I(p.MaxDifficulty); w.I(1); w.Text(p.Name, 32); });
        w.Array(sng.ChordTemplates, t =>
        {
            w.U(t.Mask);
            foreach (var f in Pad(t.Frets)) w.U8((byte)f);
            foreach (var f in Pad(t.Fingers)) w.U8((byte)f);
            for (var i = 0; i < 6; i++) w.I(-1);
            w.Text(t.Name, 32);
        });
        w.Array(sng.ChordNotes, c =>
        {
            foreach (var m in c.Masks) w.U(m);
            foreach (var b in c.Bends)
            {
                for (var k = 0; k < 32; k++) { var v = k < b.Length ? b[k] : default; w.F(v.Time); w.F(v.Step); w.I16(0); w.U8(0); w.U8(0); }
                w.I(b.Length);
            }
            foreach (var s in c.SlideTo) w.U8((byte)s);
            foreach (var s in c.UnpitchedSlideTo) w.U8((byte)s);
            for (var i = 0; i < 6; i++) w.I16(0);
        });
        w.I(0); // vocals
        w.Array(sng.PhraseIterations, p => { w.I(p.Phrase); w.F(p.Start); w.F(p.Next); w.I(0); w.I(0); w.I(0); });
        w.I(0); // phrase extra info
        w.I(0); // new linked difficulties
        w.I(0); // actions
        w.Array(sng.Events, e => { w.F(e.Time); w.Text(e.Name, 256); });
        w.Array(sng.Tones, t => { w.F(t.Time); w.I(t.Id); });
        w.I(0); // DNA
        w.Array(sng.Sections, s => { w.Text(s.Name, 32); w.I(1); w.F(s.Start); w.F(s.End); w.I(0); w.I(0); w.Zeros(36); });
        w.Array(sng.Levels, l =>
        {
            w.I(l.Difficulty);
            w.Array(l.Anchors, a => { w.F(a.Start); w.F(a.End); w.F(a.Start); w.F(a.End); w.U8((byte)a.Fret); w.Zeros(3); w.I(a.Width); w.I(0); });
            w.I(0); // anchor extensions
            void Fingerprint(SngFingerprint f) { w.I(f.Chord); w.F(f.Start); w.F(f.End); w.F(f.Start); w.F(f.End); }
            w.Array(l.HandShapes, Fingerprint);
            w.Array(l.Arpeggios, Fingerprint);
            w.Array(l.Notes, n =>
            {
                w.U(n.Mask); w.U(0); w.U(0); w.F(n.Time);
                w.U8((byte)n.String); w.U8((byte)n.Fret); w.U8(0); w.U8(4);
                w.I(n.Chord); w.I(n.ChordNotes); w.I(n.Phrase); w.I(n.Iteration);
                w.I16(-1); w.I16(-1); w.I16(-1); w.I16(-1); w.I16(-1);
                w.U8((byte)n.SlideTo); w.U8((byte)n.UnpitchedSlideTo); w.U8((byte)n.LeftHand); w.U8(0xFF);
                w.U8(0); w.U8(0xFF); w.U8(0xFF);
                w.I16(n.Vibrato); w.F(n.Sustain); w.F(n.MaxBend);
                w.Array(n.Bends, b => { w.F(b.Time); w.F(b.Step); w.I16(0); w.U8(0); w.U8(0); });
            });
            w.Array(new float[1], f => w.F(f));
            w.Array(new int[1], i => w.I(i));
            w.Array(new int[1], i => w.I(i));
        });
        for (var i = 0; i < 4; i++) w.D(0);
        var m = sng.Metadata;
        w.F(m.FirstBeatLength); w.F(m.StartTime); w.U8((byte)m.Capo); w.Text("6-12-20 12:00", 32); w.I16(m.Part); w.F(m.SongLength);
        w.Array(m.Tuning, t => w.I16((short)t));
        w.F(m.FirstNoteTime); w.F(m.FirstNoteTime); w.I(m.MaxDifficulty);
        return w.ToArray();
    }

    private static sbyte[] Pad(sbyte[] values) => [.. values, .. Enumerable.Repeat((sbyte)-1, Math.Max(0, 6 - values.Length))];

    [SuppressMessage("Design", "CA1001", Justification = "A MemoryStream holds no resource to release.")]
    private sealed class W
    {
        private readonly MemoryStream _s = new();
        private readonly byte[] _b = new byte[8];
        public void U8(int v) => _s.WriteByte((byte)v);
        public void I16(short v) { BinaryPrimitives.WriteInt16LittleEndian(_b, v); _s.Write(_b, 0, 2); }
        public void I(int v) { BinaryPrimitives.WriteInt32LittleEndian(_b, v); _s.Write(_b, 0, 4); }
        public void U(uint v) { BinaryPrimitives.WriteUInt32LittleEndian(_b, v); _s.Write(_b, 0, 4); }
        public void F(float v) { BinaryPrimitives.WriteSingleLittleEndian(_b, v); _s.Write(_b, 0, 4); }
        public void D(double v) { BinaryPrimitives.WriteDoubleLittleEndian(_b, v); _s.Write(_b, 0, 8); }
        public void Zeros(int n) => _s.Write(new byte[n]);
        public void Text(string s, int size)
        {
            var bytes = new byte[size];
            Encoding.UTF8.GetBytes(s).AsSpan(0, Math.Min(size - 1, Encoding.UTF8.GetByteCount(s))).CopyTo(bytes);
            _s.Write(bytes);
        }
        public void Array<T>(IReadOnlyCollection<T> items, Action<T> write) { I(items.Count); foreach (var i in items) write(i); }
        public byte[] ToArray() => _s.ToArray();
    }
}
