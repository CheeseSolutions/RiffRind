using System.Runtime.InteropServices;

namespace RiffRind.Audio.PluginFormats;

/// <summary>
/// The engine's native plugin instances by id, plus the main loop services plugins ask for (timers, file
/// descriptors). Control-thread API: call it from one thread (the plugins' main thread).
/// </summary>
public static unsafe class NativePlugins
{
    public const int MaxInstances = 32;
    private static readonly NativePlugin?[] Instances = new NativePlugin?[MaxInstances];
    private static int _mainThread = -1;

    [ThreadStatic] internal static bool AudioThread;

    public static bool IsMainThread => Environment.CurrentManagedThreadId == Volatile.Read(ref _mainThread);
    public static bool IsAudioThread => AudioThread;

    /// <summary>Tests: xUnit may run test classes on different threads; each class makes its own thread the main one.</summary>
    internal static void RebindMainThreadForTests() => Volatile.Write(ref _mainThread, Environment.CurrentManagedThreadId);

    /// <summary>Fixes the main thread (the first control-thread call does it).</summary>
    public static void BindMainThread()
    {
        if (_mainThread == -1) _mainThread = Environment.CurrentManagedThreadId;
    }

    /// <summary>The plugins in a .clap file or .vst3 bundle. Throws for a file that is neither or can't be loaded.</summary>
    public static List<NativePluginDescription> Describe(string path)
    {
        if (path.EndsWith(".clap", StringComparison.OrdinalIgnoreCase)) return ClapModule.Load(path).Describe(path);
        if (path.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)) return Vst3Module.Load(path).Describe(path);
        throw new ArgumentException($"{Path.GetFileName(path)} is neither a .clap nor a .vst3");
    }

    public static int Create(PluginFormat format, string path, string pluginId, out string? error)
    {
        BindMainThread();
        var id = Array.IndexOf(Instances, null);
        if (id < 0) { error = $"at most {MaxInstances} native plugins"; return -1; }
        NativePlugin? plugin;
        try
        {
            plugin = format switch
            {
                PluginFormat.Clap => ClapPlugin.Create(path, pluginId, out error),
                _ => Vst3Plugin.Create(path, pluginId, out error),
            };
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException)
        {
            error = e.Message;
            return -1;
        }
        if (plugin is null) return -1;
        Volatile.Write(ref Instances[id], plugin);
        return id;
    }

    public static NativePlugin? Get(int id) => (uint)id < MaxInstances ? Volatile.Read(ref Instances[id]) : null;

    public static IEnumerable<(int Id, NativePlugin Plugin)> All()
    {
        for (var i = 0; i < MaxInstances; i++)
            if (Volatile.Read(ref Instances[i]) is { } p) yield return (i, p);
    }

    /// <summary>Destroys an instance. A chain block still using it passes its input through.</summary>
    public static void Destroy(int id)
    {
        if (Get(id) is not { } plugin) return;
        Volatile.Write(ref Instances[id], null);
        plugin.Dispose();
    }

    public static void DestroyAll()
    {
        for (var i = 0; i < MaxInstances; i++) Destroy(i);
    }

    /// <summary>Control thread, regularly (each UI frame): timers, file descriptors, plugin callbacks, windows.</summary>
    public static void Idle()
    {
        BindMainThread();
        MainLoop.Run();
        for (var i = 0; i < MaxInstances; i++) Volatile.Read(ref Instances[i])?.Idle();
    }
}

/// <summary>Timers and file descriptors registered by plugins, serviced from <see cref="NativePlugins.Idle"/>.</summary>
internal static unsafe partial class MainLoop
{
    private sealed record Timer(uint Id, object Owner, Action<uint> Fire, long PeriodMs) { public long Due; }
    private sealed record Fd(int Handle, object Owner, Action<int, int> Fire) { public int Flags; }

    private static readonly List<Timer> Timers = [];
    private static readonly List<Fd> Fds = [];
    private static uint _nextTimer = 1;

    public static uint AddTimer(object owner, uint periodMs, Action<uint> fire)
    {
        var t = new Timer(_nextTimer++, owner, fire, Math.Max(1, periodMs)) { Due = Environment.TickCount64 + Math.Max(1, periodMs) };
        Timers.Add(t);
        return t.Id;
    }

    public static bool RemoveTimer(object owner, uint id) => Timers.RemoveAll(t => t.Id == id && t.Owner == owner) > 0;

    public static bool AddFd(object owner, int fd, int flags, Action<int, int> fire)
    {
        if (Fds.Any(f => f.Handle == fd && f.Owner == owner)) return false;
        Fds.Add(new Fd(fd, owner, fire) { Flags = flags });
        return true;
    }

    public static bool ModifyFd(object owner, int fd, int flags)
    {
        var f = Fds.FirstOrDefault(f => f.Handle == fd && f.Owner == owner);
        if (f is null) return false;
        f.Flags = flags;
        return true;
    }

    public static bool RemoveFd(object owner, int fd) => Fds.RemoveAll(f => f.Handle == fd && f.Owner == owner) > 0;

    /// <summary>Everything an instance registered (it's being destroyed).</summary>
    public static void RemoveAll(object owner)
    {
        Timers.RemoveAll(t => t.Owner == owner);
        Fds.RemoveAll(f => f.Owner == owner);
    }

    public static int TimerCount => Timers.Count;

    public static void Run()
    {
        var now = Environment.TickCount64;
        foreach (var t in Timers.ToArray())
        {
            if (now < t.Due || !Timers.Contains(t)) continue;
            t.Due = now + t.PeriodMs;
            t.Fire(t.Id);
        }
        if (Fds.Count == 0 || OperatingSystem.IsWindows()) return;
        var fds = Fds.ToArray();
        var polls = stackalloc PollFd[fds.Length];
        for (var i = 0; i < fds.Length; i++)
            polls[i] = new PollFd { Fd = fds[i].Handle, Events = (short)(((fds[i].Flags & 1) != 0 ? 0x1 : 0) | ((fds[i].Flags & 2) != 0 ? 0x4 : 0)) };
        if (poll(polls, (nuint)fds.Length, 0) <= 0) return;
        for (var i = 0; i < fds.Length; i++)
        {
            var r = polls[i].Revents;
            if (r == 0 || !Fds.Contains(fds[i])) continue;
            var flags = ((r & 0x1) != 0 ? 1 : 0) | ((r & 0x4) != 0 ? 2 : 0) | ((r & (0x8 | 0x10 | 0x20)) != 0 ? 4 : 0);
            fds[i].Fire(fds[i].Handle, flags);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events, Revents; }

    [LibraryImport("libc")]
    private static partial int poll(PollFd* fds, nuint count, int timeout);
}
