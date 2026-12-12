using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace RiffRind.Audio.Engine;

/// <summary>
/// Host side of the isolated engine (ADR 0001): loads <c>libriffrind_engine</c> (NativeAOT, its own
/// runtime and GC) and calls its C ABI. The host's GC can't suspend the engine's audio thread.
/// </summary>
public sealed unsafe class NativeEngine : IEngine
{
    public const string LibraryName = "riffrind_engine";

    private readonly nint _lib;
    private readonly delegate* unmanaged<int, int> _isBackendAvailable;
    private readonly delegate* unmanaged<int, DeviceInfo*, int, int> _listDevices;
    private readonly delegate* unmanaged<EngineConfig*, int> _start;
    private readonly delegate* unmanaged<void> _stop;
    private readonly delegate* unmanaged<int, int, float, void> _setParam;
    private readonly delegate* unmanaged<void> _resetStats;
    private readonly delegate* unmanaged<EngineStatus*, void> _getStatus;
    private readonly delegate* unmanaged<byte*, int, int> _lastError;
    private readonly delegate* unmanaged<void> _shutdown;
    private readonly delegate* unmanaged<TapSpec*, nint> _createTap;
    private readonly delegate* unmanaged<nint, void> _destroyTap;
    private readonly delegate* unmanaged<int, nint> _createSong;
    private readonly delegate* unmanaged<nint, void> _destroySong;
    private readonly delegate* unmanaged<int, int, nint> _createFeed;
    private readonly delegate* unmanaged<nint, void> _destroyFeed;
    private readonly delegate* unmanaged<int, int, nint> _openNotes;
    private readonly delegate* unmanaged<nint, void> _closeNotes;
    private readonly delegate* unmanaged<int, byte*, int, int> _setChain;
    private readonly delegate* unmanaged<int, int, int, float, void> _setBlockParam;
    private readonly delegate* unmanaged<int, int, int, void> _setBlockEnabled;
    private readonly delegate* unmanaged<int> _createBridge;
    private readonly delegate* unmanaged<int, nint> _getBridge;
    private readonly delegate* unmanaged<int, void> _destroyBridge;
    private readonly delegate* unmanaged<nint> _bridgeSignal;
    private readonly delegate* unmanaged<nint, void> _pluginCallback;
    private readonly delegate* unmanaged<byte*, int, int> _nativeRequest;
    private readonly delegate* unmanaged<byte*, int, int> _nativeResponse;
    private readonly delegate* unmanaged<void> _nativeIdle;
    private readonly delegate* unmanaged<int, int, double> _nativeParamGet;
    private readonly delegate* unmanaged<int, int, double, void> _nativeParamSet;
    private readonly delegate* unmanaged<int, int, double, byte*, int, int> _nativeParamText;

    private NativeEngine(nint lib)
    {
        _lib = lib;
        nint F(string name) => NativeLibrary.GetExport(lib, name);
        var version = ((delegate* unmanaged<int>)F("rr_api_version"))();
        if (version != EngineAbi.Version)
            throw new InvalidOperationException($"Engine library ABI {version}, expected {EngineAbi.Version}.");
        _isBackendAvailable = (delegate* unmanaged<int, int>)F("rr_is_backend_available");
        _listDevices = (delegate* unmanaged<int, DeviceInfo*, int, int>)F("rr_list_devices");
        _start = (delegate* unmanaged<EngineConfig*, int>)F("rr_start");
        _stop = (delegate* unmanaged<void>)F("rr_stop");
        _setParam = (delegate* unmanaged<int, int, float, void>)F("rr_set_param");
        _resetStats = (delegate* unmanaged<void>)F("rr_reset_stats");
        _getStatus = (delegate* unmanaged<EngineStatus*, void>)F("rr_get_status");
        _lastError = (delegate* unmanaged<byte*, int, int>)F("rr_last_error");
        _shutdown = (delegate* unmanaged<void>)F("rr_shutdown");
        _createTap = (delegate* unmanaged<TapSpec*, nint>)F("rr_tap_create");
        _destroyTap = (delegate* unmanaged<nint, void>)F("rr_tap_destroy");
        _createSong = (delegate* unmanaged<int, nint>)F("rr_song_create");
        _destroySong = (delegate* unmanaged<nint, void>)F("rr_song_destroy");
        _createFeed = (delegate* unmanaged<int, int, nint>)F("rr_feed_create");
        _destroyFeed = (delegate* unmanaged<nint, void>)F("rr_feed_destroy");
        _openNotes = (delegate* unmanaged<int, int, nint>)F("rr_notes_open");
        _closeNotes = (delegate* unmanaged<nint, void>)F("rr_notes_close");
        _setChain = (delegate* unmanaged<int, byte*, int, int>)F("rr_chain_set");
        _setBlockParam = (delegate* unmanaged<int, int, int, float, void>)F("rr_block_param");
        _setBlockEnabled = (delegate* unmanaged<int, int, int, void>)F("rr_block_enable");
        _createBridge = (delegate* unmanaged<int>)F("rr_bridge_create");
        _getBridge = (delegate* unmanaged<int, nint>)F("rr_bridge_get");
        _destroyBridge = (delegate* unmanaged<int, void>)F("rr_bridge_destroy");
        _bridgeSignal = (delegate* unmanaged<nint>)F("rr_bridge_signal");
        _pluginCallback = (delegate* unmanaged<nint, void>)F("rr_plugin_callback");
        _nativeRequest = (delegate* unmanaged<byte*, int, int>)F("rr_native_request");
        _nativeResponse = (delegate* unmanaged<byte*, int, int>)F("rr_native_response");
        _nativeIdle = (delegate* unmanaged<void>)F("rr_native_idle");
        _nativeParamGet = (delegate* unmanaged<int, int, double>)F("rr_native_param_get");
        _nativeParamSet = (delegate* unmanaged<int, int, double, void>)F("rr_native_param_set");
        _nativeParamText = (delegate* unmanaged<int, int, double, byte*, int, int>)F("rr_native_param_text");
    }

