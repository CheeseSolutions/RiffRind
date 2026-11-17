using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Music;

namespace Fretbuzz.Songs.Library;

/// <summary>A track as the song list shows it.</summary>
public sealed record TrackSummary(string Name, TrackRole Role, Instrument Instrument, int[] Tuning, int Notes, bool IsAlternate);

/// <summary>A song in the library: enough to list, sort and filter without importing it again.</summary>
public sealed record LibraryEntry
{
    public string Path { get; init; } = "";
    /// <summary>Which song of the file (archives can hold several).</summary>
    public int Index { get; init; }
    public string Format { get; init; } = "";
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public int Year { get; init; }
    public double Length { get; init; }
    public bool HasAudio { get; init; }
    public List<TrackSummary> Tracks { get; init; } = [];
    public List<string> Warnings { get; init; } = [];

    public string Key => $"{Path}#{Index}";
}

/// <summary>A file the scan couldn't import, and why.</summary>
public sealed record LibraryError(string Path, string Message, bool Blocked);

/// <summary>
/// The songs under the user's song folders. A scan imports new and changed files on a background thread and caches a
/// summary per file (path, size, modification time) in a JSON file, so a later start lists songs without re-importing.
/// Files that were blocked (<see cref="SongImportBlockedException"/>, e.g. Rocksmith archives without keys) are retried
/// on every scan. Which formats it knows is up to the app (<see cref="ISongFormat"/>).
/// </summary>
public sealed class SongLibrary
{
    private readonly string _cachePath;
    private readonly Func<IReadOnlyList<string>> _folders;
    private readonly IReadOnlyList<ISongFormat> _formats;
    private readonly object _lock = new();
    private Dictionary<string, CachedFile> _files = new(StringComparer.Ordinal);
    private Task? _scan;
    private int _done, _total;

    internal sealed record CachedFile(long Size, long Written, List<LibraryEntry> Songs, string? Error, bool Blocked);

    public SongLibrary(string cachePath, Func<IReadOnlyList<string>> folders, IReadOnlyList<ISongFormat> formats)
    {
        _cachePath = cachePath;
        _folders = folders;
        _formats = formats;
        Load();
    }

    public bool Scanning => _scan is { IsCompleted: false };
    public (int Done, int Total) Progress => (Volatile.Read(ref _done), Volatile.Read(ref _total));
    public event Action? Scanned;

    public IReadOnlyList<LibraryEntry> Songs
    {
        get
        {
            lock (_lock) return [.. _files.Values.SelectMany(f => f.Songs).OrderBy(s => s.Artist, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)];
        }
    }

    public IReadOnlyList<LibraryError> Errors
    {
        get
        {
            lock (_lock) return [.. _files.Where(f => f.Value.Error is not null).Select(f => new LibraryError(f.Key, f.Value.Error!, f.Value.Blocked)).OrderBy(e => e.Path)];
        }
    }

    /// <summary>The format that reads <paramref name="path"/>, or null.</summary>
    public ISongFormat? FormatOf(string path) => _formats.FirstOrDefault(f => f.Accepts(path));

