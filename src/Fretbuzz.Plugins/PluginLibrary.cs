using System.Reflection;
using System.Runtime.Loader;
using Fretbuzz.Sdk;

namespace Fretbuzz.Plugins;

/// <summary>An effect type found in a plugin assembly. <see cref="Key"/> ("assembly/id") is what presets store.</summary>
public sealed class PluginType
{
    internal PluginType(string key, string assembly, EffectInfo info, Type type, int generation)
    {
        Key = key;
        Assembly = assembly;
        // A copy made of SDK objects only: the plugin's own list (e.g. a compiler-generated type behind a collection
        // expression) would keep its assembly loaded for as long as anyone holds this description.
        Info = info with { Params = [.. info.Params.Select(p => p with { Choices = p.Choices is null ? null : [.. p.Choices] })] };
        _type = new WeakReference<Type>(type);
        Generation = generation;
    }

    public string Key { get; }
    public string Assembly { get; }
    public EffectInfo Info { get; }
    /// <summary>Increments each time the assembly is (re)loaded.</summary>
    public int Generation { get; }
    private readonly WeakReference<Type> _type; // weak: must not keep an unloaded context alive

    /// <summary>A new instance (control thread). Throws what the plugin's constructor throws.</summary>
    public Effect Create() =>
        _type.TryGetTarget(out var t) ? (Effect)Activator.CreateInstance(t)! : throw new InvalidOperationException($"{Key} was unloaded");
}

/// <summary>
/// The plugins in a folder: each <c>*.dll</c> directly in it, or <c>name/name.dll</c> in a subfolder (with its
/// dependencies next to it). Every assembly gets its own collectible load context, loaded from bytes so the file can be
/// rebuilt while it's loaded. <see cref="Update"/> (UI thread) reloads changed assemblies after a short quiet period.
/// </summary>
public sealed class PluginLibrary : IDisposable
{
    private readonly string _folder;
    private readonly FileSystemWatcher? _watcher;
    private readonly Dictionary<string, Loaded> _loaded = new(StringComparer.Ordinal); // by file path
    private readonly List<WeakReference> _unloading = [];
    private long _changedAt; // TickCount64 of the last file event, 0: none pending
    private int _generation;

    private sealed record Loaded(PluginLoadContext Context, string Assembly, DateTime Written, PluginType[] Types, string? Error);

