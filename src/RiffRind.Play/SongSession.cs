using RiffRind.Audio.Engine;
using RiffRind.Audio.Files;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Dsp;
using RiffRind.Play.Playback;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Synth;

namespace RiffRind.Play;

/// <summary>
/// The song being played (M8): its clock (the audio through the engine, or a silent timer) and, per player, the
/// chosen part with its prepared chart (<see cref="Parts"/>; player k is engine input k). UI thread.
/// </summary>
public sealed class SongSession : IDisposable
{
    private readonly IEngineStreams _engine;
    private readonly Func<EngineStatus> _status;
    private readonly ISessionSettings _settings;
    private EngineSongStream? _stream;

    /// <param name="decoders">The audio decoders on offer (composed at the edge, ADR 0011).</param>
    public SongSession(IEngineStreams engine, Func<EngineStatus> status, ISessionSettings settings, AudioDecoders decoders)
    {
        _engine = engine;
        _status = status;
        _settings = settings;
        Decoders = decoders;
    }

    /// <summary>The audio decoders on offer: the song's audio and music added to a chart are read with them.</summary>
    public AudioDecoders Decoders { get; }

    public LibraryEntry? Entry { get; private set; }
    public Song? Song { get; private set; }
    public IPlaybackClock? Clock { get; private set; }
    /// <summary>One part per player, in seat order; at least one while a song with tracks is open.</summary>
    public IReadOnlyList<SongPart> Parts { get; private set; } = [];
    public bool HasAudio => Clock is SongPlayer;
    public string? Error => (Clock as SongPlayer)?.Error;
    public long Underruns => (Clock as SongPlayer)?.Underruns ?? 0;

    /// <summary>
    /// Makes <paramref name="song"/> the current song (stops the previous one). Its audio plays through the engine.
    /// <paramref name="parts"/>: what each player plays and what their chart is prepared for, one per place on the
    /// screen. Who plays what is decided by whoever opens the song: the session has no default of its own.
    /// </summary>
    public void Open(LibraryEntry entry, Song song, IReadOnlyList<PartChoice> parts)
    {
        if (!ReferenceEquals(Song, song))
        {
            Close();
            Entry = entry;
            Song = song;
            if (song.Audio is { } audio)
            {
                _stream ??= _engine.OpenSongStream(48000);
                if (_stream is not null)
                {
                    Clock = new SongPlayer(_stream.Stream, () => Decoders.Open(audio), song.Length)
                    {
                        Volume = SampleMath.DbToGain(_settings.SongVolumeDb),
                    };
                }
            }
            // (Without audio nothing comes before the first note: the clock starts early enough to get ready for it.)
            LeadIn = Clock is null ? Math.Clamp(LoopLeadIn - (song.Parts.Min(p => p.Start) ?? LoopLeadIn), 0, LoopLeadIn) : 0;
            Clock ??= new SilentClock(song.Length, LeadIn);
            Clock.Speed = _speed;
        }
        SetParts(parts);
    }

