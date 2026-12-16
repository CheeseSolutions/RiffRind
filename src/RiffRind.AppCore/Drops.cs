using RiffRind.Songs.Library;

namespace RiffRind.AppCore;

/// <summary>What a file or folder dropped on the window turned out to be.</summary>
public enum DropKind
{
    /// <summary>A folder: it is one of the song folders now.</summary>
    SongFolder,
    /// <summary>A song file: copied into the songs folder.</summary>
    Song,
    /// <summary>A song file or folder the library has already.</summary>
    Known,
    /// <summary>A captured amp (.nam): copied to the amp models.</summary>
    AmpModel,
    /// <summary>Nothing the app takes this way.</summary>
    Unknown,
    /// <summary>It could not be read or copied.</summary>
    Failed,
}

/// <summary>A drop's outcome: what it was, and its name for the words about it.</summary>
public readonly record struct DropResult(DropKind Kind, string Name);

/// <summary>
/// Files and folders dropped on the window: a folder becomes a song folder, a song file is copied into the songs
/// folder, a captured amp into the amp models. (A WAV is not taken: it could be a cabinet's IR or a song's music, and
/// both have their own place to choose a file.)
/// </summary>
public static class Drops
{
    public const string AmpModelExtension = ".nam";

    /// <param name="songsFolder">Where a dropped song file goes (<see cref="AppPaths.DefaultSongsFolder"/>).</param>
    public static DropResult Take(SettingsStore settings, SongLibrary songs, AppPaths paths, string path, string songsFolder)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        try
        {
            if (Directory.Exists(path))
            {
                var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                var machine = settings.Machine;
                if (machine.SongFolders.Any(f => SameFolder(f, folder)) || SameFolder(folder, songsFolder)) return new(DropKind.Known, name);
                settings.Set(machine with { SongFolders = [.. machine.SongFolders, folder] });
                songs.Rescan(); // (the app's host does so too when it listens: a second call finds a scan under way)
                return new(DropKind.SongFolder, name);
            }
            if (!File.Exists(path)) return new(DropKind.Failed, name);
            if (string.Equals(Path.GetExtension(path), AmpModelExtension, StringComparison.OrdinalIgnoreCase))
                return new(Copy(path, paths.ModelsDirectory) ? DropKind.AmpModel : DropKind.Known, name);
            if (!songs.Knows(path)) return new(DropKind.Unknown, name);
            // A file inside a folder that is scanned anyway is in the library already.
            var inside = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
            if (SameFolder(inside, songsFolder) || settings.Machine.SongFolders.Any(f => SameFolder(inside, f))) return new(DropKind.Known, name);
            if (!Copy(path, songsFolder)) return new(DropKind.Known, name);
            songs.Rescan();
            return new(DropKind.Song, name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(DropKind.Failed, name);
        }
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.Ordinal);

    /// <summary>Copies <paramref name="file"/> into <paramref name="folder"/>; false when a file of that name is there already (it is left alone).</summary>
    private static bool Copy(string file, string folder)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(file));
        if (File.Exists(target)) return false;
        File.Copy(file, target);
        return true;
    }
}
