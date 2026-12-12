using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace RiffRind.Formats.Rocksmith;

/// <summary>
/// A Rocksmith 2014 SNG arrangement: the encrypted, compressed binary chart the game plays. Layout as documented by
/// the Rocksmith modding community (Rocksmith2014.NET, MIT, used as reference). Only what RiffRind uses is kept;
/// everything else is read past.
/// </summary>
internal sealed class Sng
{
    public SngBeat[] Beats = [];
    public SngPhrase[] Phrases = [];
    public SngChordTemplate[] ChordTemplates = [];
    public SngChordNotes[] ChordNotes = [];
    public SngPhraseIteration[] PhraseIterations = [];
    public SngEvent[] Events = [];
    public SngTone[] Tones = [];
    public SngSection[] Sections = [];
    public SngVocal[] Vocals = [];
    public SngLevel[] Levels = [];
    public SngMetadata Metadata = new();

    public const uint MagicNumber = 0x4A;
    public const int SignatureSize = 56;

    /// <summary>Decrypts and decompresses an SNG file (the inverse of <see cref="Pack"/>).</summary>
    public static byte[] Unpack(ReadOnlySpan<byte> file, byte[] key)
    {
        if (file.Length < 24 + 4 || BinaryPrimitives.ReadUInt32LittleEndian(file) != MagicNumber) throw new InvalidDataException("not a Rocksmith SNG file");
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(file[4..]);
        var iv = file.Slice(8, 16);
        var end = file.Length >= 24 + SignatureSize + 4 ? file.Length - SignatureSize : file.Length;
        var payload = file[24..end].ToArray();
        RsCrypto.Ctr(payload, key, iv);
        var size = BinaryPrimitives.ReadInt32LittleEndian(payload);
        if ((flags & 1) == 0) return payload[4..];
        if (size <= 0 || size > 256 << 20 || payload.Length < 6 || payload[4] != 0x78)
            throw new InvalidDataException("the SNG file doesn't decrypt (wrong \"sngPc\"/\"sngMac\" key?)");
        var result = new byte[size];
        using var z = new ZLibStream(new MemoryStream(payload, 4, payload.Length - 4), CompressionMode.Decompress);
        z.ReadExactly(result);
        return result;
    }

