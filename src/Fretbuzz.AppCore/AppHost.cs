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
        Resources = new ResourceNames(Settings);
        Progress = new ProgressStore(paths);
        Songs = new SongLibrary(paths.SongLibraryCache,
            () => [AppPaths.DefaultSongsFolder, .. foundSongFolders?.Invoke() ?? [], .. Settings.Machine.SongFolders], formats);
        Songs.Rescan();
        Session = new SongSession(engine, () => Engine.Status, Settings.Session);
        SongTones = new SongTones(Settings, Tones, Session);
        Recording = new TakeRecording(Engine, Settings);
        Audition = new PartAudition(Engine);
    }

    public AppPaths Paths { get; }
    public SettingsStore Settings { get; }
    public EngineSession Engine { get; }
    public ToneService Tones { get; }
    /// <summary>What amp models and IRs are called on screen.</summary>
    public ResourceNames Resources { get; }
    /// <summary>What each profile has played and how well.</summary>
    public ProgressStore Progress { get; }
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
    /// <summary>A part played by a synthesized guitar through a seat's tone (the song tones' Listen).</summary>
    public PartAudition Audition { get; }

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
    /// Makes a loaded song the one being played. <paramref name="parts"/>: the track's name per player
    /// (<see cref="SettingsStore.Players"/>; missing or unknown: the part that profile played last, else the song's
    /// default for the gear). With no player there is one part, to watch. Remembered as the last song and, per profile, the part.
    /// </summary>
    public void OpenSong(LibraryEntry entry, Song song, IReadOnlyList<string?>? parts = null)
    {
        var players = Settings.Players;
        var tracks = new int[Math.Max(1, players.Count)];
        for (var k = 0; k < tracks.Length; k++)
        {
            var name = parts is not null && k < parts.Count ? parts[k] : null;
            tracks[k] = name is null ? -1 : song.Tracks.FindIndex(t => t.Name == name);
            if (tracks[k] < 0) tracks[k] = DefaultPart(entry, song.Tracks.Select(t => t.Name).ToList(), song.Tracks.Select(t => t.Role).ToList(), k);
        }
        Session.Open(entry, song, tracks);
        Settings.Set(Settings.Machine with { LastSong = entry.Key });
        for (var k = 0; k < players.Count && k < Session.Parts.Count; k++)
        {
            var profile = players[k];
            var track = Session.Parts[k].Track.Name;
            if (profile.Parts.TryGetValue(entry.Key, out var had) && had == track) continue;
            Settings.Set(profile with { Parts = new Dictionary<string, string>(profile.Parts) { [entry.Key] = track } });
        }
    }

    /// <summary>
    /// The part player k starts on for a song: what its profile played last, else the first bass part for a bass,
    /// else the first lead part, else the first part. −1 without tracks.
    /// </summary>
    public int DefaultPart(LibraryEntry entry, IReadOnlyList<string> names, IReadOnlyList<TrackRole> roles, int seat)
    {
        var seats = Settings.Seats;
        var players = Settings.Players;
        if (seat < players.Count && players[seat].Parts.TryGetValue(entry.Key, out var last))
            for (var i = 0; i < names.Count; i++) if (names[i] == last) return i;
        var bass = seat < seats.Count && seats[seat].Gear.Instrument == Music.Instrument.Bass;
        for (var i = 0; i < roles.Count; i++) if (bass ? roles[i] == TrackRole.Bass : roles[i] == TrackRole.Lead) return i;
        if (!bass) for (var i = 0; i < roles.Count; i++) if (roles[i] != TrackRole.Bass) return i;
        return names.Count > 0 ? 0 : -1;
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
        Audition.Dispose();
        Session.Dispose();
        Tones.Chains.Native.FlushStates(); // the newest plugin states into the tones
        Settings.Flush();
        Engine.Stop();
        Tones.Dispose();
        Plugins.Dispose();
        Engine.Engine.Dispose();
    }
}
