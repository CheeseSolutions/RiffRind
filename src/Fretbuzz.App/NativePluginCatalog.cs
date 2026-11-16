using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fretbuzz.App;

/// <summary>A CLAP or VST3 plugin found by a scan. <see cref="Key"/> ("clap:id", "vst3:class id") is what presets store.</summary>
public sealed record NativeEntry(string Format, string Path, string Id, string Name, string Vendor, string Version, bool IsEffect)
{
    public string Key => $"{Format}:{Id}";
}

/// <summary>
/// The CLAP and VST3 plugins installed in the standard folders. Each file is scanned in a child process
/// (<c>fretbuzz --scan-plugin path</c>), so a plugin that crashes while loading only takes the child down; results
/// are cached by file and modification time.
/// </summary>
public sealed class NativePluginCatalog
{
    private readonly string _cachePath;
    private readonly Func<string, string> _scanOne;
    private readonly Func<IEnumerable<string>> _folders;
    private Dictionary<string, CachedFile> _files = new(StringComparer.Ordinal);
    private readonly object _lock = new();
    private Task? _scan;
    private int _done, _total;

    public sealed record CachedFile(long Written, List<NativeEntry> Plugins, string? Error);

    /// <param name="scanOne">Scans one file and returns the engine's scan answer (JSON); default: a child process.</param>
    /// <param name="folders">Where to look; default: the platform's standard plugin folders.</param>
    public NativePluginCatalog(string cachePath, Func<string, string>? scanOne = null, Func<IEnumerable<string>>? folders = null)
    {
        _cachePath = cachePath;
        _scanOne = scanOne ?? ScanInChildProcess;
        _folders = folders ?? StandardFolders;
        Load();
    }

