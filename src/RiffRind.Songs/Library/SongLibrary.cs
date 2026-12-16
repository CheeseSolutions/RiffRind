using System.Text.Json;
using System.Text.Json.Serialization;
using RiffRind.Music;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Sync;

namespace RiffRind.Songs.Library;

/// <summary>A track as the song list shows it.</summary>
/// <param name="Tuning">A guitar part's open strings (MIDI, lowest first); empty for a part without strings.</param>
public sealed record PartSummary(string Name, PartRole Role, Instrument Instrument, int[] Tuning, int Notes, bool IsAlternate)
{
    public static PartSummary Of(Part part) => new(part.Name, part.Role, part.Instrument, (part as GuitarPart)?.Tuning ?? [], part.NoteCount, part.IsAlternate);

    /// <summary>
    /// The first of <paramref name="parts"/> that <paramref name="wanted"/> accepts, a main arrangement before an
    /// alternate one; −1: none. What "the default part" means for every instrument's own rule.
    /// </summary>
    public static int First(IReadOnlyList<PartSummary> parts, Func<PartSummary, bool> wanted)
    {
        for (var i = 0; i < parts.Count; i++) if (!parts[i].IsAlternate && wanted(parts[i])) return i;
        for (var i = 0; i < parts.Count; i++) if (wanted(parts[i])) return i;
        return -1;
    }
}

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
    /// <summary>The audio is music the user added to the chart (and can sync, change or remove).</summary>
    public bool AudioAdded { get; init; }
    public List<PartSummary> Parts { get; init; } = [];
    public List<string> Warnings { get; init; } = [];

    public string Key => $"{Path}#{Index}";

    /// <summary>What a built-in song's <see cref="Path"/> starts with: it is made in code, there is no file.</summary>
    public const string BuiltInPrefix = "builtin:";
    [JsonIgnore] public bool BuiltIn => Path.StartsWith(BuiltInPrefix, StringComparison.Ordinal);
}

/// <summary>A file the scan couldn't import, and why.</summary>
public sealed record LibraryError(string Path, string Message, bool Blocked);

