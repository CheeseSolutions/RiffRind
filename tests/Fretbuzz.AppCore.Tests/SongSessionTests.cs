using Fretbuzz.Charts;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Play;
using Fretbuzz.Formats.All;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore.Tests;

/// <summary>Where a song starts and where the player's seeks land (a silent clock: the fake engine has no song stream).</summary>
public sealed class SongSessionTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly SongSession _session;
    private readonly LibraryEntry _entry = new() { Path = "/songs/test.xml", Title = "Test" };
    private readonly Song _song = new()
    {
        Info = new SongInfo { Title = "Test", Length = 60 },
        Parts = [new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64] }],
    };

    public SongSessionTests()
    {
        var settings = new SettingsStore(_paths);
        var engine = new FakeEngine();
        var audio = new EngineSession(engine, settings);
        _session = new SongSession(engine, () => audio.Status, settings.Session, StandardFormats.Audio);
    }

    public void Dispose()
    {
        _session.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, recursive: true);
    }

    [Fact]
    public void Players_on_one_part_share_its_chart_only_with_the_same_hand()
    {
        _session.Open(_entry, _song, [new(0), new(0, new PlayedBy(Music.HandSize.Small)), new(0)]);
        var parts = _session.Parts;
        Assert.Same(parts[0].Chart, parts[2].Chart);
        Assert.NotSame(parts[0].Chart, parts[1].Chart);
        var (anyone, small) = ((GuitarChart)parts[0].Chart, (GuitarChart)parts[1].Chart);
        Assert.Null(anyone.Hand);
        Assert.Equal(Music.HandSize.Small, small.Hand);
        Assert.Equal(Music.HandSize.Small, small.Fingering.Reach.Size);
        Assert.Equal(Music.HandSize.Medium, anyone.Fingering.Reach.Size);
    }

    [Fact]
    public void A_song_without_audio_leaves_time_to_get_ready_for_its_first_note()
    {
        // (Scores start on their first note: the piano pieces began the moment the screen opened.)
        Song With(double first) => new()
        {
            Info = new SongInfo { Title = "Test", Length = 60 },
            Parts = [new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [new GuitarNote(first, 0, 3)] }],
        };
        _session.Open(_entry, With(0), [new(0)]);
        Assert.Equal(SongSession.LoopLeadIn, _session.LeadIn);
        Assert.Equal(-SongSession.LoopLeadIn, _session.ChartTime, 3);
        _session.Seek(-10);
        Assert.Equal(-SongSession.LoopLeadIn, _session.ChartTime, 3);
        _session.Seek(30);
        _session.ToStart(); // how the screens start and restart a song
        Assert.Equal(-SongSession.LoopLeadIn, _session.ChartTime, 3);
        _session.Open(_entry, With(0.5), [new(0)]);
        Assert.Equal(-1.5, _session.ChartTime, 3);
        _session.Open(_entry, With(5), [new(0)]); // room enough in the file itself
        Assert.Equal(0, _session.ChartTime, 3);
    }

    [Fact]
    public void A_song_opened_again_starts_at_its_top()
    {
        _session.Open(_entry, _song, [new(Math.Max(0, _song.Parts.FindIndex(p => p.Role == Fretbuzz.Songs.PartRole.Lead)))]);
        _session.Loop = (40, 50);
        _session.Speed = 0.7;
        _session.Seek(48);
        Assert.Equal(48, _session.AudioTime, 3);
        _session.Speed = 1;
        _session.Close();

        _session.Open(_entry, _song, [new(Math.Max(0, _song.Parts.FindIndex(p => p.Role == Fretbuzz.Songs.PartRole.Lead)))]);
        Assert.Null(_session.Loop);
        Assert.Equal(0, _session.AudioTime, 3);
        Assert.False(_session.Clock!.IsPlaying);
    }

    [Fact]
    public void Seeking_goes_anywhere_in_the_song_and_stays_inside_a_stretch_that_repeats()
    {
        _session.Open(_entry, _song, [new(Math.Max(0, _song.Parts.FindIndex(p => p.Role == Fretbuzz.Songs.PartRole.Lead)))]);
        _session.Seek(-3);
        Assert.Equal(0, _session.AudioTime, 3);
        _session.Seek(100);
        Assert.Equal(60, _session.AudioTime, 3);

        _session.Loop = (20, 30);
        Assert.Equal((20 - SongSession.LoopLeadIn, 29.5), _session.SeekRange);
        _session.Seek(5); // before the stretch: its lead-in
        Assert.Equal(20 - SongSession.LoopLeadIn, _session.AudioTime, 3);
        _session.Seek(25);
        Assert.Equal(25, _session.AudioTime, 3);
        _session.Seek(45); // past it: just before its end, not back at its start
        Assert.Equal(29.5, _session.AudioTime, 3);
    }
}
