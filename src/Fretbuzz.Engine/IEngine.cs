using Fretbuzz.Audio;

namespace Fretbuzz.Engine;

/// <summary>What the app sees: either the isolated NativeAOT engine or the in-process (development) engine.</summary>
public interface IEngine : IDisposable
{
    /// <summary>"native" (isolated runtime, ADR 0001) or "in-process" (shares the app's GC; development only).</summary>
    string Mode { get; }
    bool IsBackendAvailable(BackendKind kind);
    IReadOnlyList<DeviceInfo> ListDevices(BackendKind kind);
    /// <summary>Returns null on success, otherwise an error message.</summary>
    string? Start(in EngineConfig config);
    void Stop();
    void SetParam(ParamId id, int index, float value);
    void ResetStats();
    EngineStatus GetStatus();
    /// <summary>
    /// A private ring with the requested signals, frame-interleaved (e.g. raw input for the tuner, or
    /// DI + chain output for recording). Read it on one thread; destroy it when done.
    /// </summary>
    NativeFloatRing CreateTap(in TapSpec spec);
    void DestroyTap(NativeFloatRing tap);

    /// <summary>
    /// The song stream (M8): stereo song audio the app writes at the device rate, mixed into the output on the
    /// engine's clock. Null if one exists already; destroy it when done.
    /// </summary>
    SongStream CreateSongStream(int frames);
    void DestroySongStream(SongStream stream);

    /// <summary>Installs an input's effect chain (ChainSpec JSON). Null on success, otherwise the error.</summary>
    string? SetChain(int input, string json);
    /// <summary>Changes a parameter of block <paramref name="block"/> (index in the chain) without rebuilding it.</summary>
    void SetBlockParam(int input, int block, int param, float value);
    void SetBlockEnabled(int input, int block, bool enabled);

    // Host plugins (ADR 0007).
    /// <summary>A new plugin bridge's id, or -1 when all are in use.</summary>
    int CreateBridge();
    /// <summary>The bridge's shared memory; null if the id isn't in use.</summary>
    PluginBridge GetBridge(int id);
    /// <summary>Frees a bridge; remove its block from every chain first.</summary>
    void DestroyBridge(int id);
    /// <summary>The isolated worker's wake word.</summary>
    nint BridgeSignal { get; }
    /// <summary>Installs the inline-plugin function (<c>int (int bridge, float* left, float* right, int frames)</c>); 0 clears it.</summary>
    void SetPluginCallback(nint callback);

    // Native CLAP/VST3 plugins (ADR 0008). Main thread: always the same (UI) thread.
    /// <summary>A control request (JSON in, JSON out; see <c>NativeRequests</c>).</summary>
    string NativeRequest(string json);
    /// <summary>Plugin timers, callbacks and editor windows; call every UI frame.</summary>
    void NativeIdle();
    double NativeParam(int instance, int index);
    void SetNativeParam(int instance, int index, double value);
    string NativeParamText(int instance, int index, double value);
}

public sealed class InProcessEngine : IEngine
{
    public string Mode => "in-process";
    public bool IsBackendAvailable(BackendKind kind) => EngineApi.IsBackendAvailable(kind);

    public IReadOnlyList<DeviceInfo> ListDevices(BackendKind kind)
    {
        var buffer = new DeviceInfo[128];
        var n = EngineApi.ListDevices(kind, buffer);
        return buffer.AsSpan(0, Math.Min(n, buffer.Length)).ToArray();
    }

    public int CreateBridge() => EngineApi.CreateBridge();
    public PluginBridge GetBridge(int id) => new(EngineApi.GetBridge(id));
    public void DestroyBridge(int id) => EngineApi.DestroyBridge(id);
    public nint BridgeSignal => EngineApi.BridgeSignal();
    public void SetPluginCallback(nint callback) => EngineApi.SetPluginCallback(callback);
    public string NativeRequest(string json) => EngineApi.NativeRequest(json);
    public void NativeIdle() => EngineApi.NativeIdle();
    public double NativeParam(int instance, int index) => EngineApi.NativeParam(instance, index);
    public void SetNativeParam(int instance, int index, double value) => EngineApi.SetNativeParam(instance, index, value);
    public string NativeParamText(int instance, int index, double value) => EngineApi.NativeParamText(instance, index, value);

    public string? Start(in EngineConfig config) => EngineApi.Start(config) == 0 ? null : EngineApi.LastError;
    public void Stop() => EngineApi.Stop();
    public void SetParam(ParamId id, int index, float value) => EngineApi.SetParam(id, index, value);
    public void ResetStats() => EngineApi.ResetStats();

    public EngineStatus GetStatus()
    {
        EngineApi.GetStatus(out var s);
        return s;
    }

    public NativeFloatRing CreateTap(in TapSpec spec) => new(EngineApi.CreateTap(spec));
    public void DestroyTap(NativeFloatRing tap) => EngineApi.DestroyTap(tap.Pointer);
    public SongStream CreateSongStream(int frames) => new(EngineApi.CreateSongStream(frames));
    public void DestroySongStream(SongStream stream) => EngineApi.DestroySongStream(stream.Pointer);
    public string? SetChain(int input, string json) => EngineApi.SetChain(input, System.Text.Encoding.UTF8.GetBytes(json));
    public void SetBlockParam(int input, int block, int param, float value) => EngineApi.SetBlockParam(input, block, param, value);
    public void SetBlockEnabled(int input, int block, bool enabled) => EngineApi.SetBlockEnabled(input, block, enabled);

    public void Dispose() => EngineApi.Shutdown();
}
