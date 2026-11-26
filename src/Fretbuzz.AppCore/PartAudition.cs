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
    private int _rate, _length;

    public PartAudition(EngineSession engine)
    {
        _engine = engine;
        engine.Stopping += _ => Stop();
    }

    /// <summary>Playing: the engine is still reading what was handed to it.</summary>
    public bool Playing => !_feed.IsNull && _feed.Count > 0;
    /// <summary>Where the audition is, in the part's (chart) time.</summary>
    public double Time => _feed.IsNull || _rate <= 0 ? From : From + (_length - _feed.Count) / (double)_rate;
    public double From { get; private set; }

    /// <summary>
    /// Plays the notes of <paramref name="track"/> from <paramref name="from"/> to <paramref name="to"/> (chart time)
    /// into <paramref name="seat"/>'s input. False when the engine isn't running or the input has a feed already.
    /// </summary>
    public bool Play(Track track, double from, double to, int seat)
    {
        Stop();
        _rate = (int)_engine.Status.SampleRate;
        if (!_engine.IsRunning || _rate <= 0) return false;
        var samples = PartSynth.Render(track, from, to, _rate);
        _feed = _engine.Engine.CreateFeed(seat, samples.Length);
        if (_feed.IsNull) return false;
        _length = _feed.Write(samples);
        From = from;
        return true;
    }

    public void Stop()
    {
        if (_feed.IsNull) return;
        var feed = _feed;
        _feed = default;
        _engine.Engine.DestroyFeed(feed);
    }

    public void Dispose() => Stop();
}
