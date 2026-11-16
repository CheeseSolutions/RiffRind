using Fretbuzz.Audio;
using Fretbuzz.Engine;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Audio;
using Fretbuzz.Songs.Library;
using Fretbuzz.Songs.Playback;
using Fretbuzz.Views;

namespace Fretbuzz.App;

/// <summary>
/// The song being played (M8): its clock (the audio through the engine, or a silent timer), the chosen track and
/// its prepared chart. Shared by the Songs and Play tabs. UI thread.
/// </summary>
internal sealed class SongSession : IDisposable
{
    private readonly IEngine _engine;
    private readonly Func<EngineStatus> _status;
    private readonly Func<Settings> _settings;
    private SongStream _stream;

    public SongSession(IEngine engine, Func<EngineStatus> status, Func<Settings> settings)
    {
        _engine = engine;
        _status = status;
        _settings = settings;
    }

    public LibraryEntry? Entry { get; private set; }
    public Song? Song { get; private set; }
    public IPlaybackClock? Clock { get; private set; }
    public ChartData? Chart { get; private set; }
    public int TrackIndex { get; private set; } = -1;
    public bool HasAudio => Clock is SongPlayer;
    public string? Error => (Clock as SongPlayer)?.Error;
    public long Underruns => (Clock as SongPlayer)?.Underruns ?? 0;

    /// <summary>Makes <paramref name="song"/> the current song (stops the previous one). Its audio plays through the engine.</summary>
    public void Open(LibraryEntry entry, Song song, int track = -1)
    {
        if (ReferenceEquals(Song, song)) return;
        Close();
        Entry = entry;
        Song = song;
        if (song.Audio is { } audio)
        {
            if (_stream.IsNull) _stream = _engine.CreateSongStream(48000);
            if (!_stream.IsNull)
                Clock = new SongPlayer(_stream, () => AudioReader.Open(audio), song.Length)
                {
                    Volume = EngineCore.DbToGain(_settings().SongVolumeDb),
                };
        }
        Clock ??= new SilentClock(song.Length);
        SelectTrack(track >= 0 && track < song.Tracks.Count ? track : DefaultTrack(song));
    }

    /// <summary>The first lead part, else the first part.</summary>
    private static int DefaultTrack(Song song)
    {
        var lead = song.Tracks.FindIndex(t => t.Role == TrackRole.Lead && !t.IsAlternate);
        return lead >= 0 ? lead : song.Tracks.Count > 0 ? 0 : -1;
    }

    public void SelectTrack(int index)
    {
        if (Song is null || index < 0 || index >= Song.Tracks.Count) { TrackIndex = -1; Chart = null; return; }
        TrackIndex = index;
        Chart = new ChartData(Song, Song.Tracks[index]);
    }

    public float VolumeDb
    {
        set { if (Clock is SongPlayer p) p.Volume = EngineCore.DbToGain(value); }
    }

    /// <summary>The output latency the backend reports (seconds).</summary>
    public double ReportedLatency
    {
        get
        {
            var s = _status();
            var frames = s.PlaybackLatencyFrames >= 0 ? s.PlaybackLatencyFrames : s.Frames;
            return s.SampleRate > 0 ? frames / s.SampleRate : 0;
        }
    }

    /// <summary>Output latency the listener hears the engine with (seconds): reported plus the calibrated offset.</summary>
    public double OutputLatency => ReportedLatency + _settings().CurrentAv.AudioMs / 1000.0;

    /// <summary>How far ahead of the heard audio the views draw, for the display's own lag (seconds).</summary>
    public double VideoLatency => _settings().CurrentAv.VideoMs / 1000.0;

    public bool EngineRunning
    {
        get
        {
            var s = _status();
            return s.State == (int)EngineState.Running && s.SampleRate > 0;
        }
    }

    /// <summary>The audio time being heard now.</summary>
    public double AudioTime => Clock?.Position(Monotonic.NowNs(), OutputLatency) ?? 0;

    /// <summary>The chart time being heard now (audio time minus the source's offset).</summary>
    public double ChartTime => AudioTime - (Song?.Audio?.Offset ?? 0);

    /// <summary>The chart time to draw now: what will be heard when this frame reaches the screen.</summary>
    public double ViewTime => ChartTime + VideoLatency;

    public double Duration => Math.Max(Clock?.Duration ?? 0, Song?.Length ?? 0);

    private (LibraryEntry Entry, Song Song, int Track, double Position)? _resume;

    /// <summary>
    /// Plays a click track through the engine instead of the song (calibration). The song is remembered and
    /// reopened, paused at the same place, by <see cref="EndClicks"/>.
    /// </summary>
    public SongPlayer? StartClicks(Func<ClickTrack> clicks, double seconds)
    {
        if (Song is not null && Entry is not null) _resume = (Entry, Song, TrackIndex, AudioTime);
        Close();
        if (_stream.IsNull) _stream = _engine.CreateSongStream(48000);
        if (_stream.IsNull) return null;
        var player = new SongPlayer(_stream, clicks, seconds) { Volume = EngineCore.DbToGain(_settings().SongVolumeDb) };
        Clock = player;
        return player;
    }

    public void EndClicks()
    {
        if (Song is null) Close();
        if (_resume is not { } r) return;
        _resume = null;
        Open(r.Entry, r.Song, r.Track);
        Clock?.Seek(r.Position);
    }

    public void Close()
    {
        Clock?.Dispose();
        Clock = null;
        Song = null;
        Entry = null;
        Chart = null;
        TrackIndex = -1;
    }

    public void Dispose()
    {
        Close();
        if (!_stream.IsNull) _engine.DestroySongStream(_stream);
        _stream = default;
    }
}
