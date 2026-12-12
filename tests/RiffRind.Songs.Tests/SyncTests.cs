using RiffRind.Formats.GuitarPro;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Songs.Sync;

namespace RiffRind.Songs.Tests;

public sealed class SyncTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-sync").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void A_map_is_the_identity_then_a_shift_then_follows_its_points()
    {
        Assert.Equal(12.5, SyncMap.Identity.Map(12.5));
        Assert.Equal(12.5, SyncMap.Identity.Inverse(12.5));

        var shift = new SyncMap([new SyncPoint(10, 13)]);
        Assert.Equal(3, shift.Map(0));
        Assert.Equal(103, shift.Map(100));
        Assert.Equal(1, shift.SlopeAt(50));

        // Twice as slow between 10 and 20, then at the chart's tempo; the outer stretches carry on.
        var map = new SyncMap([new SyncPoint(20, 33), new SyncPoint(10, 13), new SyncPoint(30, 43)]);
        Assert.Equal(23, map.Map(15));
        Assert.Equal(3, map.Map(5));     // before the first point: the first stretch's tempo
        Assert.Equal(53, map.Map(40));   // after the last: the last stretch's
        Assert.Equal(2, map.SlopeAt(12));
        foreach (var t in new[] { -4.0, 10, 17.5, 20, 29, 55 }) Assert.Equal(t, map.Inverse(map.Map(t)), 9);
    }

    [Fact]
    public void A_map_never_runs_the_music_backwards()
    {
        // The middle point would need the music to go back in time: it is dropped.
        var map = new SyncMap([new SyncPoint(0, 0), new SyncPoint(10, 5), new SyncPoint(20, 4), new SyncPoint(30, 25)]);
        Assert.Equal([0.0, 10, 30], map.Points.Select(p => p.Chart));

        // Moving a point is kept between its neighbours.
        var moved = map.With(10, 60);
        Assert.Equal(3, moved.Points.Count);
        Assert.InRange(moved.Points[1].Audio, 5, 25 - 20 * SyncMap.MinSlope);
        var early = map.With(10, -60);
        Assert.Equal(10 * SyncMap.MinSlope, early.Points[1].Audio, 9);

        // A new point between two; removing it again.
        var added = map.With(20, 17);
        Assert.Equal(2, added.PointAt(20));
        Assert.Equal(17, added.Map(20));
        Assert.Equal(map.Points, added.Without(2).Points);
    }

    private static Song Chart() => new()
    {
        Info = new SongInfo { Title = "Tab", Length = 8 },
        Beats = [.. Enumerable.Range(0, 17).Select(i => new Beat(i * 0.5, i % 4 == 0 ? i / 4 + 1 : -1))],
        Tempos = [new TempoChange(0, 120)],
        TimeSignatures = [new TimeSignature(0, 4, 4)],
        Sections = [new Section("Riff", 2, 6)],
        Parts =
        [
            new GuitarPart
            {
                Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Scale = new PartScale(4, RiffRind.Music.Scale.MinorPentatonic),
                Notes =
                [
                    new GuitarNote(2, 0, 3) { Sustain = 1, Bend = [new BendPoint(2.5, 1)], MaxBend = 1 },
                    new GuitarNote(4, 1, 5),
                ],
                Chords = [new Chord(4, 0, ChordStyle.None, 0.5)],
                HandPositions = [new HandPosition(2, 3, 4)],
                Tones = [new ToneChange(4, "lead")],
                Levels = [[new GuitarNote(2, 0, 3)]],
            },
        ],
    };

    [Fact]
    public void Retiming_moves_every_time_and_keeps_the_rest()
    {
        // The recording starts 10 s in and plays at half the chart's tempo.
        var song = SongRetimer.Retime(Chart(), new SyncMap([new SyncPoint(0, 10), new SyncPoint(8, 26)]));
        var track = song.GuitarParts()[0];
        Assert.Equal((14, 2, 15), (track.Notes[0].Time, track.Notes[0].Sustain, track.Notes[0].Bend![0].Time));
        Assert.Equal((0, 3, 1.0), (track.Notes[0].String, track.Notes[0].Fret, track.Notes[0].MaxBend));
        Assert.Equal(-1, track.Notes[1].SlideTo);
        Assert.Equal(0, track.Notes[1].Sustain);
        Assert.Equal((18, 1), (track.Chords[0].Time, track.Chords[0].Sustain));
        Assert.Equal(14, track.HandPositions[0].Time);
        Assert.Equal("minor pentatonic", track.Scale?.Scale.Name); // was lost: the retimer copied the fields by hand
        Assert.Equal(18, track.Tones[0].Time);
        Assert.Equal(14, track.Levels[0][0].Time);
        Assert.Equal((14, 22), (song.Sections[0].Start, song.Sections[0].End));
        Assert.Equal((10, 11), (song.Beats[0].Time, song.Beats[1].Time));
        Assert.Equal(1, song.Beats[0].Measure);
        Assert.Equal(60, Assert.Single(song.Tempos).Bpm);   // the recording's tempo
        Assert.Equal(26, song.Length);
        Assert.Equal("Tab", song.Info.Title);
    }

    private const string Tex = "\\title \"Tex\" \\artist \"B Band\" \\tempo 120 . \\track \"Gtr\" \\staff {tabs} :4 0.6 1.6 2.6 3.6 | 0.6 1.6 2.6 3.6";

    private SongLibrary Library(string songs) => new(Path.Combine(_dir, "library.json"), () => [songs], [new GuitarProFormat()]);

    [Fact]
    public void Added_music_is_kept_next_to_the_chart_and_becomes_part_of_the_song()
    {
        var songs = Directory.CreateDirectory(Path.Combine(_dir, "songs")).FullName;
        var chart = Path.Combine(songs, "tex.atex");
        File.WriteAllText(chart, Tex);
        var music = Path.Combine(songs, "music", "tex.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(music)!);
        File.WriteAllBytes(music, [1, 2, 3]);

        var library = Library(songs);
        library.Rescan();
        library.Wait();
        var plain = Assert.Single(library.Songs);
        Assert.False(plain.HasAudio || plain.AudioAdded);
        var firstNote = library.Open(plain).GuitarParts()[0].Notes[0].Time;

        // The music: 5 s in, a semitone lower.
        AddedAudioFile.Save(chart, 0, AddedAudio.From(chart, music, new SyncMap([new SyncPoint(firstNote, firstNote + 5)]), -1));
        var saved = AddedAudioFile.Load(chart, 0)!;
        Assert.Equal(Path.Combine("music", "tex.wav"), saved.File);   // relative: the folder can move
        Assert.Equal(music, saved.Resolve(chart));
        Assert.Null(AddedAudioFile.Load(chart, 1));

        // A scan notices the new file next to the chart.
        library.Rescan();
        library.Wait();
        var entry = Assert.Single(library.Songs);
        Assert.True(entry.HasAudio && entry.AudioAdded);
        Assert.Equal(plain.Length + 5, entry.Length, 6);
        var song = library.Open(entry);
        Assert.Equal(firstNote + 5, song.GuitarParts()[0].Notes[0].Time, 6);
        Assert.Equal(-100, song.GuitarParts()[0].CentOffset);
        Assert.Equal(("wav", "tex.wav", true), (song.Audio!.Format, song.Audio.Name, song.Audio.Added));
        using (var stream = song.Audio.Open()) Assert.Equal(3, stream.Length);
        // The chart itself, for syncing again.
        var original = library.OpenChart(entry);
        Assert.Null(original.Audio);
        Assert.Equal(firstNote, original.GuitarParts()[0].Notes[0].Time);
        // A second library reads the same from the cache.
        Assert.True(Library(songs).Songs[0].AudioAdded);

        // The audio file goes missing: the song is back on its timer, and says why.
        File.Delete(music);
        library.Reimport(chart);
        var missing = Assert.Single(library.Songs);
        Assert.False(missing.HasAudio);
        Assert.Contains(missing.Warnings, w => w.Contains("tex.wav"));
        Assert.Equal(firstNote, library.Open(missing).GuitarParts()[0].Notes[0].Time);

        // Removing the music removes the file next to the chart.
        AddedAudioFile.Save(chart, 0, null);
        Assert.False(File.Exists(AddedAudioFile.PathFor(chart)));
        library.Reimport(chart);
        Assert.Empty(library.Songs[0].Warnings);
    }

    [Fact]
    public void Music_outside_the_charts_folder_is_kept_by_its_full_path()
    {
        var chart = Path.Combine(_dir, "songs", "tex.atex");
        var music = Path.Combine(_dir, "elsewhere", "song.mp3");
        var added = AddedAudio.From(chart, music, SyncMap.Identity, 0);
        Assert.Equal(music, added.File);
        Assert.Equal(music, added.Resolve(chart));
        Assert.True(added.Map.IsIdentity);
    }

    [Fact]
    public void An_unreadable_file_next_to_the_chart_is_no_music()
    {
        var chart = Path.Combine(_dir, "tex.atex");
        File.WriteAllText(chart, Tex);
        File.WriteAllText(AddedAudioFile.PathFor(chart), "{ not json");
        Assert.Null(AddedAudioFile.Load(chart, 0));
        Assert.Null(Assert.Single(new GuitarProFormat().Import(chart, [])).Audio);
    }
}
