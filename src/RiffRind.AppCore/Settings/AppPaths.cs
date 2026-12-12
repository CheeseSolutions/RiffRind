namespace RiffRind.AppCore;

/// <summary>
/// Where the app keeps its files (CheeseHub config-paths.md): settings and small state in <see cref="ConfigDirectory"/>
/// (~/.config/CheeseHub/RiffRind on Linux), what the player collects (tones, amp models, IRs, plugins, themes) in
/// <see cref="DataDirectory"/> (~/.local/share/CheeseHub/RiffRind), what the app can build again in
/// <see cref="CacheDirectory"/> (~/.cache/CheeseHub/RiffRind). <c>RIFFRIND_HOME</c> or <c>CHEESEHUB_HOME</c> moves
/// them; a test or a second setup (<c>--config</c>) keeps all three in one folder.
/// </summary>
public sealed record AppPaths(string ConfigDirectory, string DataDirectory, string CacheDirectory)
{
    /// <summary>Everything in one folder: <c>--config</c> runs and tests.</summary>
    public AppPaths(string folder) : this(folder, folder, folder) { }

    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static AppPaths Default { get; } = FromSuite(CheeseSolutions.Platform.AppPaths.For("RiffRind"));

    private static AppPaths FromSuite(CheeseSolutions.Platform.AppPaths suite) => new(suite.Config, suite.Data, suite.Cache);

    /// <summary>What moved from the config folder (where RiffRind kept everything) to the data folder.</summary>
    internal static readonly string[] DataEntries = ["tones", "models", "irs", "plugins", "themes"];
    /// <summary>What moved from the config folder to the cache folder.</summary>
    internal static readonly string[] CacheEntries = ["art", "takes", "library.json", "learn-index.json", "native-plugins.json"];

    /// <summary>
    /// The one-time moves, for the default folders only (none while <c>RIFFRIND_HOME</c> or <c>CHEESEHUB_HOME</c> is
    /// set: the old folders are the player's real ones): the folders of the app's old name (Fretbuzz), then the
    /// player's files out of the config folder into the data and cache folders. A move happens only where the target
    /// doesn't exist yet; one that fails leaves everything where it was. Returns a line per move for the log.
    /// </summary>
    public static IReadOnlyList<string> MoveOldFolders()
    {
        if (CheeseSolutions.Platform.AppPaths.IsRedirected("RiffRind")) return [];
        var notes = new List<string>();
        MoveOnce(Path.Combine(AppData, "fretbuzz"), Default.ConfigDirectory, notes);
        MoveOnce(Path.Combine(MusicRoot, "Fretbuzz"), MusicFolder, notes);
        notes.AddRange(Default.SplitConfig());
        return notes;
    }

    /// <summary>Moves the data and cache entries out of <see cref="ConfigDirectory"/> (data first: on Windows the cache
    /// folder is inside the data folder, and a move needs its target not to exist yet).</summary>
    internal IReadOnlyList<string> SplitConfig()
    {
        if (DataDirectory == ConfigDirectory) return [];
        var notes = new List<string>();
        foreach (var (target, entries) in new[] { (DataDirectory, DataEntries), (CacheDirectory, CacheEntries) })
        {
            var result = CheeseSolutions.Platform.FolderMove.MoveOnce(ConfigDirectory, target, entries);
            if (result.Note is { } note) notes.Add(note);
        }
        return notes;
    }

    /// <summary>Moves <paramref name="old"/> to <paramref name="target"/> if only the old one exists (see
    /// <see cref="MoveOldFolders"/>); a move that fails (another drive, no rights) leaves both as they were.</summary>
    internal static void MoveOnce(string old, string target, List<string> notes)
    {
        if (!Directory.Exists(old) || Directory.Exists(target) || File.Exists(target)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(old, target);
            notes.Add($"Moved {old} to {target}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            notes.Add($"Couldn't move {old} to {target}: {e.Message}");
        }
    }

    /// <summary>Devices, buffer size and everything else that belongs to this computer.</summary>
    public string MachineFile => Path.Combine(ConfigDirectory, "machine.json");
    /// <summary>One file per profile: <see cref="ProfileFile"/>.</summary>
    public string ProfilesDirectory => Path.Combine(ConfigDirectory, "profiles");
    public string ProfileFile(string id) => Path.Combine(ProfilesDirectory, id + ".json");

    /// <summary>What each profile has played and how well, one file per profile.</summary>
    public string ProgressDirectory => Path.Combine(ConfigDirectory, "progress");
    public string ProgressFile(string profileId) => Path.Combine(ProgressDirectory, profileId + ".json");

    /// <summary>The tone library's own tones, one file each.</summary>
    public string TonesDirectory => Path.Combine(DataDirectory, "tones");
    /// <summary>Amp models (.nam), looked for recursively.</summary>
    public string ModelsDirectory => Path.Combine(DataDirectory, "models");
    /// <summary>Cabinet impulse responses (.wav), looked for recursively.</summary>
    public string IrsDirectory => Path.Combine(DataDirectory, "irs");
    /// <summary>C# plugins (see <see cref="RiffRind.Plugins.PluginLibrary"/>).</summary>
    public string PluginsDirectory => Path.Combine(DataDirectory, "plugins");
    /// <summary>Songs' covers as their files hold them, kept so a list doesn't open every archive again; safe to delete.</summary>
    public string ArtDirectory => Path.Combine(CacheDirectory, "art");
    /// <summary>Themes of the player's own, one JSON file each (the app's look; read by the UI layer).</summary>
    public string ThemesDirectory => Path.Combine(DataDirectory, "themes");
    public string SongLibraryCache => Path.Combine(CacheDirectory, "library.json");
    /// <summary>What each song teaches, for lessons' links (docs/learn.md §7).</summary>
    public string LearnIndexCache => Path.Combine(CacheDirectory, "learn-index.json");
    /// <summary>The last lesson try's DI, for playing it back and measuring it (overwritten by the next try).</summary>
    public string LessonTakeFile => Path.Combine(CacheDirectory, "takes", "lesson.wav");
    public string NativePluginCache => Path.Combine(CacheDirectory, "native-plugins.json");

    /// <summary>~/Music/RiffRind (the XDG music folder on Linux): recordings, and songs in <see cref="DefaultSongsFolder"/>.</summary>
    public static string MusicFolder => Path.Combine(MusicRoot, "RiffRind");

    private static string MusicRoot
    {
        get
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            return string.IsNullOrEmpty(music) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music") : music;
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
        // Windows' GetFullPath lets a NUL through; no file system has one in a name.
        if (path.Contains('\0')) return null;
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
