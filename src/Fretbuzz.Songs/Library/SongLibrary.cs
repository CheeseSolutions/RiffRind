using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Songs.Rocksmith;

namespace Fretbuzz.Songs.Library;

/// <summary>A track as the song list shows it.</summary>
public sealed record TrackSummary(string Name, TrackRole Role, Analysis.Instrument Instrument, int[] Tuning, int Notes, bool IsAlternate);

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
public sealed record LibraryError(string Path, string Message, bool NeedsKeys);

/// <summary>
/// The songs under the user's song folders. A scan imports new and changed files on a background thread and caches a
/// summary per file (path, size, modification time) in a JSON file, so a later start lists songs without re-importing.
/// Rocksmith archives that failed only for lack of keys are retried once keys are present.
/// </summary>
public sealed class SongLibrary
{
    private readonly string _cachePath;
    private readonly Func<IReadOnlyList<string>> _folders;
    private readonly object _lock = new();
    private Dictionary<string, CachedFile> _files = new(StringComparer.Ordinal);
    private Task? _scan;
    private int _done, _total;

    internal sealed record CachedFile(long Size, long Written, List<LibraryEntry> Songs, string? Error, bool NeedsKeys);

    public SongLibrary(string cachePath, Func<IReadOnlyList<string>> folders)
    {
        _cachePath = cachePath;
        _folders = folders;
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
            lock (_lock) return [.. _files.Where(f => f.Value.Error is not null).Select(f => new LibraryError(f.Key, f.Value.Error!, f.Value.NeedsKeys)).OrderBy(e => e.Path)];
        }
    }

    /// <summary>The files a scan looks at: song files, one Rocksmith XML per CDLC folder, notes.mid per RB3 folder.</summary>
    public static IEnumerable<string> Candidates(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            var xmlFolders = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                var full = System.IO.Path.GetFullPath(file);
                var kind = SongImporter.Detect(full);
                if (kind == SongImporter.Kind.None) continue;
                // A CDLC project folder holds one song in several XML files: scan it once.
                if (kind == SongImporter.Kind.RocksmithXml && !xmlFolders.Add(System.IO.Path.GetDirectoryName(full)!)) continue;
                if (seen.Add(full)) yield return full;
            }
        }
    }

    /// <summary>Scans new and changed files in the background (<paramref name="full"/>: everything again).</summary>
    public void Rescan(Func<(RocksmithKeys? Keys, string? Error)> keys, bool full = false)
    {
        if (Scanning) return;
        _scan = Task.Run(() => Scan(keys(), full));
    }

    public void Wait() => _scan?.Wait();

    private void Scan((RocksmithKeys? Keys, string? Error) keys, bool full)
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
                        && !(cached.NeedsKeys && keys.Keys is not null);
            next[path] = reuse ? current[path] : ImportFile(path, size, written, keys);
            Interlocked.Increment(ref _done);
            lock (_lock) _files = new Dictionary<string, CachedFile>(_files, StringComparer.Ordinal) { [path] = next[path] };
        }
        lock (_lock) _files = next;
        Save();
        Scanned?.Invoke();
    }

    private static (long Size, long Written) Stamp(string path)
    {
        var info = new FileInfo(path);
        if (SongImporter.Detect(path) == SongImporter.Kind.RocksmithXml)
        {
            // The folder's arrangement files together.
            var all = Directory.EnumerateFiles(info.DirectoryName!, "*.xml").Select(f => new FileInfo(f)).ToList();
            return (all.Sum(f => f.Length), all.Max(f => f.LastWriteTimeUtc.Ticks));
        }
        return (info.Length, info.LastWriteTimeUtc.Ticks);
    }

    private static CachedFile ImportFile(string path, long size, long written, (RocksmithKeys? Keys, string? Error) keys)
    {
        var warnings = new List<string>();
        try
        {
            var songs = SongImporter.Import(path, keys.Keys, warnings, keys.Error);
            if (songs.Count == 0) return new CachedFile(size, written, [], warnings.Count > 0 ? string.Join("; ", warnings) : "no playable parts", false);
            return new CachedFile(size, written, [.. songs.Select((s, i) => Summarize(path, i, s, warnings))], null, false);
        }
        catch (MissingKeyException e) { return new CachedFile(size, written, [], e.Message, true); }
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

    /// <summary>Imports an entry's song (for playing it).</summary>
    public static Song Open(LibraryEntry entry, RocksmithKeys? keys)
    {
        var warnings = new List<string>();
        var songs = SongImporter.Import(entry.Path, keys, warnings);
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
