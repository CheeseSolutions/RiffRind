using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using RiffRind.Render;
using RiffRind.Songs.Library;

namespace RiffRind.App;

/// <summary>
/// Songs' covers as textures. A screen asks for a song's cover every frame it shows it: the first time, the picture
/// is fetched off the UI thread (from the folder of covers kept, else from the song's file, which is then kept there),
/// and until it is there, or when the song has none, the screen draws its placeholder. The covers shown longest ago
/// make room for new ones.
/// </summary>
internal sealed class AlbumArt(SongLibrary library, string folder, Renderer renderer)
{
    /// <summary>How many covers are kept as textures (256 pixels square each), and how many become one in a frame.</summary>
    private const int Kept = 160, PerFrame = 3;
    /// <summary>A file of this name marks a song without a cover, so its file isn't opened for one again.</summary>
    private const string NoneSuffix = ".none", PictureSuffix = ".art";

    private sealed class Cover
    {
        public TextureHandle Texture;
        public long Used;
        public bool Asked;
    }

    private readonly Dictionary<string, Cover> _covers = [];
    private readonly ConcurrentQueue<(string Key, Picture? Picture)> _decoded = new();
    private readonly ConcurrentStack<LibraryEntry> _wanted = new(); // the last asked first: what is on screen now
    private int _working;
    private long _frame;

    /// <summary>For stills: a cover is there in the frame it is first asked for.</summary>
    public bool Immediate { get; set; }

    /// <summary>The cover of <paramref name="entry"/>, or an invalid handle while it isn't there (or there is none).</summary>
    public TextureHandle Of(LibraryEntry entry)
    {
        if (entry.BuiltIn) return default;
        if (!_covers.TryGetValue(entry.Key, out var cover)) _covers[entry.Key] = cover = new Cover();
        cover.Used = _frame;
        if (cover.Asked) return cover.Texture;
        cover.Asked = true;
        if (Immediate)
        {
            if (Fetch(entry) is { } picture) cover.Texture = renderer.CreateTexture(picture);
            return cover.Texture;
        }
        _wanted.Push(entry);
        if (Interlocked.CompareExchange(ref _working, 1, 0) == 0) Task.Run(Work);
        return default;
    }

    /// <summary>Once a frame, on the UI thread: fetched covers become textures, old ones go.</summary>
    public void Update()
    {
        _frame++;
        for (var n = 0; n < PerFrame && _decoded.TryDequeue(out var done); n++)
            if (done.Picture is not null && _covers.TryGetValue(done.Key, out var cover)) cover.Texture = renderer.CreateTexture(done.Picture);
        if (_covers.Count <= Kept) return;
        // The one shown longest ago; asked for again, it is fetched again (from the folder: quick).
        string? oldest = null;
        var used = long.MaxValue;
        foreach (var (key, cover) in _covers)
            if (cover.Used < used) (oldest, used) = (key, cover.Used);
        if (oldest is null || used >= _frame - 1) return;
        renderer.Delete(_covers[oldest].Texture);
        _covers.Remove(oldest);
    }

    /// <summary>Before the window goes away.</summary>
    public void Release()
    {
        foreach (var cover in _covers.Values) renderer.Delete(cover.Texture);
        _covers.Clear();
    }

    private void Work()
    {
        do
        {
            while (_wanted.TryPop(out var entry)) _decoded.Enqueue((entry.Key, Fetch(entry)));
            Volatile.Write(ref _working, 0);
        }
        while (!_wanted.IsEmpty && Interlocked.CompareExchange(ref _working, 1, 0) == 0); // one asked for while stopping
    }

    /// <summary>The decoded cover, from the folder or the song's file; null when the song has none.</summary>
    private Picture? Fetch(LibraryEntry entry)
    {
        try
        {
            // By the file's name and time: a file that changed is read again.
            var stamp = $"{entry.Key}|{File.GetLastWriteTimeUtc(entry.Path).Ticks}";
            var name = Path.Combine(folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)), 0, 12));
            if (File.Exists(name + NoneSuffix)) return null;
            if (File.Exists(name + PictureSuffix)) return Picture.Decode(File.ReadAllBytes(name + PictureSuffix));
            var bytes = library.Art(entry);
            var picture = bytes is null ? null : Picture.Decode(bytes);
            Directory.CreateDirectory(folder);
            if (picture is null) File.WriteAllBytes(name + NoneSuffix, []);
            else File.WriteAllBytes(name + PictureSuffix, bytes!);
            return picture;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
