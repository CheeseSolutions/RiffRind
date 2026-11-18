using Fretbuzz.Engine.Core;

namespace Fretbuzz.Engine.InProcess;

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
