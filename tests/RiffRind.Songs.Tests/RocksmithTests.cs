using System.Text;
using System.Xml.Linq;
using RiffRind.Formats.Psarc;
using RiffRind.Formats.Rocksmith;
using RiffRind.Music;
using RiffRind.Songs.Guitar;

namespace RiffRind.Songs.Tests;

public sealed class RocksmithTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-songs").FullName;
    private readonly RocksmithKeys _keys = TestFiles.RandomKeys();
    /// <summary>Where <see cref="Dlc"/> writes (another test's folder).</summary>
    internal string? Folder { get; set; }

    private static (Sng Sng, RsArrangementInfo Info, SongInfo Song) FromXml(string xml) => RocksmithXml.Read(XDocument.Parse(xml).Root!);

    private static GuitarPart TrackOf(string xml)
    {
        var (sng, info, _) = FromXml(xml);
        return RocksmithConvert.ToPart(sng, info);
    }

    [Fact]
    public void Xml_arrangement_converts_to_the_full_chart_and_levels()
    {
        var path = Path.Combine(_dir, "test_lead.xml");
        File.WriteAllText(path, Charts.DropDLead);
        var song = RocksmithXml.Import(path)!;
        Assert.Equal(("Test Song", "Test Artist", "Test Album", 2026), (song.Info.Title, song.Info.Artist, song.Info.Album, song.Info.Year));
        Assert.Equal(12, song.Beats.Count);
        Assert.Equal([1, -1, -1, -1, 2], song.Beats.Take(5).Select(b => b.Measure));
        Assert.Equal(120, Assert.Single(song.Tempos).Bpm);
        Assert.Equal((4, 4), (song.TimeSignatures[0].Numerator, song.TimeSignatures[0].Denominator));
        Assert.Equal(["Intro", "Solo"], song.Sections.Select(s => s.Name));
        Assert.Equal(2, song.Sections[0].End);

        var track = Assert.Single(song.GuitarParts());
        Assert.Equal((PartRole.Lead, Instrument.Guitar), (track.Role, track.Instrument));
        Assert.Equal([38, 45, 50, 55, 59, 64], track.Tuning); // drop D
        Assert.Equal(2, track.Levels.Count);
        Assert.Equal([2, 6], track.Levels.Select(l => l.Count)); // level 1: four notes and a two-note chord

        // Riff (max level 0): only the level-0 note. Solo (max level 1): the level-1 notes and the chord.
        Assert.Equal([0.5, 2.5, 3.0, 4.0, 4.0], track.Notes.Select(n => n.Time));
        Assert.True(track.Notes[0].Has(Technique.PalmMute));
        var bend = track.Notes[1];
        Assert.Equal(2, bend.MaxBend);  // a full step
        Assert.Equal([1.0, 2.0], bend.Bend!.Select(b => b.Semitones));
        Assert.True(bend.Has(Technique.Vibrato));
        Assert.Equal(62, track.Pitch(bend));
        Assert.Equal((7, 1), (track.Notes[2].SlideTo, track.Notes[2].Finger));

        var chord = Assert.Single(track.Chords);
        Assert.Equal(("D5", 0), (track.Shapes[chord.Shape].Name, chord.Shape));
        var chordNotes = track.Notes.Where(n => n.Chord == 0).ToList();
        Assert.Equal([0, 1], chordNotes.Select(n => n.String));
        Assert.All(chordNotes, n => Assert.True(n.Chord >= 0));
        Assert.True(chordNotes[1].Has(Technique.Harmonic));
        Assert.Equal(0.5, chordNotes[0].Sustain);
        Assert.True(track.Shapes[1].IsArpeggio);

        Assert.Equal([1, 5, 1], track.HandPositions.Select(h => h.Fret));
        Assert.Equal(4.0, Assert.Single(track.ShapeSpans).Start);
        Assert.Equal(["riff", "solo"], track.Phrases.Select(p => p.Name));
        Assert.True(track.Phrases[1].IsSolo);
        Assert.Equal("Dist", Assert.Single(track.Tones).Name);
        Assert.Equal("Clean", track.BaseTone);
        Assert.Equal(["Clean", "Dist"], track.ToneNames);
    }

    [Fact]
    public void Sng_binary_round_trips_to_the_same_track()
    {
        var (sng, info, _) = FromXml(Charts.DropDLead);
        var expected = RocksmithConvert.ToPart(sng, info);
        var packed = Sng.Pack(TestFiles.SngData(sng), _keys.SngPc!, new byte[16] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 0xFF });
        var parsed = Sng.Parse(Sng.Unpack(packed, _keys.SngPc!));
        var actual = RocksmithConvert.ToPart(parsed, info);
        Assert.Equal(expected.Notes.Count, actual.Notes.Count);
        for (var i = 0; i < expected.Notes.Count; i++)
        {
            var (e, a) = (expected.Notes[i], actual.Notes[i]);
            Assert.Equal((e.Time, e.String, e.Fret, e.Techniques, e.SlideTo, e.Finger, e.Chord), (a.Time, a.String, a.Fret, a.Techniques, a.SlideTo, a.Finger, a.Chord));
            Assert.Equal(e.Sustain, a.Sustain, 5);
            Assert.Equal(e.Bend?.Select(b => b.Semitones), a.Bend?.Select(b => b.Semitones));
        }
        Assert.Equal(expected.Chords, actual.Chords);
        Assert.Equal(expected.HandPositions.Select(h => h.Fret), actual.HandPositions.Select(h => h.Fret));
        Assert.Equal(expected.Phrases.Select(p => (p.Name, p.MaxLevel)), actual.Phrases.Select(p => (p.Name, p.MaxLevel)));
        Assert.Equal(parsed.Metadata.Tuning, sng.Metadata.Tuning);
    }

    [Fact]
    public void Wrong_sng_key_is_reported_as_such()
    {
        var (sng, _, _) = FromXml(Charts.DropDLead);
        var packed = Sng.Pack(TestFiles.SngData(sng), _keys.SngPc!, new byte[16]);
        var e = Assert.Throws<InvalidDataException>(() => Sng.Unpack(packed, TestFiles.RandomKeys().SngPc!));
        Assert.Contains("key", e.Message);
    }

    internal string Dlc(RocksmithKeys keys, bool withBass = true, int blockSize = 65536, SngSection[]? bassSections = null)
    {
        var (sng, _, _) = FromXml(Charts.DropDLead);
        var (bassSng, _, _) = FromXml(Charts.DropDLead);
        if (bassSections is not null) bassSng.Sections = bassSections;
        var manifest = """
            {"Entries":{"ABC":{"Attributes":{"ArrangementName":"Lead","SongName":"Packed Song","ArtistName":"Packer","AlbumName":"Disc",
             "SongYear":1999,"SongLength":6.0,"SongKey":"PackedSong","CapoFret":0,"CentOffset":0,
             "Tuning":{"string0":-2,"string1":0,"string2":0,"string3":0,"string4":0,"string5":0},
             "ArrangementProperties":{"represent":1,"bonusArr":0,"pathLead":1,"pathRhythm":0,"pathBass":0},
             "Tone_A":"Clean","Tone_B":"Crunch"}}}}
            """;
        var bassManifest = manifest.Replace("\"Lead\"", "\"Bass\"").Replace("\"pathLead\":1", "\"pathLead\":0").Replace("\"pathBass\":0", "\"pathBass\":1")
            .Replace("\"string0\":-2", "\"string0\":0");
        var files = new List<(string, byte[])>();
        // The archive lists the bass first (as Hurricane's does); the song's sections must still be the lead's.
        if (withBass)
        {
            files.Add(("manifests/songs_dlc_packedsong/packedsong_bass.json", Encoding.UTF8.GetBytes(bassManifest)));
            files.Add(("songs/bin/generic/packedsong_bass.sng", Sng.Pack(TestFiles.SngData(bassSng), keys.SngPc!, new byte[16])));
        }
        files.AddRange(
        [
            ("manifests/songs_dlc_packedsong/packedsong_lead.json", Encoding.UTF8.GetBytes(manifest)),
            ("songs/bin/generic/packedsong_lead.sng", Sng.Pack(TestFiles.SngData(sng), keys.SngPc!, new byte[16])),
            ("songs/bin/generic/packedsong_vocals.sng", [1, 2, 3]),
            ("audio/windows/123.wem", new byte[300_000]),
            ("audio/windows/456.wem", new byte[100]),
        ]);
        var path = Path.Combine(Folder ?? _dir, $"packed_{Guid.NewGuid():N}_p.psarc");
        File.WriteAllBytes(path, TestFiles.Psarc(files, keys.Psarc, blockSize));
        return path;
    }

    [Fact]
    public void Each_arrangement_keeps_its_own_sections_and_the_song_has_the_leads()
    {
        var song = Assert.Single(RocksmithImporter.Import(Dlc(_keys, bassSections: [new SngSection("noguitar", 0, 6)]), _keys, []));
        var (lead, bass) = (song.GuitarParts()[0], song.GuitarParts()[1]);
        Assert.Equal(["Intro", "Solo"], song.Sections.Select(s => s.Name));
        Assert.Null(lead.Sections);
        Assert.Equal(["No guitar"], bass.Sections!.Select(s => s.Name));
        Assert.Same(song.Sections, song.SectionsOf(lead));
        Assert.Equal("No guitar", new RiffRind.Charts.Guitar.GuitarChart(song, bass).Sections[0].Name);

        // The same sections everywhere: no part keeps a copy.
        var same = Assert.Single(RocksmithImporter.Import(Dlc(_keys), _keys, []));
        Assert.All(same.GuitarParts(), t => Assert.Null(t.Sections));
    }

    [Fact]
    public void Psarc_dlc_imports_with_manifest_metadata_and_audio()
    {
        var warnings = new List<string>();
        var song = Assert.Single(RocksmithImporter.Import(Dlc(_keys), _keys, warnings));
        Assert.Empty(warnings);
        Assert.Equal(("Packed Song", "Packer", 1999, "rocksmith"), (song.Info.Title, song.Info.Artist, song.Info.Year, song.Info.Format));
        Assert.Equal(["Lead", "Bass"], song.GuitarParts().Select(t => t.Name));
        var bass = song.GuitarParts()[1];
        Assert.Equal((Instrument.Bass, PartRole.Bass), (bass.Instrument, bass.Role));
        Assert.Equal([28, 33, 38, 43], bass.Tuning);
        Assert.Equal("Crunch", song.GuitarParts()[0].Tones[0].Name);
        Assert.Equal("wem", song.Audio!.Format);
        using var audio = song.Audio.Open();
        Assert.Equal(300_000, audio.Length); // the full song, not the preview
    }

    [Fact]
    public void Psarc_reads_entries_across_compressed_stored_and_full_blocks()
    {
        var random = new Random(3);
        var noise = new byte[10_000];
        random.NextBytes(noise);
        var text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("hello rocksmith ", 2000)));
        var path = Path.Combine(_dir, "blocks.psarc");
        File.WriteAllBytes(path, TestFiles.Psarc([("a/noise.bin", noise), ("b/text.txt", text), ("c/empty", [])], _keys.Psarc, blockSize: 4096));
        using var archive = PsarcArchive.Open(path, _keys.Psarc);
        Assert.Equal(["a/noise.bin", "b/text.txt", "c/empty"], archive.Entries.Select(e => e.Name));
        Assert.Equal(noise, archive.Read("a/noise.bin"));
        Assert.Equal(text, archive.Read("B/TEXT.TXT"));
        Assert.Empty(archive.Read("c/empty"));
    }

    [Fact]
    public void Psarc_stored_block_that_looks_like_zlib_is_read_raw()
    {
        // Uncompressed audio can start with 0x78 0xDA: the reader must fall back to the raw bytes.
        var fake = new byte[3000];
        new Random(7).NextBytes(fake);
        fake[0] = 0x78;
        fake[1] = 0xDA;
        var path = Path.Combine(_dir, "fake.psarc");
        File.WriteAllBytes(path, TestFiles.Psarc([("audio/windows/1.wem", fake)], _keys.Psarc, blockSize: 4096));
        using var archive = PsarcArchive.Open(path, _keys.Psarc);
        Assert.Equal(fake, archive.Read("audio/windows/1.wem"));
    }

    [Fact]
    public void Missing_and_wrong_keys_give_clear_errors()
    {
        var path = Dlc(_keys, withBass: false);
        Assert.Throws<MissingKeyException>(() => PsarcArchive.Open(path, null));
        var wrong = TestFiles.RandomKeys();
        var e = Assert.ThrowsAny<Exception>(() => RocksmithImporter.Import(path, wrong, []));
        Assert.True(e is InvalidDataException, e.ToString());
        Assert.Contains("key", e.Message);

        var noSng = _keys with { SngPc = null };
        var warnings = new List<string>();
        Assert.Empty(RocksmithImporter.Import(path, noSng, warnings));
        Assert.Contains("sngPc", Assert.Single(warnings));
    }

    [Fact]
    public void Key_file_is_validated()
    {
        var path = Path.Combine(_dir, "keys.json");
        Assert.Null(RocksmithKeys.Load(path, out var error));
        Assert.Contains("Rocksmith 2014 keys", error);
        File.WriteAllText(path, """{"psarc": "00ff"}""");
        Assert.Null(RocksmithKeys.Load(path, out error));
        Assert.Contains("expected 32", error);
        File.WriteAllText(path, $$"""{"psarc": "{{new string('a', 64)}}", "sngPc": "{{new string('B', 64)}}"}""");
        var keys = RocksmithKeys.Load(path, out error)!;
        Assert.Null(error);
        Assert.Equal(0xBB, keys.SngPc![0]);
        Assert.Null(keys.SngMac);
    }

    [Fact]
    public void A_key_file_is_taken_in_only_when_it_reads_as_keys()
    {
        var from = Path.Combine(_dir, "mine.json");
        var to = Path.Combine(_dir, "config", "RiffRind", "rocksmith-keys.json");
        File.WriteAllText(from, """{"psarc": "00ff"}""");
        Assert.Null(RocksmithKeys.Install(from, to, out var error));
        Assert.Contains("expected 32", error);
        Assert.False(File.Exists(to));
        File.WriteAllText(from, $$"""{"psarc": "{{new string('a', 64)}}"}""");
        Assert.NotNull(RocksmithKeys.Install(from, to, out error));
        Assert.Null(error);
        Assert.NotNull(RocksmithKeys.Load(to, out _));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void A_vocal_joins_the_next_syllable_with_a_dash_and_ends_the_line_with_a_plus()
    {
        Assert.Equal(new Lyric(1, 0.5, "am", JoinsNext: true), RocksmithVocals.Lyric(1, 0.5, "am-"));
        Assert.Equal(new Lyric(1, 0.5, "gain", EndsLine: true), RocksmithVocals.Lyric(1, 0.5, "gain+"));
        Assert.Equal(new Lyric(1, 0.5, "-"), RocksmithVocals.Lyric(1, 0.5, "-")); // a lone dash is sung
    }
}
