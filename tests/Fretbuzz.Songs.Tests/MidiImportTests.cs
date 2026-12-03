using Fretbuzz.Charts;
using Fretbuzz.Formats.All;
using Fretbuzz.Formats.Midi;
using Fretbuzz.Songs.Keyboard;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Songs.Tests;

/// <summary>Plain MIDI files as songs for a keyboard (docs/keyboard.md), from files written here.</summary>
public sealed class MidiImportTests
{
    private const int Q = 480; // ticks per quarter (Rb3Tests' writer)

    private static (long, byte[]) Program(int channel, int program) => (0, [(byte)(0xC0 | channel), (byte)program]);
    private static (long, byte[]) Tempo(long tick, int bpm)
    {
        var micros = 60_000_000 / bpm;
        return (tick, [0xFF, 0x51, 0x03, (byte)(micros >> 16), (byte)(micros >> 8), (byte)micros]);
    }
    private static (long, byte[]) Signature(long tick, int num, int denPower) => (tick, [0xFF, 0x58, 0x04, (byte)num, (byte)denPower, 24, 8]);
    private static (long, byte[]) Marker(long tick, string text) => (tick, [0xFF, 0x06, (byte)text.Length, .. System.Text.Encoding.ASCII.GetBytes(text)]);
    private static (long, byte[])[] Notes(int channel, params (long Tick, long Length, int Key, int Velocity)[] notes) =>
        [.. notes.SelectMany(n => Rb3Tests.Note(n.Tick, n.Length, n.Key, n.Velocity, channel))];

    private static Song Import(byte[] bytes, out List<string> warnings, string title = "Piece")
    {
        warnings = [];
        return MidiImporter.Import(MidiFile.Parse(bytes), title, title + ".mid", warnings);
    }

    [Fact]
    public void A_track_per_hand_becomes_one_part_with_its_hands_in_the_files_time()
    {
        // 120 BPM for a bar of 4/4, then 60 BPM in 3/4.
        var bytes = Rb3Tests.Midi(
            ("", [Tempo(0, 120), Signature(0, 4, 2), Tempo(4 * Q, 60), Signature(4 * Q, 3, 2), Marker(0, "Theme"), Marker(4 * Q, "Slow")]),
            ("Piano left", [Program(1, 0), .. Notes(1, (0, Q, 48, 70), (4 * Q, 2 * Q, 43, 50))]),
            ("Piano right", [Program(0, 0), .. Notes(0, (0, Q / 2, 72, 100), (Q, Q / 2, 76, 90), (4 * Q, Q, 79, 64))]));
        var song = Import(bytes, out var warnings);
        Assert.Empty(warnings);
        var part = Assert.IsType<KeyboardPart>(Assert.Single(song.Parts));
        Assert.Equal(("Piano", PartRole.Keys, Music.Instrument.Keyboard), (part.Name, part.Role, part.Instrument));
        Assert.Equal(
            [(0.0, 48, KeyHand.Left), (0.0, 72, KeyHand.Right), (0.5, 76, KeyHand.Right), (2.0, 43, KeyHand.Left), (2.0, 79, KeyHand.Right)],
            part.Notes.Select(n => (n.Time, n.Pitch, n.Hand)));
        Assert.Equal([0.5, 0.25, 0.25, 2.0, 1.0], part.Notes.Select(n => Math.Round(n.Length, 6)));
        Assert.Equal([70, 100, 90, 50, 64], part.Notes.Select(n => n.Velocity));

        Assert.Equal([120.0, 60.0], song.Tempos.Select(t => t.Bpm));
        Assert.Equal([(0.0, 4, 4), (2.0, 3, 4)], song.TimeSignatures.Select(s => (s.Time, s.Numerator, s.Denominator)));
        // Four beats of half a second, then beats of a second in bars of three.
        Assert.Equal([0.0, 0.5, 1.0, 1.5, 2.0, 3.0, 4.0], song.Beats.Select(b => b.Time));
        Assert.Equal([1, -1, -1, -1, 2, -1, -1], song.Beats.Select(b => b.Measure));
        Assert.Equal([("Theme", 0.0, 2.0), ("Slow", 2.0, 4.0)], song.Sections.Select(s => (s.Name, s.Start, s.End)));
        Assert.Equal("midi", song.Info.Format);
        Assert.Null(song.Audio);

        // It is a chart like any other: groups to judge, chords from notes struck together.
        var chart = ChartFactory.Make(song, part);
        Assert.Equal(5, chart.Sounds.Length);
        Assert.Equal(3, chart.Groups.Length);
    }

