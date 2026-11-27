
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
    /// DI + chain output for recording). Read it on one thread; destroy it when done. A null ring when every tap
    /// slot is in use. Prefer <see cref="EngineExtensions.OpenTap"/>, which owns the ring.
    /// </summary>
    NativeFloatRing CreateTap(in TapSpec spec);
    void DestroyTap(NativeFloatRing tap);

    /// <summary>
    /// The song stream (M8): stereo song audio the app writes at the device rate, mixed into the output on the
    /// engine's clock. Null if one exists already; destroy it when done.
    /// </summary>
    SongStream CreateSongStream(int frames);
    void DestroySongStream(SongStream stream);

    /// <summary>
    /// An input feed (ABI 10): mono samples at the device rate that the engine adds to input <paramref name="input"/>
    /// before its chain, as if the instrument played them (a synthesized part heard through a tone). The taps don't
    /// hear them. Write into the ring as it drains; a null ring if the input has a feed already. Destroy it when done.
    /// </summary>
    NativeFloatRing CreateFeed(int input, int frames);
    void DestroyFeed(NativeFloatRing feed);

    /// <summary>
    /// Installs an input's effect chain, keeping the running instances of unchanged blocks. Null on success, otherwise
    /// the error (blocks the engine doesn't know are skipped, the rest is installed).
    /// </summary>
    string? SetChain(int input, ChainSpec chain);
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
    /// <summary>A control request: scanning, instances, state, editors (see <see cref="NativePluginRequest"/>'s factories).</summary>
    NativePluginResponse NativeRequest(NativePluginRequest request);
    /// <summary>Plugin timers, callbacks and editor windows; call every UI frame.</summary>
    void NativeIdle();
    double NativeParam(int instance, int index);
    void SetNativeParam(int instance, int index, double value);
    string NativeParamText(int instance, int index, double value);
}

/// <summary>A tap and its ring: disposing it removes the tap from the engine. Stop whatever reads <see cref="Ring"/> first.</summary>
public sealed class EngineTap : IDisposable
{
    private readonly IEngine _engine;
    private NativeFloatRing _ring;

    internal EngineTap(IEngine engine, NativeFloatRing ring) => (_engine, _ring) = (engine, ring);

    /// <summary>The tap's samples (single consumer). A null ring once disposed.</summary>
    public NativeFloatRing Ring => _ring;

    public void Dispose()
    {
        var ring = _ring;
        _ring = default;
        if (!ring.IsNull) _engine.DestroyTap(ring);
    }
}

public static class EngineExtensions
{
    /// <summary>Creates a tap (see <see cref="IEngine.CreateTap"/>) that is removed when disposed; null when every tap slot is in use.</summary>
    public static EngineTap? OpenTap(this IEngine engine, in TapSpec spec)
    {
        var ring = engine.CreateTap(spec);
        return ring.IsNull ? null : new EngineTap(engine, ring);
    }
}