    public PluginLibrary(string folder, bool watch = true)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
        if (watch)
        {
            _watcher = new FileSystemWatcher(folder, "*.dll") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            _watcher.Changed += (_, _) => Touch();
            _watcher.Created += (_, _) => Touch();
            _watcher.Deleted += (_, _) => Touch();
            _watcher.Renamed += (_, _) => Touch();
            _watcher.EnableRaisingEvents = true;
        }
        Rescan();
    }

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fretbuzz", "plugins");

    public string Folder => _folder;

    /// <summary>Raised (UI thread, from <see cref="Update"/> or <see cref="Rescan"/>) with the assemblies that were (re)loaded or removed.</summary>
    public event Action<IReadOnlyCollection<string>>? Reloaded;

    public IEnumerable<PluginType> Types => _loaded.Values.SelectMany(l => l.Types).OrderBy(t => t.Info.Category).ThenBy(t => t.Info.Name);

    /// <summary>Load errors by file (bad assembly, a plugin whose constructor throws…).</summary>
    public IEnumerable<(string File, string Error)> Errors => _loaded.Where(l => l.Value.Error is not null).Select(l => (l.Key, l.Value.Error!));

    public PluginType? Find(string key) => _loaded.Values.SelectMany(l => l.Types).FirstOrDefault(t => t.Key == key);

    /// <summary>Contexts that were unloaded but are still alive (something holds a plugin object).</summary>
    public int PendingUnloads
    {
        get
        {
            _unloading.RemoveAll(w => !w.IsAlive);
            return _unloading.Count;
        }
    }

    private void Touch() => Interlocked.Exchange(ref _changedAt, Environment.TickCount64);

    /// <summary>Call regularly on the UI thread: rescans 400 ms after the last file change.</summary>
    public void Update()
    {
        var at = Interlocked.Read(ref _changedAt);
        if (at == 0 || Environment.TickCount64 - at < 400) return;
        Interlocked.CompareExchange(ref _changedAt, 0, at);
        Rescan();
    }

    /// <summary>Loads new and changed assemblies, unloads removed ones. Returns the affected assembly names.</summary>
    public IReadOnlyCollection<string> Rescan()
    {
        var files = Candidates().ToHashSet(StringComparer.Ordinal);
        var changed = new List<string>();
        foreach (var path in _loaded.Keys.Where(p => !files.Contains(p)).ToList())
        {
            changed.Add(_loaded[path].Assembly);
            Unload(path);
        }
        foreach (var path in files)
        {
            DateTime written;
            try { written = File.GetLastWriteTimeUtc(path); }
            catch (IOException) { continue; }
            if (_loaded.TryGetValue(path, out var current) && current.Written == written) continue;
            if (current is not null) Unload(path);
            var loaded = Load(path, written);
            if (loaded is null) continue; // not a plugin (a dependency, or not .NET)
            _loaded[path] = loaded;
            changed.Add(loaded.Assembly);
        }
        if (changed.Count > 0) Reloaded?.Invoke(changed);
        return changed;
    }

    /// <summary><c>folder/*.dll</c> and <c>folder/name/name.dll</c>.</summary>
    private IEnumerable<string> Candidates()
    {
        if (!Directory.Exists(_folder)) yield break;
        foreach (var f in Directory.EnumerateFiles(_folder, "*.dll")) yield return Path.GetFullPath(f);
        foreach (var d in Directory.EnumerateDirectories(_folder))
        {
            var f = Path.Combine(d, Path.GetFileName(d) + ".dll");
            if (File.Exists(f)) yield return Path.GetFullPath(f);
        }
    }

    private Loaded? Load(string path, DateTime written)
    {
        byte[] bytes;
        try { bytes = ReadShared(path); }
        catch (IOException) { Touch(); return null; } // still being written: try again shortly
        catch (UnauthorizedAccessException e) { return Failed(path, written, e.Message); }

        var context = new PluginLoadContext(path);
        Assembly assembly;
        try
        {
            var pdb = Path.ChangeExtension(path, ".pdb");
            using var symbols = File.Exists(pdb) ? new MemoryStream(ReadShared(pdb)) : null;
            assembly = context.LoadFromStream(new MemoryStream(bytes), symbols);
        }
        catch (BadImageFormatException)
        {
            context.Unload();
            return null;
        }
        var name = assembly.GetName().Name ?? Path.GetFileNameWithoutExtension(path);
        if (!assembly.GetReferencedAssemblies().Any(a => a.Name == typeof(Effect).Assembly.GetName().Name))
        {
            context.Unload();
            return null; // doesn't use the SDK: not a plugin
        }

        var generation = ++_generation;
        var types = new List<PluginType>();
        var errors = new List<string>();
        Type[] exported;
        try { exported = assembly.GetExportedTypes(); }
        catch (Exception e) when (e is ReflectionTypeLoadException or FileNotFoundException or TypeLoadException)
        {
            context.Unload();
            return Failed(path, written, $"can't load its types: {e.Message}");
        }
        foreach (var type in exported)
        {
            if (type.IsAbstract || !typeof(Effect).IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) is null) continue;
            try
            {
                using var probe = (Effect)Activator.CreateInstance(type)!;
                var info = probe.Info;
                var key = $"{name}/{info.Id}";
                if (types.Any(t => t.Key == key)) { errors.Add($"{type.Name}: duplicate effect id \"{info.Id}\""); continue; }
                types.Add(new PluginType(key, name, info, type, generation));
            }
            catch (Exception e)
            {
                errors.Add($"{type.Name}: {(e is TargetInvocationException { InnerException: { } inner } ? inner.Message : e.Message)}");
            }
        }
        return new Loaded(context, name, written, [.. types], errors.Count > 0 ? string.Join("; ", errors) : null);
    }

    private static Loaded Failed(string path, DateTime written, string error) =>
        new(new PluginLoadContext(path), Path.GetFileNameWithoutExtension(path), written, [], error);

    private static byte[] ReadShared(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[f.Length];
        f.ReadExactly(bytes);
        return bytes;
    }

    private void Unload(string path)
    {
        if (!_loaded.Remove(path, out var loaded)) return;
        _unloading.Add(new WeakReference(loaded.Context));
        loaded.Context.Unload(); // completes once nothing references the plugin's types or objects
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        foreach (var path in _loaded.Keys.ToList()) Unload(path);
    }
}

/// <summary>
/// One plugin assembly's context. The SDK (and the framework) come from the host, so plugin effects are
/// <see cref="Effect"/>s the host understands; the plugin's own dependencies come from its folder.
/// </summary>
internal sealed class PluginLoadContext(string path) : AssemblyLoadContext(Path.GetFileName(path), isCollectible: true)
{
    private readonly AssemblyDependencyResolver? _resolver = File.Exists(path) ? new AssemblyDependencyResolver(path) : null;
    private static readonly string SdkName = typeof(Effect).Assembly.GetName().Name!;

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name == SdkName) return null; // shared with the host
        if (Default.Assemblies.Any(a => a.GetName().Name == name.Name)) return null;
        var file = _resolver?.ResolveAssemblyToPath(name) ?? Path.Combine(Path.GetDirectoryName(path)!, name.Name + ".dll");
        if (!File.Exists(file)) return null;
        using var stream = new MemoryStream(File.ReadAllBytes(file));
        return LoadFromStream(stream);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var file = _resolver?.ResolveUnmanagedDllToPath(unmanagedDllName);
        return file is null ? 0 : LoadUnmanagedDllFromPath(file);
    }
}