    private static (long, byte[]) Pedal(long tick, int channel, int value) => (tick, [(byte)(0xB0 | channel), 64, (byte)value]);

    [Fact]
    public void The_sustain_pedal_is_kept_as_spans_whichever_hands_track_writes_it()
    {
        // 120 BPM: a quarter is half a second. Down for the first bar, up, half down (still up), down again to the end.
        var bytes = Rb3Tests.Midi(
            ("Piano right", [Program(0, 0), Pedal(0, 0, 127), Pedal(4 * Q, 0, 0), Pedal(5 * Q, 0, 40), Pedal(6 * Q, 0, 64), .. Notes(0, (0, Q, 72, 80), (7 * Q, Q, 76, 80))]),
            ("Piano left", [Program(1, 0), Pedal(2 * Q, 1, 0), Pedal(3 * Q, 1, 127), .. Notes(1, (0, Q, 48, 80))]));
        var part = Assert.IsType<KeyboardPart>(Assert.Single(Import(bytes, out _).Parts));
        Assert.Equal([(0.0, 1.0), (1.5, 2.0), (3.0, 4.0)], part.Pedal.Select(p => (p.Down, p.Up)));
        // A file without a pedal has none, and no note carries a finger: MIDI has no fingering.
        Assert.All(part.Notes, n => Assert.Equal(KeyFinger.None, n.Finger));
    }

    [Fact]
    public void Two_channels_of_one_track_are_hands_too_the_higher_one_the_right()
    {
        var bytes = Rb3Tests.Midi(("Sonata", [Program(0, 1), Program(1, 1), .. Notes(0, (0, Q, 40, 80), (Q, Q, 45, 80)), .. Notes(1, (0, Q, 64, 80))]));
        bytes[9] = 0; // format 0: one track with everything
        var part = Assert.IsType<KeyboardPart>(Assert.Single(Import(bytes, out _).Parts));
        Assert.Equal([KeyHand.Left, KeyHand.Right, KeyHand.Left], part.Notes.Select(n => n.Hand));
    }

    [Fact]
    public void A_file_without_instruments_is_a_piano_piece()
    {
        var bytes = Rb3Tests.Midi(("", Notes(0, (0, Q, 60, 80), (Q, Q, 62, 80))));
        var song = Import(bytes, out var warnings, "Etude");
        Assert.Empty(warnings);
        var part = Assert.IsType<KeyboardPart>(Assert.Single(song.Parts));
        Assert.Equal(("Piano", "Etude"), (part.Name, song.Info.Title));
        Assert.All(part.Notes, n => Assert.Equal(KeyHand.None, n.Hand));
        Assert.Equal(1.0, song.Info.Length, 6); // 120 BPM when the file names no tempo
    }