    /// <summary>Compresses and encrypts SNG data (used to build test files).</summary>
    public static byte[] Pack(byte[] data, byte[] key, byte[] iv)
    {
        var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
        var payload = new byte[4 + compressed.Length];
        BinaryPrimitives.WriteInt32LittleEndian(payload, data.Length);
        compressed.ToArray().CopyTo(payload, 4);
        RsCrypto.Ctr(payload, key, iv);
        var file = new byte[24 + payload.Length + SignatureSize];
        BinaryPrimitives.WriteUInt32LittleEndian(file, MagicNumber);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 3); // compressed | encrypted
        iv.CopyTo(file, 8);
        payload.CopyTo(file, 24);
        return file;
    }

    public static Sng Parse(byte[] data)
    {
        var r = new SngReader(data);
        var sng = new Sng();
        sng.Beats = r.Array(static r => new SngBeat(r.F32(), r.I16(), r.I16(), r.I32(), r.I32()));
        sng.Phrases = r.Array(static r =>
        {
            var solo = r.U8(); r.U8(); var ignore = r.U8(); r.U8();
            var maxDifficulty = r.I32(); r.I32();
            return new SngPhrase(solo != 0, ignore != 0, maxDifficulty, r.Text(32));
        });
        sng.ChordTemplates = r.Array(static r =>
        {
            var mask = r.U32();
            var frets = r.SBytes(6);
            var fingers = r.SBytes(6);
            r.Skip(6 * 4); // MIDI notes
            return new SngChordTemplate(mask, frets, fingers, r.Text(32));
        });
        sng.ChordNotes = r.Array(static r =>
        {
            var masks = new uint[6];
            for (var i = 0; i < 6; i++) masks[i] = r.U32();
            var bends = new SngBendValue[6][];
            for (var i = 0; i < 6; i++)
            {
                var values = new SngBendValue[32];
                for (var k = 0; k < 32; k++) values[k] = ReadBend(r);
                var used = r.I32();
                bends[i] = values[..Math.Clamp(used, 0, 32)];
            }
            var slideTo = r.SBytes(6);
            var unpitched = r.SBytes(6);
            r.Skip(6 * 2); // vibrato
            return new SngChordNotes(masks, bends, slideTo, unpitched);
        });
        sng.Vocals = r.Array(static r =>
        {
            var time = r.F32();
            r.Skip(4); // the sung note
            var length = r.F32();
            return new SngVocal(time, length, r.Text(48));
        });
        if (sng.Vocals.Length > 0)
        {
            // Lyrics font: header, textures, glyph definitions.
            r.Array(static r => { r.Skip(8 * 4); return 0; });
            r.Array(static r => { r.Skip(128 + 4 + 4 + 4 + 4); return 0; });
            r.Array(static r => { r.Skip(12 + 4 * 4 + 4 * 4); return 0; });
        }
        sng.PhraseIterations = r.Array(static r =>
        {
            var phrase = r.I32(); var start = r.F32(); var next = r.F32();
            r.Skip(3 * 4);
            return new SngPhraseIteration(phrase, start, next);
        });
        r.Array(static r => { r.Skip(16); return 0; }); // phrase extra info
        r.Array(static r => { r.I32(); var n = r.I32(); r.Skip(n * 4); return 0; }); // new linked difficulties
        r.Array(static r => { r.Skip(4 + 256); return 0; }); // actions
        sng.Events = r.Array(static r => new SngEvent(r.F32(), r.Text(256)));
        sng.Tones = r.Array(static r => new SngTone(r.F32(), r.I32()));
        r.Array(static r => { r.Skip(8); return 0; }); // DNA
        sng.Sections = r.Array(static r =>
        {
            var name = r.Text(32); r.I32(); var start = r.F32(); var end = r.F32();
            r.Skip(4 + 4 + 36);
            return new SngSection(name, start, end);
        });
        sng.Levels = r.Array(static r =>
        {
            var difficulty = r.I32();
            var anchors = r.Array(static r =>
            {
                var start = r.F32(); var end = r.F32(); r.Skip(8);
                var fret = r.I8(); r.Skip(3);
                var width = r.I32(); r.I32();
                return new SngAnchor(start, end, fret, width);
            });
            r.Array(static r => { r.Skip(12); return 0; }); // anchor extensions
            var handShapes = r.Array(ReadFingerprint);
            var arpeggios = r.Array(ReadFingerprint);
            var notes = r.Array(static r =>
            {
                var mask = r.U32(); r.U32(); r.U32();
                var time = r.F32();
                var str = r.I8(); var fret = r.I8(); r.I8(); r.I8();
                var chord = r.I32(); var chordNotes = r.I32(); var phrase = r.I32(); var iteration = r.I32();
                r.Skip(2 * 2 + 2 + 2 + 2);
                var slideTo = r.I8(); var unpitched = r.I8(); var leftHand = r.I8(); r.I8();
                var pick = (sbyte)r.U8(); r.I8(); r.I8(); // pick direction, slap, pluck
                var vibrato = r.I16();
                var sustain = r.F32(); var maxBend = r.F32();
                var bends = r.Array(static r => ReadBend(r));
                return new SngNote(mask, time, str, fret, chord, chordNotes, phrase, iteration, slideTo, unpitched, leftHand, vibrato, sustain, maxBend, bends) { Pick = pick };
            });
            r.Array(static r => r.F32());
            r.Array(static r => r.I32());
            r.Array(static r => r.I32());
            return new SngLevel(difficulty, anchors, handShapes, arpeggios, notes);
        });
        var m = new SngMetadata();
        r.Skip(8 * 4); // scores
        m.FirstBeatLength = r.F32();
        m.StartTime = r.F32();
        m.Capo = r.I8();
        r.Text(32); // conversion date
        m.Part = r.I16();
        m.SongLength = r.F32();
        m.Tuning = r.Array(static r => (int)r.I16());
        m.FirstNoteTime = r.F32();
        r.F32();
        m.MaxDifficulty = r.I32();
        sng.Metadata = m;
        return sng;
    }

    private static SngBendValue ReadBend(SngReader r)
    {
        var time = r.F32(); var step = r.F32();
        r.Skip(4);
        return new SngBendValue(time, step);
    }

    private static SngFingerprint ReadFingerprint(SngReader r)
    {
        var chord = r.I32(); var start = r.F32(); var end = r.F32();
        r.Skip(8);
        return new SngFingerprint(chord, start, end);
    }
}

