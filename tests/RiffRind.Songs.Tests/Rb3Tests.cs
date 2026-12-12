using RiffRind.Formats.Rb3;
using RiffRind.Music;
using RiffRind.Songs.Guitar;

namespace RiffRind.Songs.Tests;

public sealed class Rb3Tests : IDisposable
{
    private const int Q = 480; // ticks per quarter
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-rb3").FullName;

    /// <summary>A tiny SMF writer: events per track as (tick, bytes), using running status for consecutive note ons.</summary>
    internal static byte[] Midi(params (string Name, (long Tick, byte[] Event)[] Events)[] tracks)
    {
        var s = new MemoryStream();
        void U32(Stream o, int v) { o.WriteByte((byte)(v >> 24)); o.WriteByte((byte)(v >> 16)); o.WriteByte((byte)(v >> 8)); o.WriteByte((byte)v); }
        void VarLen(Stream o, long v)
        {
            var bytes = new Stack<byte>();
            bytes.Push((byte)(v & 0x7F));
            while ((v >>= 7) > 0) bytes.Push((byte)(v & 0x7F | 0x80));
            foreach (var b in bytes) o.WriteByte(b);
        }
        s.Write("MThd"u8); U32(s, 6); s.Write([0, 1, 0, (byte)tracks.Length, Q >> 8, Q & 0xFF]);
        foreach (var (name, events) in tracks)
        {
            var t = new MemoryStream();
            var all = new List<(long, byte[])>();
            if (name.Length > 0) all.Add((0, [0xFF, 0x03, (byte)name.Length, .. System.Text.Encoding.ASCII.GetBytes(name)]));
            all.AddRange(events.OrderBy(e => e.Tick));
            long tick = 0;
            byte running = 0;
            foreach (var (at, e) in all)
            {
                VarLen(t, at - tick);
                tick = at;
                if (e[0] < 0xF0 && e[0] == running)
                {
                    t.Write(e, 1, e.Length - 1);
                }
                else { t.Write(e); running = e[0] < 0xF0 ? e[0] : (byte)0; }
            }
            VarLen(t, 0); t.Write([0xFF, 0x2F, 0x00]);
            s.Write("MTrk"u8); U32(s, (int)t.Length); t.Position = 0; t.CopyTo(s);
        }
        return s.ToArray();
    }

    internal static (long, byte[])[] Note(long tick, long length, int key, int velocity, int channel = 0) =>
        [(tick, [(byte)(0x90 | channel), (byte)key, (byte)velocity]), (tick + length, [(byte)(0x80 | channel), (byte)key, 0])];

    private static (long, byte[]) Text(long tick, string text) => (tick, [0xFF, 0x01, (byte)text.Length, .. System.Text.Encoding.ASCII.GetBytes(text)]);

    private string Write()
    {
        var song = Directory.CreateDirectory(Path.Combine(_dir, "Some Song")).FullName;
        File.WriteAllText(Path.Combine(song, "song.ini"), """
            [song]
            name = Pro Song
            artist = Pro Artist
            year = 2010
            charter = Somebody
            real_guitar_tuning = -2 0 0 0 0 0
            """);
        File.WriteAllBytes(Path.Combine(song, "song.ogg"), [0]);
        var tempo = new (long, byte[])[]
        {
            (0, [0xFF, 0x51, 3, 0x07, 0xA1, 0x20]),        // 120 BPM
            (0, [0xFF, 0x58, 4, 4, 2, 24, 8]),             // 4/4
            (8 * Q, [0xFF, 0x51, 3, 0x0F, 0x42, 0x40]),    // 60 BPM from bar 3
        };
        var events = new[] { Text(0, "[section intro]"), Text(4 * Q, "[section verse_1]"), Text(12 * Q, "[end]") };
        var guitar22 = new List<(long, byte[])>();
        guitar22.AddRange(Note(0, Q / 4, 96, 100));                 // low string open, short: no sustain
        guitar22.AddRange(Note(Q, Q / 4, 96, 102));                 // fret 2
        guitar22.AddRange(Note(Q, Q / 4, 102, 100));                // ...as a hammer-on
        guitar22.AddRange(Note(2 * Q, 2 * Q, 99, 105, channel: 3)); // muted, sustained
        foreach (var (lane, fret) in new[] { (96, 0), (97, 0), (98, 2) }) guitar22.AddRange(Note(4 * Q, Q, lane, 100 + fret)); // chord
        guitar22.AddRange(Note(4 * Q, 4 * Q, 108, 103));             // hand position fret 3
        guitar22.AddRange(Note(8 * Q, Q, 101, 112, channel: 5));     // harmonic at fret 12, 60 BPM part
        guitar22.AddRange(Note(0, Q, 72, 100));                      // a hard-difficulty note, ignored
        var guitar17 = Note(0, Q, 96, 105);
        var bass = Note(0, 2 * Q, 96, 103).Concat(Note(Q, Q, 101, 100)).ToArray(); // lane 101 is beyond 4 strings
        File.WriteAllBytes(Path.Combine(song, "notes.mid"), Midi(("", tempo), ("EVENTS", events), ("PART REAL_GUITAR", guitar17),
            ("PART REAL_GUITAR_22", [.. guitar22]), ("PART REAL_BASS", bass)));
        return Path.Combine(song, "notes.mid");
    }

