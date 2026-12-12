using RiffRind.Audio.Engine;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Synth;

namespace RiffRind.AppCore;

/// <summary>
/// A stretch of a part played by a synthesized instrument, the seat's (<see cref="PartSynth"/>), into a seat's input (an engine feed),
/// so it sounds through whatever tone that input plays: listening to a song's tone without the song and without
/// playing. The whole stretch is rendered and handed to the engine at once; the engine drains it in real time.
/// </summary>
public sealed class PartAudition : IDisposable
{
    private readonly EngineSession _engine;
    private EngineFeed? _feed;
    private Task<float[]>? _render;
    private int _rate, _length, _seat;

    private readonly Func<int, Music.InstrumentKind?> _playedOn;

    /// <param name="playedOn">The kind of instrument at a seat (null: nobody's): the part sounds as on that.</param>
    public PartAudition(EngineSession engine, Func<int, Music.InstrumentKind?> playedOn)
    {
        _playedOn = playedOn;
        _engine = engine;
        engine.Stopping += _ => Stop();
    }

    /// <summary>Playing: still being rendered, or the engine is still reading what was handed to it.</summary>
    public bool Playing => _render is not null || (_feed is not null && _feed.Ring.Count > 0);

    /// <summary>Every frame (<see cref="AppHost.Update"/>): a rendered stretch is handed to the engine once it is ready.</summary>
    public void Update() => Hand();

    /// <summary>Where the audition is, in the part's (chart) time.</summary>
    public double Time => _feed is null || _rate <= 0 ? From : From + (_length - _feed.Ring.Count) / (double)_rate;
    public double From { get; private set; }

    /// <summary>
    /// Plays the notes of <paramref name="track"/> from <paramref name="from"/> to <paramref name="to"/> (chart time)
    /// into <paramref name="seat"/>'s input. The stretch is rendered in the background (a second or so) and starts
    /// once it is ready (<see cref="Update"/>). False when the engine isn't running.
    /// </summary>
    public bool Play(Part track, double from, double to, int seat) => Play(track, from, to, seat, null);

    /// <summary>
    /// As <see cref="Play(Track, double, double, int)"/>, with <paramref name="mix"/> adding to the rendered samples
    /// before they are played (samples, rate; the first sample is chart time <paramref name="from"/>): a lesson's click.
    /// </summary>
    public bool Play(Part track, double from, double to, int seat, Action<float[], int>? mix)
    {
        Stop();
        _rate = (int)_engine.Status.SampleRate;
        if (!_engine.IsRunning || _rate <= 0) return false;
        var rate = _rate;
        _seat = seat;
        From = from;
        var on = _playedOn(seat);
        _render = Task.Run(() =>
        {
            var samples = PartSynth.Render(track, from, to, rate, on: on);
            mix?.Invoke(samples, rate);
            return samples;
        });
        return true;
    }

    /// <summary>
    /// Plays recorded <paramref name="samples"/> (a lesson take's DI at <paramref name="rate"/>) into
    /// <paramref name="seat"/>'s input, through its tone. False when the engine isn't running.
    /// </summary>
    public bool Play(float[] samples, int rate, int seat)
    {
        Stop();
        _rate = (int)_engine.Status.SampleRate;
        if (!_engine.IsRunning || _rate <= 0) return false;
        var engineRate = _rate;
        _seat = seat;
        From = 0;
        _render = Task.Run(() => rate == engineRate ? samples : Resample(samples, rate, engineRate));
        return true;
    }

    /// <summary>Linear resampling: only when the engine was restarted at another rate since the take.</summary>
    private static float[] Resample(float[] x, int from, int to)
    {
        var y = new float[(int)((long)x.Length * to / from)];
        for (var i = 0; i < y.Length; i++)
        {
            var t = i * (double)from / to;
            var k = (int)t;
            var f = (float)(t - k);
            y[i] = k + 1 < x.Length ? x[k] * (1 - f) + x[k + 1] * f : x[^1];
        }
        return y;
    }

    /// <summary>A finished render goes to the engine (the UI thread, like every engine call).</summary>
    private void Hand()
    {
        if (_render is not { IsCompleted: true } render) return;
        _render = null;
        if (!render.IsCompletedSuccessfully || !_engine.IsRunning) return;
        var samples = render.Result;
        _feed = _engine.Engine.OpenFeed(_seat, samples.Length);
        if (_feed is not null) _length = _feed.Ring.Write(samples);
    }

    public void Stop()
    {
        _render = null; // a render still running is dropped when it ends
        _feed?.Dispose();
        _feed = null;
    }

    public void Dispose() => Stop();
}
