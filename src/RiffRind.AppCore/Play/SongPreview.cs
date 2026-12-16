using RiffRind.Dsp;
using RiffRind.Play.Playback;
using RiffRind.Songs;

namespace RiffRind.AppCore;

/// <summary>
/// A taste of a song while it is focused in the list (docs/flows.md), or one section of it on its page: a stretch
/// (by itself from a third in) plays through the engine, faded in and out. One thread (the UI's); <see cref="Update"/> every frame while the list shows,
/// <see cref="Stop"/> when it goes.
/// </summary>
public sealed class SongPreview(AppHost app)
{
    public const double Seconds = 15, FadeIn = 1, FadeOut = 1.5;
    /// <summary>Where in the song it starts (a third in: past most intros).</summary>
    private const double StartAt = 0.33;

    /// <summary>A section asked for is heard from its first note: only the click of a cut is taken off.</summary>
    private const double CutIn = 0.05, CutOut = 0.4;

    private Song? _wanted;
    private (double From, double Seconds)? _stretch;
    private SongPlayer? _player;
    private double _from;
    private bool _done;

    /// <summary>Whether a preview plays now.</summary>
    public bool Playing => _player is not null;
    /// <summary>What was asked for has played to its end (or can't play).</summary>
    public bool Done => _done;

    /// <summary>Every frame: <paramref name="song"/> is the focused song once it is read and rested on (null: none, or previews aren't wanted now).</summary>
    /// <param name="stretch">What of it to play, in the chart's time; null: a taste from a third in.</param>
    public void Update(Song? song, (double From, double Seconds)? stretch = null)
    {
        if (!ReferenceEquals(song, _wanted) || stretch != _stretch)
        {
            Stop();
            _wanted = song;
            _stretch = stretch;
        }
        var (seconds, fadeIn, fadeOut) = stretch is { } asked ? (asked.Seconds, CutIn, CutOut) : (Seconds, FadeIn, FadeOut);
        if (song?.Audio is not { } audio || !app.Engine.IsRunning || _done) return;
        if (_player is null)
        {
            var length = song.Length;
            _from = Math.Max(0, stretch?.From ?? Math.Min(length * StartAt, length - Seconds)) + audio.Offset;
            _player = app.Session.StartAudio(() => app.Session.Decoders.Open(audio), length);
            if (_player is null) { _done = true; return; }
            _player.Volume = 0;
            _player.Seek(_from);
            _player.Play();
        }
        var player = _player;
        if (player.Error is not null || player.Ended) { End(); return; }
        if (player.IsSeeking) return;
        var at = player.Position(Audio.Engine.Monotonic.NowNs(), app.Session.OutputLatency) - _from;
        var gain = Math.Clamp(Math.Min(at / fadeIn, (seconds - at) / fadeOut), 0, 1);
        player.Volume = (float)(gain * gain) * SampleMath.DbToGain(app.Settings.Machine.SongVolumeDb);
        if (at >= seconds) End();
    }

    /// <summary>It played to its end: quiet until another song is focused.</summary>
    private void End()
    {
        Silence();
        _done = true;
    }

    private void Silence()
    {
        if (_player is null) return;
        _player = null;
        app.Session.Close();
    }

    /// <summary>Ends the preview (the list is left, a song is opened).</summary>
    public void Stop()
    {
        Silence();
        _wanted = null;
        _stretch = null;
        _done = false;
    }
}
