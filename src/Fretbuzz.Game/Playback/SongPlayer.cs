using Fretbuzz.Dsp;
using Fretbuzz.Dsp.Resampling;
using Fretbuzz.Dsp.Spectral;
using Fretbuzz.Engine;
using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// Plays a song's audio through the engine (M8): a feeder thread decodes, resamples to the device rate and keeps
/// the engine's <see cref="SongStream"/> about <see cref="AheadSeconds"/> ahead; the engine mixes it on its own
/// clock. <see cref="Position"/> turns that clock into "what you hear now". Control methods: any thread.
/// </summary>
public sealed class SongPlayer : IPlaybackClock
{
    public const double AheadSeconds = 0.4;
    private readonly SongStream _stream;
    private readonly Func<IAudioReader> _open;
    private readonly Thread _thread;
    private readonly object _gate = new();
    private volatile bool _disposed, _wantPlaying;
    private double _seekTarget = -1;   // seconds; ≥ 0 while a seek is pending (under _gate)
    private volatile bool _seeking;
    private long _baseFrame;           // output frame at the last flush
    private int _rate;                 // device rate the feeder resamples to (0 until the engine runs)
    private double _speed = 1;         // as asked for (under _gate)
    private double _playingSpeed = 1;  // what the audio in the ring was stretched with (the feeder's, read by Position)
    private volatile string? _error;
    private volatile bool _ended;