    /// <summary>The files a scan looks at: song files, each song once (one Rocksmith XML per CDLC folder, notes.mid per RB3 folder).</summary>
    public IEnumerable<string> Candidates(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
            {
                var full = System.IO.Path.GetFullPath(file);
                if (seen.Contains(full) || FormatOf(full) is not { } format) continue;
                // A song made of several files is offered once, by the first of them found.
                foreach (var part in format.FilesOf(full)) seen.Add(System.IO.Path.GetFullPath(part));
                seen.Add(full);
                yield return full;
            }
        }
    }

    /// <summary>Scans new and changed files in the background (<paramref name="full"/>: everything again).</summary>
    public void Rescan(bool full = false)
    {
        if (Scanning) return;
        _scan = Task.Run(() => Scan(full));
    }

    public void Wait() => _scan?.Wait();

    private void Scan(bool full)
    {
        var candidates = Candidates(_folders()).ToList();
        Dictionary<string, CachedFile> current;
        lock (_lock) current = new(_files, StringComparer.Ordinal);
        Volatile.Write(ref _total, candidates.Count);
        Volatile.Write(ref _done, 0);
        var next = new Dictionary<string, CachedFile>(StringComparer.Ordinal);
        foreach (var path in candidates)
        {
            var (size, written) = Stamp(path);
            var reuse = !full && current.TryGetValue(path, out var cached) && cached.Size == size && cached.Written == written
                        && !cached.Blocked;
            next[path] = reuse ? current[path] : ImportFile(path, size, written);
            Interlocked.Increment(ref _done);
            lock (_lock) _files = new Dictionary<string, CachedFile>(_files, StringComparer.Ordinal) { [path] = next[path] };
        }
        lock (_lock) _files = next;
        Save();
        Scanned?.Invoke();
    }

    /// <summary>Size and last change of a song's files together.</summary>
    private (long Size, long Written) Stamp(string path)
    {
        var all = (FormatOf(path)?.FilesOf(path) ?? [path]).Select(f => new FileInfo(f)).Where(f => f.Exists).ToList();
        return all.Count == 0 ? (0, 0) : (all.Sum(f => f.Length), all.Max(f => f.LastWriteTimeUtc.Ticks));
    }

    private CachedFile ImportFile(string path, long size, long written)
    {
        var warnings = new List<string>();
        try
        {
            var songs = Import(path, warnings);
            if (songs.Count == 0) return new CachedFile(size, written, [], warnings.Count > 0 ? string.Join("; ", warnings) : "no playable parts", false);
            return new CachedFile(size, written, [.. songs.Select((s, i) => Summarize(path, i, s, warnings))], null, false);
        }
        catch (SongImportBlockedException e) { return new CachedFile(size, written, [], e.Message, true); }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException or UnauthorizedAccessException
                                      or System.Xml.XmlException or FormatException or JsonException)
        {
            return new CachedFile(size, written, [], e.Message, false);
        }
    }

    public static LibraryEntry Summarize(string path, int index, Song song, List<string> warnings) => new()
    {
        Path = path, Index = index, Format = song.Info.Format, Title = song.Info.Title, Artist = song.Info.Artist,
        Album = song.Info.Album, Year = song.Info.Year, Length = song.Length, HasAudio = song.Audio is not null,
        Tracks = [.. song.Tracks.Select(t => new TrackSummary(t.Name, t.Role, t.Instrument, t.Tuning, t.Notes.Count, t.IsAlternate))],
        Warnings = [.. warnings],
    };

    /// <summary>Imports every song in a file with the format that accepts it.</summary>
    public List<Song> Import(string path, List<string> warnings) =>
        (FormatOf(path) ?? throw new NotSupportedException($"{System.IO.Path.GetFileName(path)} isn't a song file Fretbuzz knows")).Import(path, warnings);

    /// <summary>Imports an entry's song (for playing it).</summary>
    public Song Open(LibraryEntry entry)
    {
        var warnings = new List<string>();
        var songs = Import(entry.Path, warnings);
        if (entry.Index >= songs.Count) throw new InvalidDataException("the file changed since the last scan; rescan");
        return songs[entry.Index];
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var cache = JsonSerializer.Deserialize(File.ReadAllText(_cachePath), LibraryJson.Default.DictionaryStringCachedFile);
            if (cache is not null) lock (_lock) _files = new(cache, StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { /* scan again */ }
    }

    private void Save()
    {
        try
        {
            Dictionary<string, CachedFile> copy;
            lock (_lock) copy = new(_files);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_cachePath)!);
            var temp = _cachePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(copy, LibraryJson.Default.DictionaryStringCachedFile));
            File.Move(temp, _cachePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* next start scans again */ }
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(Dictionary<string, SongLibrary.CachedFile>))]
internal sealed partial class LibraryJson : JsonSerializerContext;