    public static string DefaultCachePath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Settings.DefaultPath)!, "native-plugins.json");

    public bool Scanning => _scan is { IsCompleted: false };
    public (int Done, int Total) Progress => (Volatile.Read(ref _done), Volatile.Read(ref _total));

    /// <summary>Raised (on the scan thread) when a scan finished.</summary>
    public event Action? Scanned;

    public IReadOnlyList<NativeEntry> Plugins
    {
        get
        {
            lock (_lock) return [.. _files.Values.SelectMany(f => f.Plugins).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        }
    }

    public IReadOnlyList<(string Path, string Error)> Errors
    {
        get
        {
            lock (_lock) return [.. _files.Where(f => f.Value.Error is not null).Select(f => (f.Key, f.Value.Error!))];
        }
    }

    public NativeEntry? Find(string key)
    {
        lock (_lock) return _files.Values.SelectMany(f => f.Plugins).FirstOrDefault(p => p.Key == key);
    }

    /// <summary>Standard folders: CLAP and VST3 per platform, plus CLAP_PATH.</summary>
    public static IEnumerable<string> StandardFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var list = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            list.AddRange([System.IO.Path.Combine(common, "CLAP"), System.IO.Path.Combine(local, "Programs", "Common", "CLAP"), System.IO.Path.Combine(common, "VST3")]);
        }
        else if (OperatingSystem.IsMacOS())
            list.AddRange(["/Library/Audio/Plug-Ins/CLAP", System.IO.Path.Combine(home, "Library/Audio/Plug-Ins/CLAP"),
                           "/Library/Audio/Plug-Ins/VST3", System.IO.Path.Combine(home, "Library/Audio/Plug-Ins/VST3")]);
        else
            list.AddRange([System.IO.Path.Combine(home, ".clap"), "/usr/lib/clap", "/usr/lib64/clap", "/usr/local/lib/clap",
                           System.IO.Path.Combine(home, ".vst3"), "/usr/lib/vst3", "/usr/lib64/vst3", "/usr/local/lib/vst3"]);
        if (Environment.GetEnvironmentVariable("CLAP_PATH") is { Length: > 0 } extra)
            list.AddRange(extra.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        return list.Distinct();
    }

    /// <summary>The .clap files and .vst3 bundles under the folders (not looking inside bundles).</summary>
    public static IEnumerable<string> Candidates(IEnumerable<string> folders)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            var pending = new Stack<string>([folder]);
            while (pending.Count > 0)
            {
                var dir = pending.Pop();
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(dir); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                foreach (var entry in entries)
                {
                    var plugin = entry.EndsWith(".clap", StringComparison.OrdinalIgnoreCase) || entry.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase);
                    if (plugin) { if (seen.Add(System.IO.Path.GetFullPath(entry))) yield return System.IO.Path.GetFullPath(entry); }
                    else if (Directory.Exists(entry)) pending.Push(entry);
                }
            }
        }
    }

    /// <summary>Starts a background scan of new and changed files (<paramref name="full"/>: all files).</summary>
    public void Rescan(bool full = false)
    {
        if (Scanning) return;
        _scan = Task.Run(() => Scan(full));
    }

    /// <summary>Waits for a running scan (tests, the --scan command).</summary>
    public void Wait() => _scan?.Wait();

    private void Scan(bool full)
    {
        var candidates = Candidates(_folders()).ToList();
        Dictionary<string, CachedFile> current;
        lock (_lock) current = new(_files, StringComparer.Ordinal);
        var next = new Dictionary<string, CachedFile>(StringComparer.Ordinal);
        Volatile.Write(ref _total, candidates.Count);
        Volatile.Write(ref _done, 0);
        foreach (var path in candidates)
        {
            var written = Written(path);
            next[path] = !full && current.TryGetValue(path, out var cached) && cached.Written == written ? cached : ScanFile(path, written);
            Interlocked.Increment(ref _done);
            lock (_lock) _files = new Dictionary<string, CachedFile>(_files, StringComparer.Ordinal) { [path] = next[path] }; // show results as they come
        }
        lock (_lock) _files = next;
        Save();
        Scanned?.Invoke();
    }

    private static long Written(string path) =>
        Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path).Ticks ^ Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty().Max()
                               : File.GetLastWriteTimeUtc(path).Ticks;

    private CachedFile ScanFile(string path, long written)
    {
        string answer;
        try { answer = _scanOne(path); }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
        {
            return new CachedFile(written, [], e.Message);
        }
        try
        {
            var json = JsonNode.Parse(answer) as JsonObject ?? throw new JsonException("not an object");
            if ((string?)json["error"] is { } error) return new CachedFile(written, [], error);
            var plugins = json["plugins"]!.AsArray().Select(p => new NativeEntry((string)p!["format"]!, path, (string)p["id"]!,
                (string)p["name"]!, (string?)p["vendor"] ?? "", (string?)p["version"] ?? "", (bool?)p["effect"] ?? true)).ToList();
            return new CachedFile(written, plugins, null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException or FormatException)
        {
            return new CachedFile(written, [], $"unreadable scan result: {e.Message}");
        }
    }

    /// <summary>The line the scanner prints its answer on (plugins may print their own text too).</summary>
    public const string ScanMarker = "FRETBUZZ-SCAN ";

    /// <summary>Runs <c>fretbuzz --scan-plugin path</c> and returns its answer.</summary>
    public static string ScanInChildProcess(string path)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("can't find the app's executable");
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (System.IO.Path.GetFileNameWithoutExtension(exe) == "dotnet") info.ArgumentList.Add(typeof(NativePluginCatalog).Assembly.Location);
        info.ArgumentList.Add("--scan-plugin");
        info.ArgumentList.Add(path);
        using var child = Process.Start(info) ?? throw new InvalidOperationException("couldn't start the scanner");
        var output = child.StandardOutput.ReadToEndAsync();
        _ = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(20_000))
        {
            try { child.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new TimeoutException("the plugin took more than 20 s to load");
        }
        var line = output.Result.Split('\n').LastOrDefault(l => l.StartsWith(ScanMarker, StringComparison.Ordinal));
        if (line is null)
            throw new InvalidOperationException(child.ExitCode == 0 ? "the scanner printed nothing" : $"the plugin crashed while loading (exit code {child.ExitCode})");
        return line[ScanMarker.Length..].Trim();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var cache = JsonSerializer.Deserialize(File.ReadAllText(_cachePath), CatalogJson.Default.DictionaryStringCachedFile);
            if (cache is not null) lock (_lock) _files = new(cache, StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { /* rescan */ }
    }

    private void Save()
    {
        try
        {
            Dictionary<string, CachedFile> copy;
            lock (_lock) copy = new(_files);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_cachePath)!);
            File.WriteAllText(_cachePath, JsonSerializer.Serialize(copy, CatalogJson.Default.DictionaryStringCachedFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the next start scans again */ }
    }
}

[System.Text.Json.Serialization.JsonSourceGenerationOptions(WriteIndented = true)]
[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, NativePluginCatalog.CachedFile>))]
internal sealed partial class CatalogJson : System.Text.Json.Serialization.JsonSerializerContext;
