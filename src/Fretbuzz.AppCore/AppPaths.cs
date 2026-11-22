namespace Fretbuzz.AppCore;

/// <summary>
/// Where the app keeps its files. Everything hangs off one configuration folder (~/.config/fretbuzz on Linux), so a
/// test or a second setup can run from another one.
/// </summary>
public sealed record AppPaths(string ConfigDirectory)
{
    public static AppPaths Default { get; } =
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fretbuzz"));

    /// <summary>Devices, buffer size and everything else that belongs to this computer.</summary>
    public string MachineFile => Path.Combine(ConfigDirectory, "machine.json");
    /// <summary>One file per profile: <see cref="ProfileFile"/>.</summary>
    public string ProfilesDirectory => Path.Combine(ConfigDirectory, "profiles");
    public string ProfileFile(string id) => Path.Combine(ProfilesDirectory, id + ".json");

    /// <summary>What each profile has played and how well, one file per profile.</summary>
    public string ProgressDirectory => Path.Combine(ConfigDirectory, "progress");
    public string ProgressFile(string profileId) => Path.Combine(ProgressDirectory, profileId + ".json");

    /// <summary>The tone library's own tones, one file each.</summary>
    public string TonesDirectory => Path.Combine(ConfigDirectory, "tones");
    /// <summary>Amp models (.nam), looked for recursively.</summary>
    public string ModelsDirectory => Path.Combine(ConfigDirectory, "models");
    /// <summary>Cabinet impulse responses (.wav), looked for recursively.</summary>
    public string IrsDirectory => Path.Combine(ConfigDirectory, "irs");
    /// <summary>C# plugins (see <see cref="Fretbuzz.Plugins.PluginLibrary"/>).</summary>
    public string PluginsDirectory => Path.Combine(ConfigDirectory, "plugins");
    public string SongLibraryCache => Path.Combine(ConfigDirectory, "library.json");
    public string NativePluginCache => Path.Combine(ConfigDirectory, "native-plugins.json");

    /// <summary>~/Music/Fretbuzz (the XDG music folder on Linux): recordings, and songs in <see cref="DefaultSongsFolder"/>.</summary>
    public static string MusicFolder
    {
        get
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (string.IsNullOrEmpty(music)) music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
            return Path.Combine(music, "Fretbuzz");
        }
    }

    public static string DefaultSongsFolder => Path.Combine(MusicFolder, "Songs");
}
