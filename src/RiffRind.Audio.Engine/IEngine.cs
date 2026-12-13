using System.Diagnostics.CodeAnalysis;


namespace RiffRind.Audio.Engine;

/// <summary>
/// What the app sees: either the isolated NativeAOT engine or the in-process (development) engine. It is the sum of
/// the roles below; a part of the app that needs one role takes that interface, not this one.
/// </summary>
public interface IEngine : IEngineControl, IEngineStreams, IEngineNotes, IEngineChains, IEnginePluginBridges, IEngineNativePlugins, IDisposable;

/// <summary>Running the audio: backends, devices, levels, status.</summary>
public interface IEngineControl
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
}

/// <summary>
/// The memory the engine shares with the host for sound going in and out: taps, the song stream, input feeds.
/// Prefer the owning <see cref="EngineExtensions"/> (<c>OpenTap</c>, <c>OpenSongStream</c>, <c>OpenFeed</c>).
/// </summary>
public interface IEngineStreams
{
    /// <summary>
    /// A private ring with the requested signals, frame-interleaved (e.g. raw input for the tuner, or
    /// DI + chain output for recording). Read it on one thread; destroy it when done. A null ring when every tap
    /// slot is in use.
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
}

/// <summary>Notes played into an input (ADR 0023). Prefer the owning <see cref="EngineExtensions.OpenNotes"/>.</summary>
public interface IEngineNotes
{
    /// <summary>
    /// A note source on input <paramref name="input"/> (ABI 12): the events written to the ring are played by the
    /// engine's <paramref name="voice"/> into the input before its chain, from the block after they arrive. The taps
    /// don't hear them. One thread writes at a time. A null ring if the input has a source already; close it when done.
    /// </summary>
    NativeNoteRing OpenNoteRing(int input, NoteVoice voice);
    void CloseNoteRing(NativeNoteRing notes);
}

/// <summary>The inputs' effect chains.</summary>
public interface IEngineChains
{
    /// <summary>
    /// Installs an input's effect chain, keeping the running instances of unchanged blocks. Null on success, otherwise
    /// the error. A block the engine can't build keeps its place as a silent stand-in, so blocks are addressed by
    /// their index in <paramref name="chain"/>.
    /// </summary>
    string? SetChain(int input, ChainSpec chain);
    /// <summary>Changes a parameter of block <paramref name="block"/> (index in the chain) without rebuilding it.</summary>
    void SetBlockParam(int input, int block, int param, float value);
    void SetBlockEnabled(int input, int block, bool enabled);
}

/// <summary>Bridges to C# plugins running in the host (ADR 0007).</summary>
public interface IEnginePluginBridges
{
    /// <summary>A new plugin bridge's id, or -1 when all are in use.</summary>
    int CreateBridge();
    /// <summary>The bridge's shared memory; null if the id isn't in use.</summary>
    PluginBridge GetBridge(int id);
    /// <summary>Frees a bridge; remove its block from every chain first.</summary>
    void DestroyBridge(int id);
    /// <summary>The isolated worker's wake word (a futex word in the engine's memory).</summary>
    nint BridgeSignal { get; }
    /// <summary>Installs the inline-plugin function (<c>int (int bridge, float* left, float* right, int frames)</c>); 0 clears it.</summary>
    void SetPluginCallback(nint callback);
}

/// <summary>CLAP/VST3 plugins inside the engine (ADR 0008). Main thread: always the same (UI) thread.</summary>
public interface IEngineNativePlugins
{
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
    private readonly IEngineStreams _engine;
    private NativeFloatRing _ring;

    internal EngineTap(IEngineStreams engine, NativeFloatRing ring) => (_engine, _ring) = (engine, ring);

    /// <summary>The tap's samples (single consumer). A null ring once disposed.</summary>
    public NativeFloatRing Ring => _ring;

    public void Dispose()
    {
        var ring = _ring;
        _ring = default;
        if (!ring.IsNull) _engine.DestroyTap(ring);
    }
}

/// <summary>An input feed and its ring: disposing it removes the feed from the engine.</summary>
public sealed class EngineFeed : IDisposable
{
    private readonly IEngineStreams _engine;
    private NativeFloatRing _ring;

