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
    void SetParam(ParamId id, float value);
    void ResetStats();
    EngineStatus GetStatus();
    /// <summary>Raw input samples (before gain) for analysis; read on one host thread only.</summary>
    NativeFloatRing InputTap { get; }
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

    public string? Start(in EngineConfig config) => EngineApi.Start(config) == 0 ? null : EngineApi.LastError;
    public void Stop() => EngineApi.Stop();
    public void SetParam(ParamId id, float value) => EngineApi.SetParam(id, value);
    public void ResetStats() => EngineApi.ResetStats();

    public EngineStatus GetStatus()
    {
        EngineApi.GetStatus(out var s);
        return s;
    }

    public NativeFloatRing InputTap => new(EngineApi.InputTap());

    public void Dispose() => EngineApi.Shutdown();
}