/// <summary>
/// The songs under the user's song folders. A scan imports new and changed files on a background thread and caches a
/// summary per file (path, size, modification time) in a JSON file, so a later start lists songs without re-importing.
/// Files that were blocked (<see cref="SongImportBlockedException"/>, e.g. Rocksmith archives without keys) are retried
/// on every scan. Which formats it knows is up to the app (<see cref="ISongFormat"/>). Music the user added to a
/// chart without audio (<see cref="AddedAudioFile"/>, a file next to the chart) is part of the song it hands out.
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

    /// <summary>What the cache file holds; a file of another version is scanned again. 2: parts (were tracks), instruments by id.</summary>
    private const int CacheVersion = 3; // 3: songs without a title are called after their file
    internal sealed class CacheFile
    {
        public int Version { get; set; }
        public Dictionary<string, CachedFile> Files { get; set; } = [];
    }

    internal sealed record CachedFile(long Size, long Written, List<LibraryEntry> Songs, string? Error, bool Blocked)
    {
        /// <summary>The name <see cref="Blocked"/> had before 2026-11-17, read for migration only (never written).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool NeedsKeys { get; init; }

        [JsonIgnore] public bool Retry => Blocked || NeedsKeys;
    }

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

    private readonly Dictionary<string, (LibraryEntry Entry, Func<Song> Make)> _builtIn = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds a song made in code (an instrument's demo): it is opened like the files' songs, but listed apart
    /// (<see cref="BuiltIn"/>), so the app decides when to offer it. Call before the songs are shown.
    /// </summary>
    public LibraryEntry AddBuiltIn(string id, Func<Song> make)
    {
        var entry = Summarize(LibraryEntry.BuiltInPrefix + id, 0, make(), []);
        lock (_lock) _builtIn[entry.Path] = (entry, make);
        return entry;
    }

    /// <summary>Whether <paramref name="path"/> is a song file of a format the library reads.</summary>
    public bool Knows(string path) => _formats.FormatOf(path) is not null;

    /// <summary>The songs made in code.</summary>
    public IReadOnlyList<LibraryEntry> BuiltIn
    {
        get
        {
            lock (_lock) return [.. _builtIn.Values.Select(b => b.Entry)];
        }
    }

    public IReadOnlyList<LibraryError> Errors
    {
        get
        {
            lock (_lock) return [.. _files.Where(f => f.Value.Error is not null).Select(f => new LibraryError(f.Key, f.Value.Error!, f.Value.Blocked)).OrderBy(e => e.Path)];
        }
    }

    /// <summary>A file a scan imports: the format that reads it and every file the song is made of.</summary>
    public readonly record struct Candidate(string Path, ISongFormat Format, IReadOnlyList<string> Files);

    /// <summary>The files a scan looks at: song files, each song once (one Rocksmith XML per CDLC folder, notes.mid per RB3 folder).</summary>
    public IEnumerable<Candidate> Candidates(IEnumerable<string> folders)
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
                if (seen.Contains(full) || _formats.FormatOf(full) is not { } format) continue;
                // A song made of several files is offered once, by the first of them found.
                var parts = format.FilesOf(full);
                foreach (var part in parts) seen.Add(System.IO.Path.GetFullPath(part));
                seen.Add(full);
                yield return new Candidate(full, format, parts);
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
        foreach (var candidate in candidates)
        {
            var path = candidate.Path;
            var (size, written) = Stamp([.. candidate.Files, AddedAudioFile.PathFor(path)]);
            var reuse = !full && current.TryGetValue(path, out var cached) && cached.Size == size && cached.Written == written
                        && !cached.Retry;
            var file = next[path] = reuse ? current[path] : ImportFile(candidate, size, written);
            Interlocked.Increment(ref _done);
            lock (_lock) _files[path] = file; // songs appear while the scan runs; every reader takes the lock
        }
        lock (_lock) _files = next;
        Save();
        Scanned?.Invoke();
    }

    /// <summary>Size and last change of a song's files together.</summary>
    private static (long Size, long Written) Stamp(IReadOnlyList<string> files)
    {
        var all = files.Select(f => new FileInfo(f)).Where(f => f.Exists).ToList();
        return all.Count == 0 ? (0, 0) : (all.Sum(f => f.Length), all.Max(f => f.LastWriteTimeUtc.Ticks));
    }

    private static CachedFile ImportFile(Candidate candidate, long size, long written)
    {
        var (path, format, _) = candidate;
        var warnings = new List<string>();
        try
        {
            var songs = format.ImportNamed(path, warnings);
            for (var i = 0; i < songs.Count; i++) songs[i] = AddedAudioFile.Apply(songs[i], path, AddedAudioFile.Load(path, i), warnings);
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
        Path = path,
        Index = index,
        Format = song.Info.Format,
        Title = song.Info.Title,
        Artist = song.Info.Artist,
        Album = song.Info.Album,
        Year = song.Info.Year,
        Length = song.Length,
        HasAudio = song.Audio is not null,
        AudioAdded = song.Audio is { Added: true },
        Parts = [.. song.Parts.Select(PartSummary.Of)],
        Warnings = [.. warnings],
    };

    /// <summary>An entry's cover as its file holds it (<see cref="ISongFormat.Art"/>), or null. Reads the file: not for the UI thread.</summary>
    public byte[]? Art(LibraryEntry entry) => entry.BuiltIn ? null : _formats.FormatOf(entry.Path)?.Art(entry.Path, entry.Index);

    /// <summary>Imports an entry's song (for playing it), on the music the user added to it if there is any.</summary>
    public Song Open(LibraryEntry entry) =>
        entry.BuiltIn ? OpenChart(entry) : AddedAudioFile.Apply(OpenChart(entry), entry.Path, AddedAudioFile.Load(entry.Path, entry.Index));

    /// <summary>Imports an entry's song as its file has it, without added music (for syncing it to music).</summary>
    public Song OpenChart(LibraryEntry entry)
    {
        if (entry.BuiltIn)
        {
            Func<Song>? make;
            lock (_lock) make = _builtIn.TryGetValue(entry.Path, out var b) ? b.Make : null;
            return make?.Invoke() ?? throw new InvalidDataException("no such built-in song");
        }
        var warnings = new List<string>();
        var songs = _formats.Import(entry.Path, warnings);
        if (entry.Index >= songs.Count) throw new InvalidDataException("the file changed since the last scan; rescan");
        return songs[entry.Index];
    }

    /// <summary>Every song of a file as the file has it (a pack holds several): one read for all of them.</summary>
    public IReadOnlyList<Song> OpenFile(string path) => _formats.Import(path, []);

    /// <summary>
    /// Imports one file again, now (its added music changed), and tells <see cref="Scanned"/>. Waits for a running
    /// scan first.
    /// </summary>
    public void Reimport(string path)
    {
        _scan?.Wait();
        if (_formats.FormatOf(path) is not { } format) return;
        var files = format.FilesOf(path);
        var (size, written) = Stamp([.. files, AddedAudioFile.PathFor(path)]);
        var file = ImportFile(new Candidate(path, format, files), size, written);
        lock (_lock) _files[path] = file;
        Save();
        Scanned?.Invoke();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var cache = JsonSerializer.Deserialize(File.ReadAllText(_cachePath), LibraryJson.Default.CacheFile);
            if (cache is { Version: CacheVersion }) lock (_lock) _files = new(cache.Files, StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { /* scan again */ }
    }

    private void Save()
    {
        try
        {
            Dictionary<string, CachedFile> copy;
            lock (_lock) copy = new(_files);
            SafeFile.Write(_cachePath, JsonSerializer.Serialize(new CacheFile { Version = CacheVersion, Files = copy }, LibraryJson.Default.CacheFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* next start scans again */ }
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(SongLibrary.CacheFile))]
internal sealed partial class LibraryJson : JsonSerializerContext;