internal readonly record struct SngBeat(float Time, short Measure, short Beat, int PhraseIteration, int Mask);
internal readonly record struct SngPhrase(bool Solo, bool Ignore, int MaxDifficulty, string Name);
internal readonly record struct SngChordTemplate(uint Mask, sbyte[] Frets, sbyte[] Fingers, string Name);
internal readonly record struct SngBendValue(float Time, float Step);
internal readonly record struct SngChordNotes(uint[] Masks, SngBendValue[][] Bends, sbyte[] SlideTo, sbyte[] UnpitchedSlideTo);
internal readonly record struct SngPhraseIteration(int Phrase, float Start, float Next);
internal readonly record struct SngEvent(float Time, string Name);
internal readonly record struct SngTone(float Time, int Id);
internal readonly record struct SngSection(string Name, float Start, float End);
internal readonly record struct SngAnchor(float Start, float End, sbyte Fret, int Width);
internal readonly record struct SngFingerprint(int Chord, float Start, float End);
internal readonly record struct SngNote(uint Mask, float Time, sbyte String, sbyte Fret, int Chord, int ChordNotes, int Phrase, int Iteration,
    sbyte SlideTo, sbyte UnpitchedSlideTo, sbyte LeftHand, short Vibrato, float Sustain, float MaxBend, SngBendValue[] Bends)
{
    /// <summary>The pick's direction: 1 up; 0 is both "down" and "not said" (every note has it), −1 nothing.</summary>
    public sbyte Pick { get; init; } = -1;
}
internal sealed record SngLevel(int Difficulty, SngAnchor[] Anchors, SngFingerprint[] HandShapes, SngFingerprint[] Arpeggios, SngNote[] Notes);

internal readonly record struct SngVocal(float Time, float Length, string Lyric);

internal sealed class SngMetadata
{
    public float FirstBeatLength, StartTime, SongLength, FirstNoteTime;
    public sbyte Capo;
    public short Part;
    public int[] Tuning = [];
    public int MaxDifficulty;
}

/// <summary>SNG note mask bits.</summary>
internal static class SngMask
{
    public const uint Chord = 0x02, Open = 0x04, FretHandMute = 0x08, Tremolo = 0x10, Harmonic = 0x20, PalmMute = 0x40,
        Slap = 0x80, Pluck = 0x100, HammerOn = 0x200, PullOff = 0x400, Slide = 0x800, Bend = 0x1000, Sustain = 0x2000,
        Tap = 0x4000, PinchHarmonic = 0x8000, Vibrato = 0x10000, Mute = 0x20000, Ignore = 0x40000, LeftHand = 0x80000,
        RightHand = 0x100000, HighDensity = 0x200000, UnpitchedSlide = 0x400000, Single = 0x800000, ChordNotes = 0x1000000,
        DoubleStop = 0x2000000, Accent = 0x4000000, Parent = 0x8000000, Child = 0x10000000, Arpeggio = 0x20000000, Strum = 0x80000000;

    /// <summary>Chord template mask: an arpeggio shape.</summary>
    public const uint TemplateArpeggio = 1;
}

/// <summary>Little-endian reader with bounds checks that turn into a clear error.</summary>
internal sealed class SngReader(byte[] data)
{
    private readonly byte[] _data = data;
    private int _pos;

    private ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || _pos + n > _data.Length) throw new InvalidDataException($"the SNG data ends early (at byte {_pos}, wanted {n} more)");
        var s = _data.AsSpan(_pos, n);
        _pos += n;
        return s;
    }

    public void Skip(int n) => Take(n);
    public byte U8() => Take(1)[0];
    public sbyte I8() => (sbyte)Take(1)[0];
    public short I16() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
    public int I32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
    public sbyte[] SBytes(int n) => [.. Take(n).ToArray().Select(b => (sbyte)b)];

    public string Text(int n)
    {
        var s = Take(n);
        var end = s.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? s : s[..end]);
    }



    public T[] Array<T>(Func<SngReader, T> read)
    {
        var count = I32();
        if (count < 0 || count > (_data.Length - _pos)) throw new InvalidDataException($"implausible SNG item count {count} at byte {_pos - 4}");
        var items = new T[count];
        for (var i = 0; i < count; i++) items[i] = read(this);
        return items;
    }
}
