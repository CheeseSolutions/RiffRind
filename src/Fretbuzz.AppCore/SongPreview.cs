using Fretbuzz.Dsp;
using Fretbuzz.Game;
using Fretbuzz.Game.Playback;
using Fretbuzz.Songs;

namespace Fretbuzz.AppCore;

/// <summary>
/// A taste of a song while it is focused in the list (docs/flows.md): a stretch from a third in plays through the
/// engine, faded in and out. One thread (the UI's); <see cref="Update"/> every frame while the list shows,
/// <see cref="Stop"/> when it goes.
/// </summary>
public sealed class SongPreview(AppHost app)
{
    public const double Seconds = 15, FadeIn = 1, FadeOut = 1.5;
    /// <summary>Where in the song it starts (a third in: past most intros).</summary>
    private const double StartAt = 0.33;

    private Song? _wanted;
    private SongPlayer? _player;
    private double _from;
    private bool _done;

    /// <summary>Whether a preview plays now.</summary>
    public bool Playing => _player is not null;

    /// <summary>Every frame: <paramref name="song"/> is the focused song once it is read and rested on (null: none, or previews aren't wanted now).</summary>
    public void Update(Song? song)
    {
        if (!ReferenceEquals(song, _wanted))
        {
            Stop();
            _wanted = song;
        }
        if (song?.Audio is not { } audio || !app.Engine.IsRunning || _done) return;
        if (_player is null)
        {
            var length = song.Length;
            _from = Math.Max(0, Math.Min(length * StartAt, length - Seconds)) + audio.Offset;
            _player = app.Session.StartAudio(() => app.Session.Decoders.Open(audio), length);
            if (_player is null) { _done = true; return; }
            _player.Volume = 0;
            _player.Seek(_from);
            _player.Play();
        }
        var player = _player;
        if (player.Error is not null || player.Ended) { End(); return; }
        if (player.IsSeeking) return;
        var at = player.Position(Engine.Monotonic.NowNs(), app.Session.OutputLatency) - _from;
        var gain = Math.Clamp(Math.Min(at / FadeIn, (Seconds - at) / FadeOut), 0, 1);
        player.Volume = (float)(gain * gain) * SampleMath.DbToGain(app.Settings.Machine.SongVolumeDb);
        if (at >= Seconds) End();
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
        _done = false;
    }
}
