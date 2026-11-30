using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// A song of the library being read off the UI thread (<see cref="AppHost.LoadSong"/>); the screens ask every frame
/// whether it has <see cref="Finished"/>. It never throws: a song that couldn't be read comes with the reason.
/// </summary>
public sealed class SongLoad
{
    private readonly Task<(Song? Song, string? Error)> _task;

    private SongLoad(LibraryEntry entry, Task<(Song?, string?)> task)
    {
        Entry = entry;
        _task = task;
    }

    public LibraryEntry Entry { get; }

    internal static SongLoad Start(LibraryEntry entry, Func<LibraryEntry, Song> open) => new(entry, Task.Run<(Song?, string?)>(() =>
    {
        try { return (open(entry), null); }
        catch (Exception e) when (e is not OutOfMemoryException) { return (null, e.Message); }
    }));

    /// <summary>A song that was read already.</summary>
    public static SongLoad Of(LibraryEntry entry, Song song) => new(entry, Task.FromResult<(Song?, string?)>((song, null)));

    /// <summary>Whether it has finished: then <paramref name="song"/> is the song, or null and <paramref name="error"/> says why.</summary>
    public bool Finished(out Song? song, out string? error)
    {
        (song, error) = _task.IsCompleted ? _task.Result : (null, null);
        return _task.IsCompleted;
    }
}
