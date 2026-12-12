namespace RiffRind.AppCore;

/// <summary>
/// Where the app keeps its files. Everything hangs off one configuration folder (~/.config/CheeseHub/RiffRind on
/// Linux, the suite's place for it), so a test or a second setup can run from another one.
/// </summary>
public sealed record AppPaths(string ConfigDirectory)
{
    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>The suite's configuration folder for RiffRind (%APPDATA%\CheeseHub\RiffRind on Windows).</summary>
    public static string DefaultConfigDirectory => Path.Combine(AppData, "CheeseHub", "RiffRind");

    public static AppPaths Default { get; } = new(DefaultConfigDirectory);

    /// <summary>
    /// Moves the folders of the app's old name (Fretbuzz) to the new places, once: a folder moves only when the old
    /// one exists and the new one doesn't. Only for the default folders: a <c>--config</c> run leaves them alone.
    /// Returns a line for each folder moved or left behind, for the log.
    /// </summary>
    public static IReadOnlyList<string> MoveOldFolders()
    {
        var notes = new List<string>();
        MoveOnce(Path.Combine(AppData, "fretbuzz"), DefaultConfigDirectory, notes);
        MoveOnce(Path.Combine(MusicRoot, "Fretbuzz"), MusicFolder, notes);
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