    [Fact]
    public void Pro_guitar_and_bass_import_from_midi_and_song_ini()
    {
        var warnings = new List<string>();
        var song = Rb3Importer.Import(Write(), warnings);
        Assert.Empty(warnings);
        Assert.Equal(("Pro Song", "Pro Artist", 2010, "Somebody"), (song.Info.Title, song.Info.Artist, song.Info.Year, song.Info.Charter));
        Assert.Equal([(0.0, 120.0), (4.0, 60.0)], song.Tempos.Select(t => (t.Time, t.Bpm)));
        Assert.Equal(["Intro", "Verse 1"], song.Sections.Select(s => s.Name));
        Assert.Equal((2.0, 8.0), (song.Sections[1].Start, song.Sections[1].End));
        Assert.Equal([1, -1, -1, -1, 2], song.Beats.Take(5).Select(b => b.Measure));
        Assert.Equal(4.0, song.Beats[8].Time); // bar 3 starts at 4 s, then 1 s per beat
        Assert.Equal(5.0, song.Beats[9].Time);
        Assert.NotNull(song.Audio);

        var guitar = song.GuitarParts()[0];
        Assert.Equal(("Pro Guitar", Instrument.Guitar), (guitar.Name, guitar.Instrument));
        Assert.Equal([38, 45, 50, 55, 59, 64], guitar.Tuning);
        Assert.Equal(7, guitar.Notes.Count); // the 22-fret chart, expert only
        Assert.Equal((0.0, 0), (guitar.Notes[0].Sustain, guitar.Notes[0].Fret));
        Assert.True(guitar.Notes[1].Has(Technique.HammerOn));
        var muted = guitar.Notes[2];
        Assert.Equal((3, 5, 1.0), (muted.String, muted.Fret, muted.Sustain));
        Assert.True(muted.Has(Technique.Mute));
        var chord = Assert.Single(guitar.Chords);
        Assert.Equal(2.0, chord.Time);
        Assert.Equal([0, 0, 2, -1, -1, -1], guitar.Shapes[chord.Shape].Frets);
        var harmonic = guitar.Notes[^1];
        Assert.Equal((4.0, 5, 12), (harmonic.Time, harmonic.String, harmonic.Fret));
        Assert.True(harmonic.Has(Technique.Harmonic));
        Assert.Equal(76, guitar.Pitch(harmonic));
        Assert.Equal((2.0, 3), (guitar.HandPositions[0].Time, guitar.HandPositions[0].Fret));

        var bass = song.GuitarParts()[1];
        Assert.Equal([28, 33, 38, 43], bass.Tuning);
        Assert.Single(bass.Notes); // lane 101 is beyond the bass's four strings
        Assert.Equal(1.0, bass.Notes[0].Sustain);
    }

    [Fact]
    public void Not_midi_is_rejected()
    {
        var path = Path.Combine(_dir, "notes.mid");
        File.WriteAllText(path, "hello");
        Assert.Throws<InvalidDataException>(() => Rb3Importer.Import(path, []));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
