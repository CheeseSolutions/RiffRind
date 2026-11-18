using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// The running application without its screens: settings, the engine, tones, plugins, songs and the song being
/// played. Created once at start-up; screens and the debug overlay get it and call <see cref="Update"/> every frame.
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
        Tones.Update(Engine.Status.SampleRate);
        Settings.SaveIfDue();
    }

    public void Dispose()
    {
        Session.Dispose();
        Tones.Chains.Native.FlushStates(); // the newest plugin states into the profiles
        Settings.Flush();
        Engine.Stop();
        Tones.Dispose();
        Plugins.Dispose();
        Engine.Engine.Dispose();
    }
}
