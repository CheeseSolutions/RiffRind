using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Learn;
using Fretbuzz.Learn.Index;
using Fretbuzz.Music;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>A place in a song for a lesson's "In your songs" step: a section of a part, what it holds, how well it fits.</summary>
public sealed record SongLink(LibraryEntry Entry, string Part, SectionFacts Section, Text What, double Score, bool Played, bool Playable)
{
    /// <summary>The section's name as a kind of section: without the number charts add ("Solo2" is "Solo").</summary>
    public string SectionKind => Section.Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ');
}

/// <summary>
/// The song index for lessons (docs/learn.md §7): <see cref="SongFacts"/> per song of the library, built in the
/// background after each scan (only new or changed songs are read, each file once; ~25 s for the ~1,070 songs of 874 files the first time) and kept
/// in <c>learn-index.json</c> beside the library's cache. <see cref="Find"/> ranks the sections that answer a lesson's
/// queries for a player. Nothing leaves the machine.
/// </summary>
public sealed class LearnIndex
{
    private const int Version = 7; // 7: instruments by id; 4: chords named with 7♯9, 7♭9, m9, maj9, 11, 13; 5: ♭vii° in minor; 6: keys as values, preset tuning names, chords spelled for the key
    private readonly string _path;
    private readonly SongLibrary _library;
    private readonly ProgressStore _progress;
    private readonly object _lock = new();
    private Dictionary<string, Cached> _songs = [];
    private Task? _build;
    private int _done, _total;
    /// <summary>A build runs (<see cref="_running"/>) and another was asked for meanwhile (<see cref="_again"/>): both under <see cref="_lock"/>.</summary>
    private bool _running, _again;
    private bool _loaded; // (the build task's own)

    public LearnIndex(string path, SongLibrary library, ProgressStore progress)
    {
        _path = path;
        _library = library;
        _progress = progress;
        library.Scanned += () => Build();
        if (!library.Scanning) Build(); // the scan may have ended before the index was made
    }

    /// <summary>Songs still being read, and how far it is.</summary>
    public bool Building { get { lock (_lock) return _running; } }
    public (int Done, int Total) Progress => (Volatile.Read(ref _done), Volatile.Read(ref _total));
    /// <summary>Changes when songs were added to the index (the screens ask again).</summary>
    public int Count { get { lock (_lock) return _songs.Count; } }

    public sealed class Cached
    {
        public long Size { get; set; }
        public long Time { get; set; }
        public SongFacts Facts { get; set; } = new();
    }

    public sealed class File
    {
        public int Version { get; set; }
        public Dictionary<string, Cached> Songs { get; set; } = [];
    }

