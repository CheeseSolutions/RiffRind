namespace RiffRind.AppCore;

/// <summary>
/// Where the app keeps its files. Everything hangs off one configuration folder (~/.config/riffrind on Linux), so a
/// test or a second setup can run from another one.
/// </summary>
public sealed record AppPaths(string ConfigDirectory)
{
    public static AppPaths Default { get; } =
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "riffrind"));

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
    /// <summary>C# plugins (see <see cref="RiffRind.Plugins.PluginLibrary"/>).</summary>
    public string PluginsDirectory => Path.Combine(ConfigDirectory, "plugins");
    /// <summary>Songs' covers as their files hold them, kept so a list doesn't open every archive again; safe to delete.</summary>
    public string ArtDirectory => Path.Combine(ConfigDirectory, "art");
    /// <summary>Themes of the player's own, one JSON file each (the app's look; read by the UI layer).</summary>
    public string ThemesDirectory => Path.Combine(ConfigDirectory, "themes");
    public string SongLibraryCache => Path.Combine(ConfigDirectory, "library.json");
    /// <summary>What each song teaches, for lessons' links (docs/learn.md §7).</summary>
    public string LearnIndexCache => Path.Combine(ConfigDirectory, "learn-index.json");
    /// <summary>The last lesson try's DI, for playing it back and measuring it (overwritten by the next try).</summary>
    public string LessonTakeFile => Path.Combine(ConfigDirectory, "takes", "lesson.wav");
    public string NativePluginCache => Path.Combine(ConfigDirectory, "native-plugins.json");

    /// <summary>~/Music/RiffRind (the XDG music folder on Linux): recordings, and songs in <see cref="DefaultSongsFolder"/>.</summary>
    public static string MusicFolder
    {
        get
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (string.IsNullOrEmpty(music)) music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
            return Path.Combine(music, "RiffRind");
        }
    }

    public static string DefaultSongsFolder => Path.Combine(MusicFolder, "Songs");

    /// <summary>
    /// A folder or file as the player typed or pasted it, as a full path: quotes off, a leading ~ as the home folder,
    /// environment variables expanded. Empty when nothing was typed, null when it isn't a path.
    /// </summary>
    public static string? FromTyped(string typed)
    {
        var path = typed.Trim().Trim('"');
        if (path.Length == 0) return "";
        if (path == "~" || path.StartsWith("~/") || path.StartsWith("~\\"))
            path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
        try { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>A typed file (see <see cref="FromTyped"/>) that exists and has one of the extensions (without the dot), or null.</summary>
    public static string? ExistingFile(string typed, IReadOnlyCollection<string> extensions) =>
        FromTyped(typed) is { Length: > 0 } path && extensions.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant()) && File.Exists(path)
            ? path : null;
}
