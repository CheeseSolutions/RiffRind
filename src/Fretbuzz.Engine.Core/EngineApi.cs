using Fretbuzz.Audio;
using Fretbuzz.Audio.CoreAudio;
using Fretbuzz.Audio.Jack;
using Fretbuzz.Audio.PipeWire;
using Fretbuzz.Audio.Windows;
using Fretbuzz.Hosting;

namespace Fretbuzz.Engine.Core;

/// <summary>
/// The engine's whole API, in blittable types only. The NativeAOT library exports exactly these
/// functions over the C ABI (<c>fb_*</c>); the in-process engine calls them directly.
/// Control-thread only; not thread-safe against itself (the app calls it from one thread).
/// </summary>
public static class EngineApi
{
    private static readonly Dictionary<BackendKind, IAudioBackend> Backends = new();
    private static IAudioBackend? _active;
    private static string _lastError = "";

    private static IAudioBackend Backend(BackendKind kind)
    {
        if (!Backends.TryGetValue(kind, out var backend))
            Backends[kind] = backend = kind switch
            {
                BackendKind.PipeWire => new PipeWireBackend(),
                BackendKind.Jack => new JackBackend(),
                BackendKind.Wasapi => new WasapiBackend(),
                BackendKind.Asio => new AsioBackend(),
                BackendKind.CoreAudio => new CoreAudioBackend(),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
        return backend;
    }

    public static int ApiVersion() => EngineAbi.Version;

    /// <summary>Linux backends are only probed on Linux; the others check their own OS.</summary>
    public static bool IsBackendAvailable(BackendKind kind) =>
        Enum.IsDefined(kind) && (kind is not (BackendKind.PipeWire or BackendKind.Jack) || OperatingSystem.IsLinux()) && Backend(kind).IsAvailable;

    /// <summary>Copies up to <c>buffer.Length</c> devices; returns the total count.</summary>
    public static int ListDevices(BackendKind kind, Span<DeviceInfo> buffer)
    {
        if (!IsBackendAvailable(kind)) return 0;
        var devices = Backend(kind).ListDevices();
        for (var i = 0; i < Math.Min(devices.Count, buffer.Length); i++) buffer[i] = devices[i];
        return devices.Count;
    }

    /// <summary>Returns 0 on success; otherwise see <see cref="LastError"/>.</summary>
    public static int Start(in EngineConfig config)
    {
        Stop();
        var kind = config.Backend;
        if (!IsBackendAvailable(kind)) { _lastError = $"{kind} is not available on this system."; return -1; }
        if (config.InputCount is < 0 or > EngineAbi.MaxInputs) { _lastError = $"1..{EngineAbi.MaxInputs} inputs."; return -1; }
        var backend = Backend(kind);
        var error = backend.Start(config, EngineCore.Callback);
        _active = backend;
        if (error is null) { _lastError = ""; return 0; }
        _lastError = error;
        return -1;
    }

    public static void Stop()
    {
        _active?.Stop();
        _active = null;
    }

    public static void SetParam(ParamId id, int index, float value) => EngineCore.SetParam(id, index, value);

    public static void ResetStats() => EngineCore.RequestReset();

    public static void GetStatus(out EngineStatus status)
    {
        status = default;
        status.CaptureLatencyFrames = status.PlaybackLatencyFrames = -1;
        if (_active is null) return;
        EngineCore.FillStatus(ref status);
        _active.FillStatus(ref status);
    }

    public static string LastError => _lastError;

    /// <summary>Creates a tap; returns its ring (<see cref="NativeFloatRing"/> layout) or 0 when all slots are used.</summary>
    public static nint CreateTap(in TapSpec spec) => EngineCore.CreateTap(spec).Pointer;

    public static void DestroyTap(nint ring) => EngineCore.DestroyTap(new NativeFloatRing(ring));

    /// <summary>Creates the song stream (<see cref="SongStream"/> layout); 0 if one exists already.</summary>
    public static nint CreateSongStream(int frames) => EngineCore.CreateSongStream(frames).Pointer;

    public static void DestroySongStream(nint stream) => EngineCore.DestroySongStream(new SongStream(stream));

    /// <summary>Creates an input feed (a <see cref="NativeFloatRing"/>); 0 if the input has one already.</summary>
    public static nint CreateFeed(int input, int frames) => EngineCore.CreateFeed(input, frames).Pointer;

    public static void DestroyFeed(nint feed) => EngineCore.DestroyFeed(new NativeFloatRing(feed));

    /// <summary>Installs an input's chain from <see cref="ChainSpec"/> JSON (UTF-8). Null on success, else the error.</summary>
    public static string? SetChain(int input, ReadOnlySpan<byte> json)
    {
        ChainSpec spec;
        try { spec = ChainSpec.FromJson(json); }
        catch (System.Text.Json.JsonException e) { return $"bad chain JSON: {e.Message}"; }
        return EngineCore.SetChain(input, spec);
    }

    public static void SetBlockParam(int input, int block, int param, float value) => EngineCore.SetBlockParam(input, block, param, value);

    public static void SetBlockEnabled(int input, int block, bool enabled) => EngineCore.SetBlockEnabled(input, block, enabled);

    /// <summary>A new plugin bridge's id, or -1 when all are in use.</summary>
    public static int CreateBridge() => PluginBridges.Create();
    /// <summary>The bridge's shared memory (<see cref="PluginBridge"/> layout), 0 if the id isn't in use.</summary>
    public static nint GetBridge(int id) => PluginBridges.Get(id).Pointer;
    public static void DestroyBridge(int id) => PluginBridges.Destroy(id);
    /// <summary>The worker's wake word (<see cref="BridgeSignal"/>).</summary>
    public static unsafe nint BridgeSignal() => (nint)PluginBridges.Signal;
    /// <summary>The host's inline-plugin function (see <see cref="PluginBridges.SetCallback"/>); 0 clears it.</summary>
    public static void SetPluginCallback(nint callback) => PluginBridges.SetCallback(callback);

    /// <summary>A native plugin control request and its answer as UTF-8 JSON (see <see cref="NativeControl"/>). Main thread.</summary>
    public static byte[] NativeRequest(ReadOnlySpan<byte> json) => NativeControl.Handle(json);
    /// <summary>Timers, fds, plugin callbacks and editor windows; call every UI frame. Main thread.</summary>
    public static void NativeIdle() => NativePlugins.Idle();
    public static double NativeParam(int instance, int index) => NativePlugins.Get(instance)?.GetParam(index) ?? double.NaN;
    public static void SetNativeParam(int instance, int index, double value) => NativePlugins.Get(instance)?.SetParam(index, value);
    public static string NativeParamText(int instance, int index, double value) => NativePlugins.Get(instance)?.ParamText(index, value) ?? "";

    public static void Shutdown()
    {
        Stop();
        NativePlugins.DestroyAll();
        foreach (var b in Backends.Values) b.Dispose();
        Backends.Clear();
    }
}