    private void Load()
    {
        try
        {
            if (!System.IO.File.Exists(_path)) return;
            var file = JsonSerializer.Deserialize(System.IO.File.ReadAllText(_path), LearnIndexJson.Default.File);
            if (file is { Version: Version }) _songs = file.Songs;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    private void Save()
    {
        try
        {
            File file;
            lock (_lock) file = new File { Version = Version, Songs = new Dictionary<string, Cached>(_songs) };
            var temp = _path + ".tmp";
            System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(file, LearnIndexJson.Default.File));
            System.IO.File.Move(temp, _path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static (long, long) Stamp(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : (0, 0);
    }

    /// <summary>Reads the songs the index doesn't have yet (or that changed) in the background; drops the ones gone.</summary>
    public void Build()
    {
        lock (_lock)
        {
            // (A build that runs reads the library again when it is done.)
            if (_running) { _again = true; return; }
            _running = true;
        }
        var entries = _library.Songs.ToArray();
        _build = Task.Run(() =>
        {
            try { Run(entries); }
            catch
            {
                lock (_lock) _running = false;
                throw;
            }
        });
    }

    private void Run(LibraryEntry[] entries)
    {
        if (!_loaded) { Load(); _loaded = true; } // read off the UI thread: the file is several megabytes
        while (true)
        {
            var todo = new List<LibraryEntry>();
            lock (_lock)
            {
                var keep = entries.Select(e => e.Key).ToHashSet();
                foreach (var gone in _songs.Keys.Where(k => !keep.Contains(k)).ToList()) _songs.Remove(gone);
                foreach (var e in entries)
                    if (!_songs.TryGetValue(e.Key, out var c) || (c.Size, c.Time) != Stamp(e.Path)) todo.Add(e);
            }
            _done = 0;
            _total = todo.Count;
            var sinceSave = 0;
            // A file is read once for all its songs (a pack holds several).
            Parallel.ForEach(todo.GroupBy(e => e.Path), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, file =>
            {
                IReadOnlyList<Song> songs = [];
                try { songs = _library.OpenFile(file.Key); }
                catch (Exception e) when (e is not OutOfMemoryException) { } // a file that can't be read isn't in the index
                var (size, time) = Stamp(file.Key);
                foreach (var entry in file)
                {
                    try
                    {
                        if (entry.Index < songs.Count)
                        {
                            var facts = SongFacts.Of(songs[entry.Index]);
                            lock (_lock) _songs[entry.Key] = new Cached { Size = size, Time = time, Facts = facts };
                        }
                    }
                    catch (Exception e) when (e is not OutOfMemoryException) { }
                    Interlocked.Increment(ref _done);
                }
                if (Interlocked.Increment(ref sinceSave) % 200 == 0) Save();
            });
            if (todo.Count > 0) Save();
            lock (_lock)
            {
                if (!_again) { _running = false; return; }
                _again = false;
            }
            entries = _library.Songs.ToArray();
        }
    }

    /// <summary>
    /// The sections of the player's songs that answer <paramref name="queries"/>, best first, one per song, at most
    /// <paramref name="count"/>: for <paramref name="context"/>'s instrument, ranked by how much the section is about it,
    /// how plain it is (<paramref name="plain"/>: how much other techniques count against it, <see cref="CheckOutStep.Plain"/>),
    /// whether it can be played as the gear is tuned, has audio, was played before (a mix of known and new songs) and how
    /// hard it is; different artists first.
    /// </summary>
    /// <param name="audio">Only songs with their own audio.</param>
    public IReadOnlyList<SongLink> Find(IReadOnlyList<LinkQuery> queries, LessonContext context, string profileId, int count = 12, double plain = 1, bool audio = false)
    {
        Dictionary<string, LibraryEntry> entries = [];
        foreach (var e in _library.Songs) entries.TryAdd(e.Key, e);
        KeyValuePair<string, Cached>[] songs;
        lock (_lock) songs = [.. _songs];
        var played = _progress.Of(profileId).Parts;

        var best = new List<SongLink>();
        foreach (var (key, cached) in songs)
        {
            if (!entries.TryGetValue(key, out var entry) || (audio && !entry.HasAudio)) continue;
            SongLink? top = null;
            var songPlayed = played.Keys.Any(k => k.StartsWith(key + "|", StringComparison.Ordinal));
            foreach (var part in cached.Facts.Parts)
            {
                if ((part.Instrument == Instrument.Bass) != context.IsBass) continue;
                var tuned = part.Tuning.AsSpan().SequenceEqual(context.Tuning);
                var close = tuned || (part.Tuning.Length == context.Tuning.Length && part.Tuning.Zip(context.Tuning).Count(x => x.First != x.Second) <= 1);
                if (part.Tuning.Length > context.Strings) continue;
                var partPlayed = songPlayed || (played.TryGetValue(SongTones.Key(entry, part.Name), out var progress) && progress.Plays > 0);
                foreach (var section in part.Sections)
                    foreach (var query in queries)
                    {
                        if (query.Chords && part.Instrument == Instrument.Bass) continue;
                        var weight = query.Weight(section);
                        if (weight <= 0) continue;
                        var score = 2 * weight
                            + (tuned ? 1 : close ? 0.5 : 0)
                            + (entry.HasAudio ? 0.3 : 0)
                            + (partPlayed ? 0.4 : 0)
                            // Plainer and slower for simpler lessons: a palm-muted riff is no first example of power chords.
                            - 2 * plain * section.Extra(query.Topic)
                            - Math.Max(0, section.NotesPerSecond - (6 - 2 * plain)) * 0.15
                            - (part.IsAlternate ? 0.2 : 0);
                        if (top is null || score > top.Score)
                            top = new SongLink(entry, part.Name, section, query.What(section), score, partPlayed, tuned || close);
                    }
            }
            if (top is not null) best.Add(top);
        }
        best.Sort((a, b) => b.Score.CompareTo(a.Score));

        // The first three: different artists, and a song not played yet among them when there is one.
        var result = new List<SongLink>();
        var artists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in best)
        {
            if (result.Count >= 3) break;
            if (artists.Add(link.Entry.Artist)) result.Add(link);
        }
        if (result.Count == 3 && result.All(l => l.Played) && best.FirstOrDefault(l => !l.Played && !result.Contains(l)) is { } fresh)
            result[2] = fresh;
        foreach (var link in best)
        {
            if (result.Count >= count) break;
            if (!result.Contains(link)) result.Add(link);
        }
        return result;
    }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(LearnIndex.File))]
internal sealed partial class LearnIndexJson : JsonSerializerContext;