    internal EngineFeed(IEngineStreams engine, NativeFloatRing ring) => (_engine, _ring) = (engine, ring);

    /// <summary>Where the samples go (single producer). A null ring once disposed.</summary>
    public NativeFloatRing Ring => _ring;

    public void Dispose()
    {
        var ring = _ring;
        _ring = default;
        if (!ring.IsNull) _engine.DestroyFeed(ring);
    }
}

/// <summary>
/// A note source: what is sent is played by the engine into its input. Disposing it lets the sounding notes go and
/// removes the source. <see cref="Send"/> is for one thread at a time, and not while it is disposed.
/// </summary>
public sealed class EngineNotes : IDisposable
{
    private readonly IEngineNotes _engine;
    private NativeNoteRing _ring;

    internal EngineNotes(IEngineNotes engine, NativeNoteRing ring) => (_engine, _ring) = (engine, ring);

    /// <summary>A key went down (<paramref name="velocity"/> 1–127) or up (0) at <paramref name="timeNs"/> (CLOCK_MONOTONIC).
    /// Never blocks; false when it was dropped (the ring is full, or the source is disposed).</summary>
    public bool Send(int pitch, int velocity, long timeNs)
    {
        var ring = _ring;
        return !ring.IsNull && ring.Write(new NativeNote { Pitch = pitch, Velocity = velocity, TimeNs = timeNs });
    }

    public void Dispose()
    {
        var ring = _ring;
        _ring = default;
        if (!ring.IsNull) _engine.CloseNoteRing(ring);
    }
}

/// <summary>The song stream: disposing it removes it from the engine. Stop whatever writes <see cref="Stream"/> first.</summary>
[SuppressMessage("Naming", "CA1711", Justification = "The engine side of a SongStream (the ABI's name), not a System.IO.Stream.")]
public sealed class EngineSongStream : IDisposable
{
    private readonly IEngineStreams _engine;
    private SongStream _stream;

    internal EngineSongStream(IEngineStreams engine, SongStream stream) => (_engine, _stream) = (engine, stream);

    /// <summary>The stream's shared memory. Null once disposed.</summary>
    public SongStream Stream => _stream;

    public void Dispose()
    {
        var stream = _stream;
        _stream = default;
        if (!stream.IsNull) _engine.DestroySongStream(stream);
    }
}

/// <summary>The owning ways to get the engine's shared memory: what is opened here is given back when disposed.</summary>
public static class EngineExtensions
{
    /// <summary>Creates a tap (see <see cref="IEngine.CreateTap"/>) that is removed when disposed; null when every tap slot is in use.</summary>
    public static EngineTap? OpenTap(this IEngineStreams engine, in TapSpec spec)
    {
        var ring = engine.CreateTap(spec);
        return ring.IsNull ? null : new EngineTap(engine, ring);
    }

    /// <summary>Creates an input feed (see <see cref="IEngine.CreateFeed"/>) that is removed when disposed; null when the input has one.</summary>
    public static EngineFeed? OpenFeed(this IEngineStreams engine, int input, int frames)
    {
        var ring = engine.CreateFeed(input, frames);
        return ring.IsNull ? null : new EngineFeed(engine, ring);
    }

    /// <summary>Opens a note source (see <see cref="IEngineNotes.OpenNoteRing"/>) that is removed when disposed; null when the input has one.</summary>
    public static EngineNotes? OpenNotes(this IEngineNotes engine, int input, NoteVoice voice = NoteVoice.Keys)
    {
        var ring = engine.OpenNoteRing(input, voice);
        return ring.IsNull ? null : new EngineNotes(engine, ring);
    }

    /// <summary>Creates the song stream (see <see cref="IEngine.CreateSongStream"/>), removed when disposed; null when it exists already.</summary>
    public static EngineSongStream? OpenSongStream(this IEngineStreams engine, int frames)
    {
        var stream = engine.CreateSongStream(frames);
        return stream.IsNull ? null : new EngineSongStream(engine, stream);
    }
}