    /// <param name="stream">The engine's song stream; the caller destroys it after disposing the player.</param>
    /// <param name="open">Opens the decoder (called on the feeder thread; again after a device rate change).</param>
    public SongPlayer(SongStream stream, Func<IAudioReader> open, double duration = 0)
    {
        _stream = stream;
        _open = open;
        Duration = duration;
        _stream.Playing = false;
        _stream.Flush();
        _thread = new Thread(Run) { Name = "Fretbuzz song feeder", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public static SongPlayer ForSong(SongStream stream, SongAudio audio) => new(stream, () => SongAudioDecoder.Open(audio));

    /// <summary>Seconds of audio (known once the decoder opened, else what the constructor got).</summary>
    public double Duration { get; private set; }
    public bool IsPlaying => _wantPlaying;
    public bool Ended => _ended;
    public string? Error => _error;
    public bool IsSeeking => _seeking;

    /// <summary>Frames the engine had to fill with silence (not counting the end of the song).</summary>
    public long Underruns => Interlocked.Read(ref _underrunsAtEnd) is >= 0 and var atEnd ? atEnd : _stream.ReadClock().Underruns;
    private long _underrunsAtEnd = -1;

    public float Volume
    {
        get => _stream.Gain;
        set => _stream.Gain = Math.Clamp(value, 0f, 4f);
    }

    /// <summary>
    /// How fast the song plays (0.25 to 2; the pitch stays, see <see cref="TimeStretcher"/>). A change restarts the
    /// audio where it is, as a seek does.
    /// </summary>
    public double Speed
    {
        get { lock (_gate) return _speed; }
        set
        {
            value = Math.Clamp(value, 0.25, 2);
            lock (_gate)
            {
                if (value == _speed) return;
                _speed = value;
            }
            Seek(Position(Monotonic.NowNs(), 0));
        }
    }

    public void Play()
    {
        if (_ended) Seek(0);
        _wantPlaying = true;
    }

    public void Pause()
    {
        _wantPlaying = false;
        _stream.Playing = false;
    }

    public void Seek(double seconds)
    {
        lock (_gate)
        {
            _seekTarget = Math.Max(0, Duration > 0 ? Math.Min(seconds, Duration) : seconds);
            _seeking = true;
            _ended = false;
        }
    }

    /// <summary>
    /// The audio time (seconds) being heard at <paramref name="nowNs"/> (CLOCK_MONOTONIC, <see cref="Monotonic.NowNs"/>),
    /// given the engine's output latency. Between engine cycles it's extrapolated, so it moves smoothly every frame.
    /// </summary>
    public double Position(long nowNs, double outputLatencySeconds)
    {
        if (_seeking) lock (_gate) if (_seekTarget >= 0) return _seekTarget;
        var rate = Volatile.Read(ref _rate);
        var baseFrame = Interlocked.Read(ref _baseFrame);
        var clock = _stream.ReadClock();
        if (rate <= 0 || clock.SampleRate != rate) return rate > 0 ? (double)baseFrame / rate : Math.Max(0, _seekTarget);
        double heard;
        var age = (nowNs - clock.CycleNs) / 1e9;
        if (clock.Active && clock.CycleNs > 0 && age < 0.25)
        {
            heard = clock.FramesBefore + (age - outputLatencySeconds) * rate;
            heard = Math.Clamp(heard, 0, clock.FramesAfter);
        }
        else heard = clock.FramesAfter; // paused or the engine stopped: everything mixed has been heard
        return (baseFrame + heard * Volatile.Read(ref _playingSpeed)) / rate;
    }

    private void Run()
    {
        IAudioReader? reader = null;
        StereoResampler? resampler = null;
        TimeStretcher? stretcher = null;
        var chunk = new float[2 * 1024];
        try
        {
            while (!_disposed)
            {
                var clock = _stream.ReadClock();
                var deviceRate = clock.SampleRate;
                if (deviceRate <= 0) { Thread.Sleep(10); continue; } // the engine hasn't run a cycle yet

                double target;
                lock (_gate) target = _seekTarget;
                if (target >= 0 || deviceRate != _rate || reader is null)
                {
                    // (Re)start at a position: fade out, drop what's buffered, reopen or seek the decoder.
                    var resumeAt = target >= 0 ? target : _rate > 0 ? Position(Monotonic.NowNs(), 0) : 0;
                    _stream.Playing = false;
                    WaitForFadeOut();
                    if (reader is null)
                    {
                        reader = _open();
                        if (reader.Frames > 0) Duration = (double)reader.Frames / reader.SampleRate;
                    }
                    var sourceFrame = (long)Math.Round(resumeAt * reader.SampleRate);
                    if (reader.Frames > 0) sourceFrame = Math.Min(sourceFrame, reader.Frames);
                    reader.Position = sourceFrame;
                    resampler = new StereoResampler(reader, deviceRate);
                    double speed;
                    lock (_gate) speed = _speed;
                    var source = resampler;
                    stretcher = speed == 1 ? null : new TimeStretcher(source.Read, speed);
                    _stream.Flush();
                    Volatile.Write(ref _playingSpeed, speed);
                    Volatile.Write(ref _rate, deviceRate);
                    Interlocked.Exchange(ref _baseFrame, (long)Math.Round((double)sourceFrame / reader.SampleRate * deviceRate));
                    lock (_gate)
                    {
                        if (_seekTarget == target) _seekTarget = -1;
                        _seeking = _seekTarget >= 0;
                    }
                    _ended = false;
                    Interlocked.Exchange(ref _underrunsAtEnd, -1);
                    continue;
                }

                // Top up the ring to AheadSeconds.
                var ring = _stream.Ring;
                var wanted = (int)(AheadSeconds * deviceRate) * 2;
                var finished = false;
                while (!_disposed && ring.Count < wanted && ring.Capacity - ring.Count >= chunk.Length)
                {
                    var n = stretcher?.Read(chunk) ?? resampler!.Read(chunk);
                    if (n == 0) { finished = true; break; }
                    ring.Write(chunk.AsSpan(0, n * 2));
                }

                if (finished && Interlocked.Read(ref _underrunsAtEnd) < 0) Interlocked.Exchange(ref _underrunsAtEnd, clock.Underruns);
                _stream.Playing = _wantPlaying;
                // The end: everything written has been played.
                if (finished && ring.Count == 0 && _wantPlaying && clock.FramesAfter > 0)
                {
                    _ended = true;
                    _wantPlaying = false;
                    _stream.Playing = false;
                }
                Thread.Sleep(5);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _error = e.Message;
            _stream.Playing = false;
            _wantPlaying = false;
        }
        finally
        {
            reader?.Dispose();
        }
    }

    /// <summary>Gives the audio thread a cycle or two to fade out (or notices it isn't running).</summary>
    private void WaitForFadeOut()
    {
        var deadline = Environment.TickCount64 + 50;
        while (Environment.TickCount64 < deadline && _stream.ReadClock().Active) Thread.Sleep(1);
        Thread.Sleep(2);
    }

    public void Dispose()
    {
        _disposed = true;
        _stream.Playing = false;
        _thread.Join(2000);
    }
}
