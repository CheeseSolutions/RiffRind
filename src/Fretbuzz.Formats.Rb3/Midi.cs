using System.Text;
using Fretbuzz.Songs;

namespace Fretbuzz.Formats.Rb3;

/// <summary>A standard MIDI file, as much as chart formats need: note on/off, tempo, time signatures, text.</summary>
internal sealed class MidiFile
{
    public int Division { get; private init; }
    public List<MidiTrack> Tracks { get; } = [];

    public static MidiFile Parse(byte[] data)
    {
        var r = new Reader(data);
        if (r.Ascii(4) != "MThd") throw new InvalidDataException("not a MIDI file");
        var headerLength = r.U32();
        r.U16(); // format
        var count = r.U16();
        var division = r.U16();
        if ((division & 0x8000) != 0) throw new InvalidDataException("SMPTE-timed MIDI files aren't supported");
        r.Skip((int)headerLength - 6);
        var file = new MidiFile { Division = division };
        for (var t = 0; t < count && !r.End; t++)
        {
            var id = r.Ascii(4);
            var length = (int)r.U32();
            var end = r.Position + length;
            if (id != "MTrk") { r.Skip(length); continue; }
            var track = new MidiTrack();
            long tick = 0;
            byte status = 0;
            while (r.Position < end)
            {
                tick += r.VarLen();
                var b = r.Peek();
                if ((b & 0x80) != 0) { status = b; r.Skip(1); }
                else if (status == 0) throw new InvalidDataException("running status without a status byte");
                switch (status)
                {
                    case 0xFF:
                    {
                        var type = r.Byte();
                        var len = (int)r.VarLen();
                        var payload = r.Bytes(len);
                        track.Meta.Add(new MidiMeta(tick, type, payload));
                        if (type == 0x03) track.Name = Encoding.Latin1.GetString(payload);
                        status = 0;
                        break;
                    }
                    case 0xF0 or 0xF7:
                        r.Skip((int)r.VarLen());
                        status = 0;
                        break;
                    default:
                    {
                        var kind = status & 0xF0;
                        var channel = status & 0x0F;
                        var d1 = r.Byte();
                        var d2 = kind is 0xC0 or 0xD0 ? (byte)0 : r.Byte();
                        if (kind == 0x90 && d2 > 0) track.Events.Add(new MidiNote(tick, true, channel, d1, d2));
                        else if (kind == 0x80 || kind == 0x90) track.Events.Add(new MidiNote(tick, false, channel, d1, d2));
                        break;
                    }
                }
            }
            r.Seek(end);
            file.Tracks.Add(track);
        }
        return file;
    }

    private sealed class Reader(byte[] data)
    {
        public int Position;
        public bool End => Position >= data.Length;
        private void Need(int n) { if (Position + n > data.Length) throw new InvalidDataException("the MIDI file ends early"); }
        public byte Peek() { Need(1); return data[Position]; }
        public byte Byte() { Need(1); return data[Position++]; }
        public void Skip(int n) { Need(n); Position += n; }
        public void Seek(int p) => Position = Math.Min(p, data.Length);
        public byte[] Bytes(int n) { Need(n); var b = data[Position..(Position + n)]; Position += n; return b; }
        public string Ascii(int n) => Encoding.ASCII.GetString(Bytes(n));
        public uint U32() { var b = Bytes(4); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        public int U16() { var b = Bytes(2); return b[0] << 8 | b[1]; }
        public long VarLen()
        {
            long v = 0;
            for (var i = 0; i < 4; i++)
            {
                var b = Byte();
                v = v << 7 | (uint)(b & 0x7F);
                if ((b & 0x80) == 0) return v;
            }
            throw new InvalidDataException("bad variable-length number");
        }
    }
}

internal sealed class MidiTrack
{
    public string Name { get; set; } = "";
    public List<MidiNote> Events { get; } = [];
    public List<MidiMeta> Meta { get; } = [];
}

internal readonly record struct MidiNote(long Tick, bool On, int Channel, int Key, int Velocity);

internal readonly record struct MidiMeta(long Tick, byte Type, byte[] Data)
{
    public string Text => Encoding.Latin1.GetString(Data);
}

/// <summary>Ticks → seconds over the tempo track.</summary>
internal sealed class MidiClock
{
    private readonly int _division;
    private readonly List<(long Tick, double Seconds, double MicrosPerQuarter)> _points = [(0, 0, 500_000)];

    public MidiClock(MidiFile file)
    {
        _division = file.Division;
        var tempos = file.Tracks.SelectMany(t => t.Meta).Where(m => m.Type == 0x51 && m.Data.Length == 3)
            .Select(m => (m.Tick, Micros: (double)(m.Data[0] << 16 | m.Data[1] << 8 | m.Data[2]))).OrderBy(t => t.Tick);
        foreach (var (tick, micros) in tempos)
        {
            if (micros <= 0) continue;
            var seconds = Seconds(tick);
            if (_points[^1].Tick == tick) _points[^1] = (tick, seconds, micros);
            else _points.Add((tick, seconds, micros));
        }
    }

    public IEnumerable<TempoChange> Tempos => _points.Select(p => new TempoChange(p.Seconds, Math.Round(60_000_000 / p.MicrosPerQuarter, 3)));

    public double Seconds(long tick)
    {
        var p = _points[0];
        for (var i = 1; i < _points.Count && _points[i].Tick <= tick; i++) p = _points[i];
        return p.Seconds + (tick - p.Tick) * p.MicrosPerQuarter / 1e6 / _division;
    }
}
