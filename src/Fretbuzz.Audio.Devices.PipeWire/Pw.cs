using System.Runtime.InteropServices;

namespace Fretbuzz.Audio.Devices.PipeWire;

/// <summary>
/// Hand-written libpipewire-0.3 binding: thread loop, context/core, registry, link creation and pw_filter.
/// Struct offsets and vtable slots are checked against the 1.6 headers by <c>tools/pw-offsets.c</c>;
/// the expected values are pinned in <see cref="Layout"/> and asserted by tests.
/// </summary>
internal static unsafe partial class Pw
{
    private const string Lib = "libpipewire-0.3.so.0";

    public const uint DirectionInput = 0, DirectionOutput = 1;
    public const uint FilterFlagRtProcess = 1 << 2;
    public const uint PortFlagMapBuffers = 1 << 0;
    public const uint IdCore = 0;
    public const uint IdInvalid = 0xffffffff;
    public const uint ParamLatency = 15;

    public const string TypeNode = "PipeWire:Interface:Node";
    public const string TypePort = "PipeWire:Interface:Port";
    public const string TypeLink = "PipeWire:Interface:Link";
    public const uint VersionRegistry = 3, VersionLink = 3, VersionPort = 3;

    /// <summary>Offsets from the 1.6 headers (see tools/pw-offsets.c).</summary>
    public static class Layout
    {
        public const int InterfaceFuncs = 16, InterfaceData = 24;
        public const int CoreAddListener = 8, CoreSync = 24, CoreGetRegistry = 48, CoreCreateObject = 56;
        public const int RegistryAddListener = 8, RegistryBind = 16;
        public const int PortAddListener = 8, PortSubscribeParams = 16;
        public const int PortEventsSize = 24;
        public const int HookSize = 48;
        public const int CoreEventsSize = 80, RegistryEventsSize = 24, FilterEventsSize = 80;
    }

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
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_signal")] public static partial void ThreadLoopSignal(nint loop, [MarshalAs(UnmanagedType.U1)] bool waitForAccept);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_timed_wait")] public static partial int ThreadLoopTimedWait(nint loop, int waitMaxSec);
    [LibraryImport(Lib, EntryPoint = "pw_thread_loop_destroy")] public static partial void ThreadLoopDestroy(nint loop);

    [LibraryImport(Lib, EntryPoint = "pw_context_new")] public static partial nint ContextNew(nint loop, nint props, nuint userDataSize);
    [LibraryImport(Lib, EntryPoint = "pw_context_destroy")] public static partial void ContextDestroy(nint context);
    [LibraryImport(Lib, EntryPoint = "pw_context_connect")] public static partial nint ContextConnect(nint context, nint props, nuint userDataSize);
    [LibraryImport(Lib, EntryPoint = "pw_core_disconnect")] public static partial int CoreDisconnect(nint core);
    [LibraryImport(Lib, EntryPoint = "pw_proxy_destroy")] public static partial void ProxyDestroy(nint proxy);

    /// <summary>Parses "key=value key2=\"value with spaces\"" into a pw_properties.</summary>
    [LibraryImport(Lib, EntryPoint = "pw_properties_new_string", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint PropertiesNewString(string str);

    [LibraryImport(Lib, EntryPoint = "pw_filter_new", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint FilterNew(nint core, string name, nint props);
    [LibraryImport(Lib, EntryPoint = "pw_filter_add_listener")]
    public static partial void FilterAddListener(nint filter, void* hook, FilterEvents* events, nint data);
    [LibraryImport(Lib, EntryPoint = "pw_filter_add_port")]
    public static partial void* FilterAddPort(nint filter, uint direction, uint flags, nuint portDataSize, nint props, void** parameters, uint nParams);
    [LibraryImport(Lib, EntryPoint = "pw_filter_connect")]
    public static partial int FilterConnect(nint filter, uint flags, void** parameters, uint nParams);
    [LibraryImport(Lib, EntryPoint = "pw_filter_get_dsp_buffer")]
    public static partial float* FilterGetDspBuffer(void* portData, uint nSamples);
    [LibraryImport(Lib, EntryPoint = "pw_filter_get_node_id")] public static partial uint FilterGetNodeId(nint filter);
    [LibraryImport(Lib, EntryPoint = "pw_filter_disconnect")] public static partial int FilterDisconnect(nint filter);
    [LibraryImport(Lib, EntryPoint = "pw_filter_destroy")] public static partial void FilterDestroy(nint filter);

    // --- spa_interface method calls (static inline in the C headers) ---

    private static nint Funcs(nint iface) => *(nint*)(iface + Layout.InterfaceFuncs);
    private static nint Data(nint iface) => *(nint*)(iface + Layout.InterfaceData);

    public static int CoreAddListener(nint core, void* hook, CoreEvents* events, nint data) =>
        (*(delegate* unmanaged<nint, void*, CoreEvents*, nint, int>*)(Funcs(core) + Layout.CoreAddListener))(Data(core), hook, events, data);

    public static int CoreSync(nint core, uint id, int seq) =>
        (*(delegate* unmanaged<nint, uint, int, int>*)(Funcs(core) + Layout.CoreSync))(Data(core), id, seq);

    public static nint CoreGetRegistry(nint core) =>
        (*(delegate* unmanaged<nint, uint, nuint, nint>*)(Funcs(core) + Layout.CoreGetRegistry))(Data(core), VersionRegistry, 0);

    public static nint CoreCreateObject(nint core, byte* factory, byte* type, uint version, SpaDict* props) =>
        (*(delegate* unmanaged<nint, byte*, byte*, uint, SpaDict*, nuint, nint>*)(Funcs(core) + Layout.CoreCreateObject))(
            Data(core), factory, type, version, props, 0);

    public static int RegistryAddListener(nint registry, void* hook, RegistryEvents* events, nint data) =>
        (*(delegate* unmanaged<nint, void*, RegistryEvents*, nint, int>*)(Funcs(registry) + Layout.RegistryAddListener))(Data(registry), hook, events, data);

    public static nint RegistryBind(nint registry, uint id, byte* type, uint version) =>
        (*(delegate* unmanaged<nint, uint, byte*, uint, nuint, nint>*)(Funcs(registry) + Layout.RegistryBind))(Data(registry), id, type, version, 0);

    public static int PortAddListener(nint port, void* hook, PortEvents* events, nint data) =>
        (*(delegate* unmanaged<nint, void*, PortEvents*, nint, int>*)(Funcs(port) + Layout.PortAddListener))(Data(port), hook, events, data);

    public static int PortSubscribeParams(nint port, uint* ids, uint count) =>
        (*(delegate* unmanaged<nint, uint*, uint, int>*)(Funcs(port) + Layout.PortSubscribeParams))(Data(port), ids, count);

    [StructLayout(LayoutKind.Sequential)]
    public struct SpaDict { public uint Flags; public uint NItems; public SpaDictItem* Items; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SpaDictItem { public byte* Key; public byte* Value; }

    public static Dictionary<string, string> ToDictionary(SpaDict* dict)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (dict == null) return result;
        for (var i = 0; i < dict->NItems; i++)
        {
            var key = Marshal.PtrToStringUTF8((nint)dict->Items[i].Key);
            if (key is not null) result[key] = Marshal.PtrToStringUTF8((nint)dict->Items[i].Value) ?? "";
        }
        return result;
    }

    /// <summary>struct pw_core_events, PW_VERSION_CORE_EVENTS = 1.</summary>
    [StructLayout(LayoutKind.Explicit, Size = Layout.CoreEventsSize)]
    public struct CoreEvents
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(16)] public delegate* unmanaged<nint, uint, int, void> Done;
        [FieldOffset(32)] public delegate* unmanaged<nint, uint, int, int, byte*, void> Error;
    }

    /// <summary>struct pw_registry_events, PW_VERSION_REGISTRY_EVENTS = 0.</summary>
    [StructLayout(LayoutKind.Explicit, Size = Layout.RegistryEventsSize)]
    public struct RegistryEvents
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(8)] public delegate* unmanaged<nint, uint, uint, byte*, uint, SpaDict*, void> Global;
        [FieldOffset(16)] public delegate* unmanaged<nint, uint, void> GlobalRemove;
    }

    /// <summary>struct pw_port_events, PW_VERSION_PORT_EVENTS = 0.</summary>
    [StructLayout(LayoutKind.Explicit, Size = Layout.PortEventsSize)]
    public struct PortEvents
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(16)] public delegate* unmanaged<nint, int, uint, uint, uint, byte*, void> Param;
    }

    /// <summary>struct pw_filter_events, PW_VERSION_FILTER_EVENTS = 1.</summary>
    [StructLayout(LayoutKind.Explicit, Size = Layout.FilterEventsSize)]
    public struct FilterEvents
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(16)] public delegate* unmanaged<nint, int, int, byte*, void> StateChanged;
        [FieldOffset(56)] public delegate* unmanaged<nint, SpaIoPosition*, void> Process;
    }

    /// <summary>The leading part of struct spa_io_position: its first member is struct spa_io_clock.</summary>
    [StructLayout(LayoutKind.Explicit)]
    public struct SpaIoPosition
    {
        [FieldOffset(0)] public uint ClockFlags;
        [FieldOffset(72)] public ulong Nsec;          // cycle start, CLOCK_MONOTONIC
        [FieldOffset(80)] public uint RateNum;
        [FieldOffset(84)] public uint RateDenom;
        [FieldOffset(88)] public ulong Position;
        [FieldOffset(96)] public ulong Duration;      // samples in this cycle
        [FieldOffset(104)] public long Delay;
        [FieldOffset(112)] public double RateDiff;
        [FieldOffset(120)] public ulong NextNsec;

        public const uint ClockFlagXrunRecover = 1 << 1;
    }

    public static readonly string[] StateNames = ["error", "unconnected", "connecting", "paused", "streaming"];
}