    /// <summary>
    /// The part each player plays (<see cref="Open"/>). Players on the same part for whom the chart is prepared
    /// alike share one chart.
    /// </summary>
    public void SetParts(IReadOnlyList<PartChoice> choices)
    {
        var parts = new List<SongPart>();
        if (Song is { } song)
        {
            for (var k = 0; k < choices.Count; k++)
            {
                var (index, player) = (choices[k].Part, choices[k].Player ?? PlayedBy.Anyone);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)song.Parts.Count, nameof(choices));
                var track = song.Parts[index];
                var chart = Parts.Concat(parts).FirstOrDefault(p => p.PartIndex == index && ReferenceEquals(p.Part, track) && p.Chart.PlayedBy == player)?.Chart
                    ?? ChartFactory.Make(song, track, player);
                parts.Add(new SongPart(k, index, track, chart));
            }
        }

        Parts = parts;
    }

    /// <summary>How fast the song plays (practice): 1 as recorded. Kept from song to song until set again.</summary>
    public double Speed
    {
        get => _speed;
        set
        {
            _speed = Math.Clamp(value, 0.25, 2);
            if (Clock is { } clock) clock.Speed = _speed;
        }
    }
    private double _speed = 1;

    /// <summary>
    /// The stretch of the chart that repeats (practice), in chart time; null: the song plays through.
    /// <see cref="Update"/> jumps back to <see cref="LoopLeadIn"/> seconds before its start when its end is reached.
    /// </summary>
    public (double Start, double End)? Loop { get; set; }
    /// <summary>How long before the loop's start the song comes in, to get ready.</summary>
    public const double LoopLeadIn = 2;

    /// <summary>Every frame while the song shows: the loop.</summary>
    public void Update()
    {
        if (Loop is not { } loop || Clock is not { IsPlaying: true } clock || clock is SongPlayer { IsSeeking: true }) return;
        var time = ChartTime;
        if (time >= loop.End || time < loop.Start - LoopLeadIn - 1) SeekChart(loop.Start - LoopLeadIn);
    }

    /// <summary>Jumps to a chart time.</summary>
    public void SeekChart(double chartTime) => Clock?.Seek(Math.Max(-LeadIn, chartTime + (Song?.Audio?.Offset ?? 0)));

    /// <summary>Back to where the song begins: its top, or its <see cref="LeadIn"/> before that.</summary>
    public void ToStart() => Clock?.Seek(-LeadIn);

    /// <summary>How long before its start a song without audio begins (seconds; the time is negative until then):
    /// what is missing of <see cref="LoopLeadIn"/> before its first note. 0 with audio.</summary>
    public double LeadIn { get; private set; }

    /// <summary>
    /// Jumps to an audio time, as the player asks for it (a step back, the position slider): while a stretch repeats
    /// (<see cref="Loop"/>) the jump stays inside it, from its lead-in to just before its end.
    /// </summary>
    public void Seek(double audioTime)
    {
        if (Clock is not { } clock) return;
        var (from, to) = SeekRange;
        clock.Seek(Math.Clamp(audioTime, from, Math.Max(from, to)));
    }

    /// <summary>The audio times <see cref="Seek"/> reaches: the whole song, or the stretch that repeats with its lead-in.</summary>
    public (double From, double To) SeekRange
    {
        get
        {
            var duration = Duration;
            if (Loop is not { } loop) return (-LeadIn, duration);
            var offset = Song?.Audio?.Offset ?? 0;
            var from = Math.Max(-LeadIn, loop.Start - LoopLeadIn + offset);
            var to = loop.End - 0.5 + offset;
            if (duration > 0) to = Math.Min(to, duration);
            return (from, Math.Max(from, to));
        }
    }

    public float VolumeDb
    {
        set { if (Clock is SongPlayer p) p.Volume = SampleMath.DbToGain(value); }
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
    public double OutputLatency => ReportedLatency + _settings.AudioOffsetMs / 1000.0;

    /// <summary>How far ahead of the heard audio the views draw, for the display's own lag (seconds).</summary>
    public double VideoLatency => _settings.VideoOffsetMs / 1000.0;

    public bool EngineRunning
    {
        get
        {
            var s = _status();
            return s.State == EngineState.Running && s.SampleRate > 0;
        }
    }

    /// <summary>The audio time being heard now.</summary>
    public double AudioTime => Clock?.Position(Monotonic.NowNs(), OutputLatency) ?? 0;

    /// <summary>The chart time being heard now (audio time minus the source's offset).</summary>
    public double ChartTime => AudioTime - (Song?.Audio?.Offset ?? 0);

    /// <summary>The chart time to draw now: what will be heard when this frame reaches the screen.</summary>
    public double ViewTime => ChartTime + VideoLatency;

    public double Duration => Math.Max(Clock?.Duration ?? 0, Song?.Length ?? 0);

    private (LibraryEntry Entry, Song Song, PartChoice[] Parts, double Position)? _resume;

    /// <summary>
    /// Plays a click track through the engine instead of the song (calibration). The song is remembered and
    /// reopened, paused at the same place, by <see cref="EndClicks"/>.
    /// </summary>
    public SongPlayer? StartClicks(Func<ClickTrack> clicks, double seconds) => StartAudio(clicks, seconds);

    /// <summary>
    /// Plays other audio through the engine instead of the song (a click track, music being synced to a chart),
    /// paused at its start. The song is remembered and reopened, paused at the same place, by <see cref="EndClicks"/>.
    /// </summary>
    /// <param name="seconds">The audio's length, if known before it is opened (0: not).</param>
    public SongPlayer? StartAudio(Func<IAudioReader> open, double seconds = 0)
    {
        if (Song is not null && Entry is not null) _resume = (Entry, Song, [.. Parts.Select(p => new PartChoice(p.PartIndex, p.Chart.PlayedBy))], AudioTime);
        Close();
        _stream ??= _engine.OpenSongStream(48000);
        if (_stream is null) return null;
        var player = new SongPlayer(_stream.Stream, open, seconds) { Volume = SampleMath.DbToGain(_settings.SongVolumeDb) };
        Clock = player;
        return player;
    }

    public void EndClicks()
    {
        if (Song is null) Close();
        if (_resume is not { } r) return;
        _resume = null;
        Open(r.Entry, r.Song, r.Parts);
        Clock?.Seek(r.Position);
    }

    public void Close()
    {
        Clock?.Dispose();
        Clock = null;
        Song = null;
        Entry = null;
        Parts = [];
        Loop = null;
    }

    public void Dispose()
    {
        Close();
        _stream?.Dispose();
        _stream = null;
    }
}

/// <summary>What one player plays of the song: a track and its prepared chart.</summary>
public sealed record SongPart(int Player, int PartIndex, Part Part, Chart Chart);

/// <summary>What a player plays of a song: the part (an index into <see cref="Song.Parts"/>) and what their chart is prepared for (null: anyone).</summary>
public readonly record struct PartChoice(int Part, PlayedBy? Player = null);
