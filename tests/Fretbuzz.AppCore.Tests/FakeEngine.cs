using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore.Tests;

/// <summary>An engine that records what it was asked to do.</summary>
internal sealed class FakeEngine : IEngine
{
    public readonly List<EngineConfig> Starts = [];
    public readonly List<(ParamId Id, int Index, float Value)> Params = [];
    public readonly Dictionary<int, ChainSpec> Chains = [];
    public int Stops;
    public string? StartError;
    public EngineState State;

    public string Mode => "fake";
    public bool IsBackendAvailable(BackendKind kind) => true;
    public IReadOnlyList<DeviceInfo> ListDevices(BackendKind kind) =>
    [
        new DeviceInfo { Id = $"{kind}-out", Direction = DeviceDirection.Output },
        .. Inputs.Select(id => new DeviceInfo { Id = id, Direction = DeviceDirection.Input }),
    ];

    /// <summary>The input devices that are plugged in.</summary>
    public List<string> Inputs = ["cable", "mic"];

    public string? Start(in EngineConfig config)
    {
        Starts.Add(config);
        State = StartError is null ? EngineState.Running : EngineState.Error;
        return StartError;
    }

    public void Stop() { Stops++; State = EngineState.Stopped; }
    public void SetParam(ParamId id, int index, float value) => Params.Add((id, index, value));
    public void ResetStats() { }
    public EngineStatus GetStatus() => new() { State = State, SampleRate = 48000, Frames = 64 };
    /// <summary>The open tap's ring (tests write the input's audio into it), or a null ring.</summary>
    public NativeFloatRing Tap;

    /// <summary>The note sources that are open, by input.</summary>
    public readonly Dictionary<int, NativeNoteRing> Notes = [];
    public NativeNoteRing OpenNoteRing(int input, NoteVoice voice)
    {
        if (Notes.ContainsKey(input)) return default;
        return Notes[input] = NativeNoteRing.Allocate(64);
    }
    public void CloseNoteRing(NativeNoteRing notes)
    {
        foreach (var (input, ring) in Notes) if (ring.Pointer == notes.Pointer) { Notes.Remove(input); break; }
        notes.Free();
    }

    public NativeFloatRing CreateTap(in TapSpec spec) => Tap = NativeFloatRing.Allocate(spec.CapacityFrames);

    public void DestroyTap(NativeFloatRing tap)
    {
        tap.Free();
        Tap = default;
    }
    public SongStream CreateSongStream(int frames) => default;
    public void DestroySongStream(SongStream stream) { }
    public NativeFloatRing CreateFeed(int input, int frames) => default;
    public void DestroyFeed(NativeFloatRing feed) { }
    public string? SetChain(int input, ChainSpec chain) { Chains[input] = chain; return null; }
    public readonly List<(int Input, int Block, int Param, float Value)> BlockParams = [];
    public void SetBlockParam(int input, int block, int param, float value) => BlockParams.Add((input, block, param, value));
    public void SetBlockEnabled(int input, int block, bool enabled) { }
    public int CreateBridge() => -1;
    public PluginBridge GetBridge(int id) => default;
    public void DestroyBridge(int id) { }
    /// <summary>Zeroed memory for the plugin host's worker to wait on (it dereferences the signal).</summary>
    public nint BridgeSignal { get; } = Zeroed(256);

    private static nint Zeroed(int bytes)
    {
        var p = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes);
        for (var i = 0; i < bytes; i++) System.Runtime.InteropServices.Marshal.WriteByte(p, i, 0);
        return p;
    }
    public void SetPluginCallback(nint callback) { }
    public NativePluginResponse NativeRequest(NativePluginRequest request) => new();
    public void NativeIdle() { }
    public double NativeParam(int instance, int index) => 0;
    public void SetNativeParam(int instance, int index, double value) { }
    public string NativeParamText(int instance, int index, double value) => "";
    public void Dispose() { }
}
