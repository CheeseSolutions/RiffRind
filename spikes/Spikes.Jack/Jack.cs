using System.Runtime.InteropServices;

namespace Spikes.Jack;

/// <summary>Minimal libjack binding. On Fedora, libjack.so.0 is PipeWire's JACK implementation.</summary>
public static unsafe partial class Jack
{
    private const string Lib = "libjack.so.0";

    public const string DefaultAudioType = "32 bit float mono audio";

    [Flags]
    public enum PortFlags : uint { IsInput = 0x1, IsOutput = 0x2, IsPhysical = 0x4, CanMonitor = 0x8, IsTerminal = 0x10 }

    public enum LatencyMode { Capture = 0, Playback = 1 }

    [StructLayout(LayoutKind.Sequential)]
    public struct LatencyRange { public uint Min; public uint Max; }

    public const int NullOption = 0, NoStartServer = 0x01;

    // jack_client_open is variadic, but we only pass the fixed arguments. That is safe on x86-64 SysV and arm64.
    [LibraryImport(Lib, EntryPoint = "jack_client_open", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ClientOpen(string name, int options, out int status);

    [LibraryImport(Lib, EntryPoint = "jack_client_close")] public static partial int ClientClose(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_activate")] public static partial int Activate(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_deactivate")] public static partial int Deactivate(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_get_buffer_size")] public static partial uint GetBufferSize(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_set_buffer_size")] public static partial int SetBufferSize(nint client, uint frames);
    [LibraryImport(Lib, EntryPoint = "jack_get_sample_rate")] public static partial uint GetSampleRate(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_cpu_load")] public static partial float CpuLoad(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_get_time")] public static partial ulong GetTime();
    [LibraryImport(Lib, EntryPoint = "jack_frame_time")] public static partial uint FrameTime(nint client);
    [LibraryImport(Lib, EntryPoint = "jack_frames_since_cycle_start")] public static partial uint FramesSinceCycleStart(nint client);

    [LibraryImport(Lib, EntryPoint = "jack_get_cycle_times")]
    public static partial int GetCycleTimes(nint client, out uint currentFrames, out ulong currentUsecs, out ulong nextUsecs, out float periodUsecs);

    [LibraryImport(Lib, EntryPoint = "jack_set_process_callback")]
    public static partial int SetProcessCallback(nint client, delegate* unmanaged<uint, nint, int> callback, nint arg);

    [LibraryImport(Lib, EntryPoint = "jack_set_xrun_callback")]
    public static partial int SetXrunCallback(nint client, delegate* unmanaged<nint, int> callback, nint arg);

    [LibraryImport(Lib, EntryPoint = "jack_set_buffer_size_callback")]
    public static partial int SetBufferSizeCallback(nint client, delegate* unmanaged<uint, nint, int> callback, nint arg);

    [LibraryImport(Lib, EntryPoint = "jack_port_register", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint PortRegister(nint client, string name, string type, PortFlags flags, nuint bufferSize);

    [LibraryImport(Lib, EntryPoint = "jack_port_get_buffer")] public static partial float* PortGetBuffer(nint port, uint frames);
    [LibraryImport(Lib, EntryPoint = "jack_port_name")] private static partial byte* PortNameRaw(nint port);
    public static string PortName(nint port) => Marshal.PtrToStringUTF8((nint)PortNameRaw(port)) ?? "";

    [LibraryImport(Lib, EntryPoint = "jack_port_by_name", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint PortByName(nint client, string name);

    [LibraryImport(Lib, EntryPoint = "jack_port_get_latency_range")]
    public static partial void PortGetLatencyRange(nint port, LatencyMode mode, out LatencyRange range);

    [LibraryImport(Lib, EntryPoint = "jack_connect", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Connect(nint client, string source, string destination);

    [LibraryImport(Lib, EntryPoint = "jack_get_ports", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte** GetPortsRaw(nint client, string? namePattern, string? typePattern, PortFlags flags);

    [LibraryImport(Lib, EntryPoint = "jack_free")] private static partial void Free(void* ptr);

    public static List<string> GetPorts(nint client, string? namePattern, string? typePattern, PortFlags flags)
    {
        var result = new List<string>();
        var list = GetPortsRaw(client, namePattern, typePattern, flags);
        if (list == null) return result;
        for (var p = list; *p != null; p++) result.Add(Marshal.PtrToStringUTF8((nint)(*p))!);
        Free(list);
        return result;
    }
}

public static partial class Libc
{
    [LibraryImport("libc", EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SetEnvNative(string name, string value, int overwrite);

    /// <summary>Sets a variable in the native environment (Environment.SetEnvironmentVariable doesn't).</summary>
    public static void SetEnv(string name, string value, bool overwrite = true)
    {
        SetEnvNative(name, value, overwrite ? 1 : 0);
        Environment.SetEnvironmentVariable(name, value);
    }
}
