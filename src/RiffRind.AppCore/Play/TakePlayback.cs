using RiffRind.Play.Playback;

namespace RiffRind.AppCore;

/// <summary>
/// Listening back to recorded takes (<see cref="TakeRecording"/>): the files of <see cref="MachineSettings.RecordingFolder"/>,
/// newest first, and one of them playing through the engine, once or around and around. Not while a song is open
/// (it uses the song's way into the engine). UI thread; <see cref="Update"/> every frame while its screen shows,
/// <see cref="Stop"/> when it goes.
/// </summary>
public sealed class TakePlayback(AppHost app)
{
    private SongPlayer? _player;

    /// <summary>The takes' files, newest first (as of the last <see cref="Refresh"/>).</summary>
    public IReadOnlyList<string> Files { get; private set; } = [];
    /// <summary>Counts up when <see cref="Files"/> changes.</summary>
    public int Version { get; private set; }
    /// <summary>The file that plays now, or null.</summary>
    public string? Playing { get; private set; }
    /// <summary>Whether a take starts again when it ends.</summary>
    public bool Repeat { get; set; }
    /// <summary>Why the last take asked for doesn't play, or null.</summary>
    public Problem? Problem { get; private set; }

    /// <summary>Reads the folder again (a take ended, the screen opened, a file was deleted).</summary>
    public void Refresh()
    {
        try
        {
            var folder = app.Settings.Machine.RecordingFolder;
            Files = Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*.wav").OrderByDescending(Path.GetFileName, StringComparer.Ordinal)] // (the names start with the date and time)
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Files = []; }
        Version++;
    }

    /// <summary>Plays <paramref name="path"/> from its start; false (with a <see cref="Problem"/>) if it can't.</summary>
    public bool Play(string path)
    {
        Stop();
        Problem = null;
        if (!app.Engine.IsRunning)
        {
            Problem = new Problem(ProblemKind.AudioOff);
        }
        else if (app.Session.Song is not null || app.Session.StartAudio(() => app.Session.Decoders.Open(path)) is not { } player)
        {
            Problem = new Problem(ProblemKind.NoRoomForMusic);
        }
        else
        {
            _player = player;
            Playing = path;
            player.Play();
        }
        return Problem is null;
    }

    /// <summary>How far the playing take is, 0 to 1 (0 while its length isn't known).</summary>
    public float Progress =>
        _player is { Duration: > 0 } p ? (float)Math.Clamp(p.Position(Audio.Engine.Monotonic.NowNs(), app.Session.OutputLatency) / p.Duration, 0, 1) : 0;

    /// <summary>Every frame: a take that ended stops, or starts again.</summary>
    public void Update()
    {
        if (_player is not { } player) return;
        if (player.Error is not null)
        {
            Stop();
        }
        else if (player.Ended)
        {
            if (Repeat) player.Play(); // (from the start: it ended)
            else Stop();
        }
    }

    public void Stop()
    {
        if (_player is null) return;
        _player = null;
        Playing = null;
        app.Session.Close();
    }

    /// <summary>Deletes a take's file (stopping it first); false if it couldn't.</summary>
    public bool Delete(string path)
    {
        if (Playing == path) Stop();
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { Refresh(); }
        return true;
    }
}