    [Fact]
    public void Only_the_keyboards_of_a_band_are_taken_and_the_rest_is_named()
    {
        var bytes = Rb3Tests.Midi(
            ("Organ", [Program(0, 16), .. Notes(0, (0, Q, 60, 80))]),
            ("Strings", [Program(1, 48), .. Notes(1, (0, Q, 67, 80))]),
            ("Kit", Notes(9, (0, Q, 36, 100))),
            ("Rhodes", [Program(2, 4), .. Notes(2, (0, Q, 52, 80))]));
        var song = Import(bytes, out var warnings);
        Assert.Equal(["Organ", "Rhodes"], song.Parts.Select(p => p.Name));
        Assert.All(song.Parts, p => Assert.All(((KeyboardPart)p).Notes, n => Assert.Equal(KeyHand.None, n.Hand)));
        Assert.Contains(warnings, w => w.Contains("drums"));
        Assert.Contains(warnings, w => w.Contains("Strings"));
    }

    [Fact]
    public void A_file_without_a_keyboard_offers_every_pitched_voice()
    {
        var bytes = Rb3Tests.Midi(
            ("Violin", [Program(0, 40), .. Notes(0, (0, Q, 76, 80))]),
            ("Cello", [Program(1, 42), .. Notes(1, (0, Q, 48, 80))]),
            ("Kit", Notes(9, (0, Q, 36, 100))));
        var song = Import(bytes, out var warnings);
        Assert.Equal(["Violin", "Cello"], song.Parts.Select(p => p.Name));
        Assert.Contains(warnings, w => w.Contains("no keyboard instrument"));
    }

    [Fact]
    public void A_note_struck_again_before_it_ended_and_a_note_on_with_no_velocity_are_read_as_players_send_them()
    {
        // Note on with velocity 0 is a note off (running status); the same key struck twice ends once per stroke.
        (long, byte[])[] events = [(0, [0x90, 60, 90]), (Q, [0x90, 60, 0]), (Q, [0x90, 60, 70]), (2 * Q, [0x90, 60, 0])];
        var part = (KeyboardPart)Import(Rb3Tests.Midi(("", events)), out _).Parts[0];
        Assert.Equal([(0.0, 0.5, 90), (0.5, 0.5, 70)], part.Notes.Select(n => (n.Time, Math.Round(n.Length, 6), n.Velocity)));
    }

    [Fact]
    public void The_library_reads_midi_files_but_leaves_a_song_folders_notes_to_rock_band()
    {
        var formats = StandardFormats.Songs(() => (null, "no keys"));
        Assert.IsType<MidiFormat>(formats.FormatOf("/music/Prelude.mid"));
        Assert.IsType<MidiFormat>(formats.FormatOf("/music/Prelude.MIDI"));
        Assert.IsType<Fretbuzz.Formats.Rb3.Rb3Format>(formats.FormatOf("/music/Some Song/notes.mid"));

        var folder = Directory.CreateTempSubdirectory("fretbuzz-midi").FullName;
        try
        {
            var path = Path.Combine(folder, "Prelude.mid");
            File.WriteAllBytes(path, Rb3Tests.Midi(("", Notes(0, (0, Q, 60, 80)))));
            var warnings = new List<string>();
            var song = Assert.Single(formats.Import(path, warnings));
            var entry = SongLibrary.Summarize(path, 0, song, warnings);
            Assert.Equal(("Prelude", "midi", false), (entry.Title, entry.Format, entry.HasAudio));
            Assert.Equal((PartRole.Keys, Music.Instrument.Keyboard, 1), (entry.Parts[0].Role, entry.Parts[0].Instrument, entry.Parts[0].Notes));
            Assert.Empty(entry.Parts[0].Tuning);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Files_that_cannot_be_played_say_why()
    {
        Assert.Throws<InvalidDataException>(() => MidiFile.Parse("RIFF not midi at all"u8.ToArray()));
        var patterns = Rb3Tests.Midi(("", Notes(0, (0, Q, 60, 80))));
        patterns[9] = 2;
        Assert.Throws<NotSupportedException>(() => Import(patterns, out _));
        var song = Import(Rb3Tests.Midi(("", [Tempo(0, 100)])), out var warnings);
        Assert.Empty(song.Parts);
        Assert.Contains(warnings, w => w.Contains("no notes"));
    }
}
