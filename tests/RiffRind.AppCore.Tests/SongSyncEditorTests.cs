using RiffRind.Songs.Guitar;
using RiffRind.Play;
using RiffRind.Formats.All;
using RiffRind.Formats.Wav;
using RiffRind.Songs;
using RiffRind.Songs.Library;
using RiffRind.Songs.Sync;

namespace RiffRind.AppCore.Tests;

public sealed class SongSyncEditorTests : IDisposable
{
    /// <summary>A chart format of one song without audio: a bar every two seconds, a note on every beat.</summary>
    private sealed class TabFormat : ISongFormat
    {
        public bool Accepts(string path) => path.EndsWith(".tab", StringComparison.Ordinal);

        public List<Song> Import(string path, List<string> warnings) =>
        [
            new Song
            {
                Info = new SongInfo { Title = "Night Train", Artist = "The Band", Format = "tab", SourcePath = path },
                Beats = [.. Enumerable.Range(0, 40).Select(i => new Beat(1 + i * 0.5, i % 4 == 0 ? i / 4 + 1 : -1))],
                Parts = [new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [.. Enumerable.Range(0, 40).Select(i => new GuitarNote(1 + i * 0.5, 0, i % 5))] }],
            },
        ];
    }

    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-syncedit").FullName;
    private readonly string _chart, _music;
    private readonly SongLibrary _library;
    private readonly SongSession _session;
    private readonly SettingsStore _settings;

    public SongSyncEditorTests()
    {
        var songs = Directory.CreateDirectory(Path.Combine(_dir, "songs")).FullName;
        _chart = Path.Combine(songs, "night.tab");
        File.WriteAllText(_chart, "");
        // Two seconds of a quiet tone, and files a search should rank below it or leave out.
        _music = Path.Combine(_dir, "music", "The Band - Night Train (live).wav");
        Directory.CreateDirectory(Path.GetDirectoryName(_music)!);
        using (var writer = new WavWriter(_music, 2, 8000))
        {
            var block = new float[2 * 16000];
            for (var i = 0; i < 16000; i++) block[2 * i] = block[2 * i + 1] = 0.25f * MathF.Sin(i * 0.3f);
            writer.Write(block);
        }
        File.WriteAllBytes(Path.Combine(_dir, "music", "Other Song.mp3"), [0]);
        File.WriteAllBytes(Path.Combine(_dir, "music", "notes.txt"), [0]);
        File.WriteAllBytes(Path.Combine(songs, "something.ogg"), [0]);

        _library = new SongLibrary(Path.Combine(_dir, "library.json"), () => [songs], [new TabFormat()]);
        _library.Rescan();
        _library.Wait();
        _settings = new SettingsStore(new AppPaths(Path.Combine(_dir, "config")));
        var engine = new FakeEngine();
        var audio = new EngineSession(engine, _settings);
        _session = new SongSession(engine, () => audio.Status, _settings.Session, StandardFormats.Audio);
    }

    public void Dispose()
    {
        _session.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private SongSyncEditor Editor()
    {
        var entry = _library.Songs.Single();
        return new SongSyncEditor(_session, _library, () => [Path.Combine(_dir, "music")], entry, _library.OpenChart(entry));
    }

    private static void Wait(SongSyncEditor editor, Func<bool> until)
    {
        for (var i = 0; i < 500 && !until(); i++)
        {
            Thread.Sleep(10);
            editor.Update();
        }
        Assert.True(until());
    }

    [Fact]
    public void Finds_music_by_the_songs_name()
    {
        using var editor = Editor();
        var found = editor.FindAudio();
        // Only audio files; the best fitting name first, then what lies next to the chart.
        Assert.Equal(["The Band - Night Train (live).wav", "something.ogg", "Other Song.mp3"], found.Select(f => Path.GetFileName(f.Path)));
        Assert.True(found[0].Fit > found[1].Fit);
    }

    [Fact]
    public void Sync_points_move_bars_and_the_first_one_moves_the_whole_chart()
    {
        using var editor = Editor();
        Assert.Equal(10, editor.Bars.Count);
        Assert.Equal((1, 1), (editor.Bars[0], editor.FirstNote));
        Assert.False(editor.Dirty);

        // One point: everything shifts.
        editor.SetOffset(2, 0.5);
        Assert.True(editor.Dirty && editor.HasPoint(2) && !editor.HasPoint(3));
        Assert.Equal(0.5, editor.OffsetAt(0), 9);
        Assert.Equal(0.5, editor.OffsetAt(9), 9);
        Assert.Equal(2, editor.BarAt(5.4));   // bar 3 starts at chart time 5, heard at 5.5

        // A second one: the chart stretches between them and carries on at that tempo.
        editor.SetOffset(6, 0.9);
        Assert.Equal(0.7, editor.OffsetAt(4), 9);
        Assert.Equal(1.2, editor.OffsetAt(9), 9);
        // Moving a bar again moves its point.
        editor.SetOffset(6, 0.7);
        Assert.Equal(2, editor.Map.Points.Count);
        Assert.Equal(0.6, editor.OffsetAt(4), 9);

        // "The first note is here" keeps the shape and moves it all.
        editor.StartAt(3);
        Assert.Equal(3, editor.Map.Map(editor.FirstNote), 9);
        Assert.Equal(2, editor.Map.Points.Count);
        Assert.Equal(editor.OffsetAt(2) + 0.2, editor.OffsetAt(6), 9);

        editor.RemovePoint(6);
        Assert.Equal(editor.OffsetAt(2), editor.OffsetAt(9), 9);
        editor.Clear();
        Assert.True(editor.Map.IsIdentity);
        editor.StartAt(4);
        Assert.Equal(3, editor.OffsetAt(5), 9);

        // A part that comes in later: its own first note goes to the line.
        var late = new GuitarPart { Notes = [new GuitarNote(7.5, 1, 5), new GuitarNote(9, 0, 3)] };
        Assert.Equal(7.5, editor.FirstNoteOf(late));
        editor.StartAt(20, editor.FirstNoteOf(late));
        Assert.Equal(20, editor.Map.Map(7.5), 9);
        Assert.Equal(12.5, editor.OffsetAt(0), 9);
    }

    [Fact]
    public void Moving_by_hand_moves_what_the_scope_says_and_nothing_else()
    {
        using var editor = Editor();
        double[] Offsets() => [.. Enumerable.Range(0, editor.Bars.Count).Select(b => Math.Round(editor.OffsetAt(b), 6))];

        // Everything: one shift, however many points there are.
        Assert.True(editor.Move(4, 0.3, SyncScope.Everything));
        Assert.All(Offsets(), o => Assert.Equal(0.3, o));
        editor.SetOffset(6, 0.5);   // a second point: the chart stretches
        var before = Offsets();
        Assert.True(editor.Move(2, -0.1, SyncScope.Everything));
        Assert.Equal(before.Select(o => Math.Round(o - 0.1, 6)), Offsets());

        // From here on: bar 5 and later move, bars 0-4 stay where they are heard.
        editor.Clear();
        Assert.True(editor.Move(5, 0.2, SyncScope.FromHere));
        Assert.Equal([0, 0, 0, 0, 0, 0.2, 0.2, 0.2, 0.2, 0.2], Offsets());
        Assert.Equal(0, editor.Map.Map(0.5) - 0.5, 6);   // before the first bar too
        Assert.Equal(0.2, editor.Map.Map(25) - 25, 6);   // and past the last one
        // Again further on, on top of that.
        Assert.True(editor.Move(8, -0.05, SyncScope.FromHere));
        Assert.Equal([0, 0, 0, 0, 0, 0.2, 0.2, 0.2, 0.15, 0.15], Offsets());
        // From the first bar on is everything.
        var points = editor.Map.Points.Count;
        Assert.True(editor.Move(0, 0.1, SyncScope.FromHere));
        Assert.Equal([0.1, 0.1, 0.1, 0.1, 0.1, 0.3, 0.3, 0.3, 0.25, 0.25], Offsets());
        Assert.Equal(points, editor.Map.Points.Count);

        // Only this bar: its neighbours stay.
        editor.Clear();
        Assert.True(editor.Move(4, 0.15, SyncScope.Bar));
        Assert.Equal([0, 0, 0, 0, 0.15, 0, 0, 0, 0, 0], Offsets());
        Assert.True(editor.Move(4, 0.05, SyncScope.Bar));   // the same point moves on
        Assert.Equal(0.2, editor.OffsetAt(4), 6);
        Assert.True(editor.HasPoint(4));

        // A move that would run the music backwards is refused and changes nothing.
        before = Offsets();
        Assert.False(editor.Move(4, -3, SyncScope.Bar));
        Assert.Equal(before, Offsets());

        // While the music plays, the views are drawn where the sync puts the chart.
        editor.Clear();
        editor.Move(0, 0.5, SyncScope.Everything);
        Assert.Equal(editor.ViewPosition - 0.5, editor.ViewChartTime, 6);
    }

    [Fact]
    public async Task Music_is_read_saved_next_to_the_chart_and_opened_again()
    {
        using (var editor = Editor())
        {
            Assert.Null(editor.AudioPath);
            await editor.Save(out _)!;   // nothing to keep yet: no file appears
            Assert.False(File.Exists(AddedAudioFile.PathFor(_chart)));

            editor.SetAudio(_music);
            Assert.True(editor.Reading && editor.Dirty);
            // Read for the waveform, then listened to: a tone isn't the chart, so the sync stays as it was.
            Wait(editor, () => !editor.Reading && !editor.Aligning && editor.Aligned is not null);
            var (low, high) = editor.Peaks!.Value;
            Assert.Equal(2 * SongSyncEditor.PeakRate, low.Length);
            Assert.InRange(high.Max(), 0.2f, 0.26f);
            Assert.InRange(low.Min(), -0.26f, -0.2f);
            Assert.False(editor.Aligned!.Found);
            Assert.True(editor.Map.IsIdentity);

            editor.SetOffset(0, 1.25);
            await editor.Save(out var error)!;
            Assert.Null(error);
            Assert.False(editor.Dirty);
        }
        var entry = _library.Songs.Single();
        Assert.True(entry.HasAudio && entry.AudioAdded);
        Assert.Equal(2.25, _library.Open(entry).GuitarParts()[0].Notes[0].Time, 6);

        // Opened again: the music and its sync are there, nothing to save.
        using (var editor = Editor())
        {
            Assert.Equal(_music, editor.AudioPath);
            Assert.Equal(1.25, editor.OffsetAt(3), 6);
            Assert.False(editor.Dirty);
            Wait(editor, () => editor.Peaks is not null);
            Assert.Null(editor.Aligned);   // music that was synced before isn't listened to again by itself

            editor.RemoveAudio();
            Assert.True(editor.Dirty && editor.AudioPath is null && editor.Map.IsIdentity);
            await editor.Save(out _)!;
        }
        Assert.False(File.Exists(AddedAudioFile.PathFor(_chart)));
        Assert.False(_library.Songs.Single().HasAudio);
    }

    [Fact]
    public void A_file_that_is_no_audio_says_so()
    {
        using var editor = Editor();
        editor.SetAudio(Path.Combine(_dir, "music", "Other Song.mp3"));
        Wait(editor, () => !editor.Reading);
        Assert.Equal(ProblemKind.MusicUnreadable, editor.Problem?.Kind);
        Assert.Contains("MP3", editor.Problem!.Detail);
        Assert.Null(editor.Peaks);
    }
}
