using System.Runtime.InteropServices;

namespace Spikes.PipeWire;

/// <summary>
/// Minimal libpipewire-0.3 binding for a pw_filter with DSP (float32 mono) ports.
/// Struct offsets checked against the 1.6 headers (spa/node/io.h, pipewire/filter.h).
/// </summary>
public static unsafe partial class Pw
{
    private const string Lib = "libpipewire-0.3.so.0";

    public const uint DirectionInput = 0, DirectionOutput = 1;
    public const uint FilterFlagRtProcess = 1 << 2;
    public const uint PortFlagMapBuffers = 1 << 0;

    [LibraryImport(Lib, EntryPoint = "pw_init")] public static partial void Init(int* argc, byte*** argv);
    [LibraryImport(Lib, EntryPoint = "pw_get_library_version")] private static partial byte* GetLibraryVersionRaw();
    public static string LibraryVersion => Marshal.PtrToStringUTF8((nint)GetLibraryVersionRaw()) ?? "?";

    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_new", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint ThreadLoopNew(string name, nint props);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_get_loop")] public static partial nint ThreadLoopGetLoop(nint loop);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_start")] public static partial int ThreadLoopStart(nint loop);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_stop")] public static partial void ThreadLoopStop(nint loop);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_lock")] public static partial void ThreadLoopLock(nint loop);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_unlock")] public static partial void ThreadLoopUnlock(nint loop);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_destroy")] public static partial void ThreadLoopDestroy(nint loop);

    /// <summary>Parses "key=value key2=\"value with spaces\"" into a pw_properties.</summary>
    [LibraryImport(Lib, EntryPoint = "pw_properties_new_string", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint PropertiesNewString(string str);

    [LibraryImport(Lib, EntryPoint = "pw_filter_new_simple", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint FilterNewSimple(nint loop, string name, nint props, FilterEvents* events, nint data);

    [LibraryImport(Lib, EntryPoint = "pw_filter_add_port")]
    public static partial void* FilterAddPort(nint filter, uint direction, uint flags, nuint portDataSize, nint props, void** parameters, uint nParams);

    [LibraryImport(Lib, EntryPoint = "pw_filter_connect")]
    public static partial int FilterConnect(nint filter, uint flags, void** parameters, uint nParams);

    [LibraryImport(Lib, EntryPoint = "pw_filter_get_dsp_buffer")]
    public static partial float* FilterGetDspBuffer(void* portData, uint nSamples);

    [LibraryImport(Lib, EntryPoint = "pw_filter_get_node_id")] public static partial uint FilterGetNodeId(nint filter);
    [LibraryImport(Lib, EntryPoint = "pw_filter_disconnect")] public static partial int FilterDisconnect(nint filter);
    [LibraryImport(Lib, EntryPoint = "pw_filter_destroy")] public static partial void FilterDestroy(nint filter);

    /// <summary>struct pw_filter_events, PW_VERSION_FILTER_EVENTS = 1.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FilterEvents
    {
        public uint Version;
        public nint Destroy;
        public delegate* unmanaged<nint, int, int, byte*, void> StateChanged;
        public nint IoChanged;
        public nint ParamChanged;
        public nint AddBuffer;
        public nint RemoveBuffer;
        public delegate* unmanaged<nint, SpaIoPosition*, void> Process;
        public nint Drained;
        public nint Command;
    }

    /// <summary>The leading part of struct spa_io_position: its first member is struct spa_io_clock.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct SpaIoPosition
    {
        [FieldOffset(0)] public uint ClockFlags;
        [FieldOffset(4)] public uint ClockId;
        [FieldOffset(72)] public ulong Nsec;          // cycle start, CLOCK_MONOTONIC
        [FieldOffset(80)] public uint RateNum;
        [FieldOffset(84)] public uint RateDenom;
        [FieldOffset(88)] public ulong Position;
        [FieldOffset(96)] public ulong Duration;      // samples in this cycle
        [FieldOffset(104)] public long Delay;
        [FieldOffset(112)] public double RateDiff;
        [FieldOffset(120)] public ulong NextNsec;
        [FieldOffset(152)] public ulong Xrun;          // accumulated xrun duration

        public const uint ClockFlagXrunRecover = 1 << 1;
    }

    public static readonly string[] StateNames = ["error", "unconnected", "connecting", "paused", "streaming"];
}
