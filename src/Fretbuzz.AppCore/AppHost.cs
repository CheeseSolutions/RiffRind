using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// The running application without its screens: settings, the engine, tones, plugins, songs and the song being
/// played. Created once at start-up; the screens get it and call <see cref="Update"/> every frame.
/// One thread (the UI's).
/// </summary>
public sealed class AppHost : IDisposable
{
    /// <param name="engine">The engine to run (owned from here on).</param>
    /// <param name="formats">The song formats the app offers (composition at the edge, ADR 0011).</param>
    /// <param name="foundSongFolders">Song folders the app finds by itself (e.g. a game's install), besides the default and the user's.</param>
    /// <param name="engineNote">Why the engine isn't the isolated one, or null.</param>
    public AppHost(IEngine engine, AppPaths paths, IReadOnlyList<ISongFormat> formats,
        Func<IEnumerable<string>>? foundSongFolders = null, string? engineNote = null)
    {
        Paths = paths;
        Settings = new SettingsStore(paths);
        Engine = new EngineSession(engine, Settings, engineNote);
        Plugins = new PluginLibrary(paths.PluginsDirectory);
        NativePlugins = new NativePluginCatalog(paths.NativePluginCache);
        NativePlugins.Rescan(); // new and changed files only; the cache makes this quick
        Tones = new ToneService(engine, Settings, Plugins, NativePlugins);
        Songs = new SongLibrary(paths.SongLibraryCache,
            () => [AppPaths.DefaultSongsFolder, .. foundSongFolders?.Invoke() ?? [], .. Settings.Machine.SongFolders], formats);
        Songs.Rescan();
        Session = new SongSession(engine, () => Engine.Status, () => Settings.Play);
        SongTones = new SongTones(Settings, Tones, Session);
        Recording = new TakeRecording(Engine, Settings);
    }

    public AppPaths Paths { get; }
    public SettingsStore Settings { get; }
    public EngineSession Engine { get; }
    public ToneService Tones { get; }
    /// <summary>The C# plugins on offer.</summary>
    public PluginLibrary Plugins { get; }
    /// <summary>The CLAP and VST3 plugins on offer.</summary>
    public NativePluginCatalog NativePlugins { get; }
    public SongLibrary Songs { get; }
    /// <summary>The song being played.</summary>
    public SongSession Session { get; }
    /// <summary>The song's tones on the player's input while it plays (ADR 0014).</summary>
    public SongTones SongTones { get; }
    /// <summary>Recording the player's DI and processed sound into files.</summary>
    public TakeRecording Recording { get; }

    /// <summary>Reads a song of the library, off the UI thread. The result is the song, or why it couldn't be read.</summary>
    public Task<(Song? Song, string? Error)> LoadSong(LibraryEntry entry) => Task.Run<(Song?, string?)>(() =>
    {
        try { return (Songs.Open(entry), null); }
        catch (Exception e) when (e is not OutOfMemoryException) { return (null, e.Message); }
    });

    /// <summary>
    /// Reads a song of the library as its file has it, without the music the user added (for
    /// <see cref="SongSyncEditor"/>), off the UI thread.
    /// </summary>
    public Task<(Song? Song, string? Error)> LoadChart(LibraryEntry entry) => Task.Run<(Song?, string?)>(() =>
    {
        try { return (Songs.OpenChart(entry), null); }
        catch (Exception e) when (e is not OutOfMemoryException) { return (null, e.Message); }
    });

    /// <summary>
    /// Makes a loaded song the one being played, on the track called <paramref name="trackName"/> (null or unknown:
    /// the song's default), and remembers both as where the player left off.
    /// </summary>
    public void OpenSong(LibraryEntry entry, Song song, string? trackName = null)
    {
        Session.Open(entry, song, trackName is null ? -1 : song.Tracks.FindIndex(t => t.Name == trackName));
        var track = Session.TrackIndex >= 0 ? song.Tracks[Session.TrackIndex].Name : "";
        Settings.Set(Settings.Player with { PlaySong = entry.Key, PlayTrack = track });
    }

    /// <summary>Once, when the UI is up: levels and tones into the engine, and audio on if the settings say so.</summary>
    public void Start()
    {
        Engine.ApplyLevels();
        Tones.ApplyAll();
        Engine.RefreshDevices();
        if (Settings.Machine.AutoStart && Settings.Machine.IsConfigured) Engine.Start();
    }

    /// <summary>Every frame, drawn or not: engine status, plugin upkeep, saving settings.</summary>
    public void Update()
    {
        Engine.Update();
        SongTones.Update();
        Recording.Update();
        Tones.Update(Engine.Status.SampleRate);
        Settings.SaveIfDue();
    }

    public void Dispose()
    {
        Recording.Dispose();
        Session.Dispose();
        Tones.Chains.Native.FlushStates(); // the newest plugin states into the profiles
        Settings.Flush();
        Engine.Stop();
        Tones.Dispose();
        Plugins.Dispose();
        Engine.Engine.Dispose();
    }
}
