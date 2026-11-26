using Fretbuzz.Engine;
using Fretbuzz.Game.Playback;
using Fretbuzz.Songs;

namespace Fretbuzz.AppCore;

/// <summary>
/// A stretch of a part played by a synthesized guitar (<see cref="PartSynth"/>) into a seat's input (an engine feed),
/// so it sounds through whatever tone that input plays: listening to a song's tone without the song and without
/// playing. The whole stretch is rendered and handed to the engine at once; the engine drains it in real time.
/// </summary>
public sealed class PartAudition : IDisposable
{
    private readonly EngineSession _engine;
    private NativeFloatRing _feed;
    private Task<float[]>? _render;
    private int _rate, _length, _seat;

    public PartAudition(EngineSession engine)
    {
        _engine = engine;
        engine.Stopping += _ => Stop();
    }

    /// <summary>Playing: still being rendered, or the engine is still reading what was handed to it. Polled each frame.</summary>
    public bool Playing
    {
        get
        {
            Hand();
            return _render is not null || (!_feed.IsNull && _feed.Count > 0);
        }
    }

    /// <summary>Where the audition is, in the part's (chart) time.</summary>
    public double Time => _feed.IsNull || _rate <= 0 ? From : From + (_length - _feed.Count) / (double)_rate;
    public double From { get; private set; }

    /// <summary>
    /// Plays the notes of <paramref name="track"/> from <paramref name="from"/> to <paramref name="to"/> (chart time)
    /// into <paramref name="seat"/>'s input. The stretch is rendered in the background (a second or so) and starts
    /// once it is ready, as <see cref="Playing"/> is polled. False when the engine isn't running.
    /// </summary>
    public bool Play(Track track, double from, double to, int seat)
    {
        Stop();
        _rate = (int)_engine.Status.SampleRate;
        if (!_engine.IsRunning || _rate <= 0) return false;
        var rate = _rate;
        _seat = seat;
        From = from;
        _render = Task.Run(() => PartSynth.Render(track, from, to, rate));
        return true;
    }

    /// <summary>A finished render goes to the engine (the UI thread, like every engine call).</summary>
    private void Hand()
    {
        if (_render is not { IsCompleted: true } render) return;
        _render = null;
        if (!render.IsCompletedSuccessfully || !_engine.IsRunning) return;
        var samples = render.Result;
        _feed = _engine.Engine.CreateFeed(_seat, samples.Length);
        if (!_feed.IsNull) _length = _feed.Write(samples);
    }

    public void Stop()
    {
        _render = null; // a render still running is dropped when it ends
        if (_feed.IsNull) return;
        var feed = _feed;
        _feed = default;
        _engine.Engine.DestroyFeed(feed);
    }

    public void Dispose() => Stop();
}
