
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
