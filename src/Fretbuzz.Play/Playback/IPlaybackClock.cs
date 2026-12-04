using Fretbuzz.Audio.Engine;

namespace Fretbuzz.Play.Playback;

/// <summary>Where playback is: the song's audio through the engine (<see cref="SongPlayer"/>) or a silent timer.</summary>
public interface IPlaybackClock : IDisposable
{
    bool IsPlaying { get; }
    double Duration { get; }
    void Play();
    void Pause();
    void Seek(double seconds);
    /// <summary>How fast the song plays: 1 as recorded, 0.5 at half speed (the pitch stays).</summary>
    double Speed { get; set; }
    /// <summary>Audio time (seconds) heard at <paramref name="nowNs"/> (CLOCK_MONOTONIC), given the output latency.</summary>
    double Position(long nowNs, double outputLatencySeconds);
}

/// <summary>A clock for songs without audio (Guitar Pro, MusicXML): monotonic time while playing. It starts
/// <paramref name="leadIn"/> seconds before the song (negative time): nothing plays before a file's first note, so
/// the player gets that long to get ready.</summary>
public sealed class SilentClock(double duration, double leadIn = 0) : IPlaybackClock
{
    private readonly object _gate = new();
    private double _base = -leadIn;
    private long _startedNs;
    private bool _playing;

    public bool IsPlaying { get { lock (_gate) return _playing && !Ended(Monotonic.NowNs()); } }
    public double Duration => duration;

    private bool Ended(long nowNs) => duration > 0 && Raw(nowNs) >= duration;
    private double Raw(long nowNs) => _playing ? _base + (nowNs - _startedNs) / 1e9 * _speed : _base;
    private double _speed = 1;

    public double Speed
    {
        get { lock (_gate) return _speed; }
        set
        {
            lock (_gate)
            {
                // From where it is now, at the new speed.
                var now = Monotonic.NowNs();
                _base = Raw(now);
                _startedNs = now;
                _speed = Math.Clamp(value, 0.25, 2);
            }
        }
    }

    public void Play()
    {
        lock (_gate)
        {
            var now = Monotonic.NowNs();
            if (_playing && !Ended(now)) return;
            if (Ended(now) || (duration > 0 && _base >= duration)) _base = -leadIn;
            _startedNs = now;
            _playing = true;
        }
    }

    public void Pause()
    {
        lock (_gate)
        {
            _base = Position(Monotonic.NowNs(), 0);
            _playing = false;
        }
    }

    public void Seek(double seconds)
    {
        lock (_gate)
        {
            _base = Math.Clamp(seconds, -leadIn, duration > 0 ? duration : double.MaxValue);
            _startedNs = Monotonic.NowNs();
        }
    }

    public double Position(long nowNs, double outputLatencySeconds)
    {
        lock (_gate)
        {
            var t = Raw(nowNs);
            return duration > 0 ? Math.Min(t, duration) : t;
        }
    }

    public void Dispose() { }
}