    /// <summary>Loads the engine library from the app directory; null (with a reason) if it isn't there.</summary>
    public static NativeEngine? TryLoad(out string? error)
    {
        error = null;
        // ADR 0006: the x64 library is compiled for x86-64-v3 and would refuse to start on an older CPU.
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64 && !(Avx2.IsSupported && Fma.IsSupported))
        {
            error = "this CPU lacks AVX2/FMA, which the native engine needs (ADR 0006)";
            return null;
        }
        // NativeAOT (.NET 11) names a shared library the platform's way: riffrind_engine.dll, libriffrind_engine.so/.dylib.
        var file = OperatingSystem.IsWindows() ? $"{LibraryName}.dll"
            : OperatingSystem.IsMacOS() ? $"lib{LibraryName}.dylib" : $"lib{LibraryName}.so";
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path)) { error = $"{file} not found next to the app (run scripts/publish-engine.sh)."; return null; }
        try
        {
            return new NativeEngine(NativeLibrary.Load(path));
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException)
        {
            error = e.Message;
            return null;
        }
    }

    public string Mode => "native";

    public bool IsBackendAvailable(BackendKind kind) => _isBackendAvailable((int)kind) != 0;

    public IReadOnlyList<DeviceInfo> ListDevices(BackendKind kind)
    {
        var buffer = new DeviceInfo[EngineAbi.MaxDevices];
        int n;
        fixed (DeviceInfo* p = buffer) n = _listDevices((int)kind, p, buffer.Length);
        return buffer.AsSpan(0, Math.Clamp(n, 0, buffer.Length)).ToArray();
    }

    public string? Start(in EngineConfig config)
    {
        var copy = config;
        return _start(&copy) == 0 ? null : LastError();
    }

    private string LastError()
    {
        Span<byte> buffer = stackalloc byte[1024];
        int n;
        fixed (byte* p = buffer) n = _lastError(p, buffer.Length);
        return Encoding.UTF8.GetString(buffer[..Math.Clamp(n, 0, buffer.Length)]);
    }

    public void Stop() => _stop();
    public void SetParam(ParamId id, int index, float value) => _setParam((int)id, index, value);
    public void ResetStats() => _resetStats();

    public EngineStatus GetStatus()
    {
        EngineStatus s;
        _getStatus(&s);
        return s;
    }

    public NativeFloatRing CreateTap(in TapSpec spec)
    {
        var copy = spec;
        return new NativeFloatRing(_createTap(&copy));
    }

    public void DestroyTap(NativeFloatRing tap) => _destroyTap(tap.Pointer);
    public SongStream CreateSongStream(int frames) => new(_createSong(frames));
    public void DestroySongStream(SongStream stream) => _destroySong(stream.Pointer);
    public NativeFloatRing CreateFeed(int input, int frames) => new(_createFeed(input, frames));
    public void DestroyFeed(NativeFloatRing feed) => _destroyFeed(feed.Pointer);
    public NativeNoteRing OpenNoteRing(int input, NoteVoice voice) => new(_openNotes(input, (int)voice));
    public void CloseNoteRing(NativeNoteRing notes) => _closeNotes(notes.Pointer);

    public string? SetChain(int input, ChainSpec chain)
    {
        var bytes = chain.ToUtf8();
        int result;
        fixed (byte* p = bytes) result = _setChain(input, p, bytes.Length);
        return result == 0 ? null : LastError();
    }

    public void SetBlockParam(int input, int block, int param, float value) => _setBlockParam(input, block, param, value);
    public void SetBlockEnabled(int input, int block, bool enabled) => _setBlockEnabled(input, block, enabled ? 1 : 0);

    public int CreateBridge() => _createBridge();
    public PluginBridge GetBridge(int id) => new(_getBridge(id));
    public void DestroyBridge(int id) => _destroyBridge(id);
    public nint BridgeSignal => _bridgeSignal();
    public void SetPluginCallback(nint callback) => _pluginCallback(callback);

    public NativePluginResponse NativeRequest(NativePluginRequest request)
    {
        var bytes = request.ToUtf8();
        int length;
        fixed (byte* p = bytes) length = _nativeRequest(p, bytes.Length);
        var answer = new byte[Math.Max(length, 0)];
        fixed (byte* p = answer) _nativeResponse(p, answer.Length);
        return NativePluginResponse.FromJson(answer);
    }

    public void NativeIdle() => _nativeIdle();
    public double NativeParam(int instance, int index) => _nativeParamGet(instance, index);
    public void SetNativeParam(int instance, int index, double value) => _nativeParamSet(instance, index, value);

    public string NativeParamText(int instance, int index, double value)
    {
        Span<byte> buffer = stackalloc byte[256];
        int n;
        fixed (byte* p = buffer) n = _nativeParamText(instance, index, value, p, buffer.Length);
        return Encoding.UTF8.GetString(buffer[..Math.Clamp(n, 0, buffer.Length)]);
    }

    // The library stays loaded: NativeAOT libraries can't be unloaded.
    public void Dispose() => _shutdown();
}
