namespace Fretbuzz.Audio;

/// <summary>
/// An audio backend drives <see cref="EngineCore.Process"/> from its real-time thread.
/// All members are called from the control thread, never from the audio thread.
/// </summary>
public interface IAudioBackend : IDisposable
{
    BackendKind Kind { get; }
    string Name { get; }

    /// <summary>Whether the backend's native library and server are reachable. Must not throw.</summary>
    bool IsAvailable { get; }

    IReadOnlyList<DeviceInfo> ListDevices();

    /// <summary>Starts processing; returns null on success or an error message.</summary>
    string? Start(in EngineConfig config);

    void Stop();

    /// <summary>Fills the backend-owned fields (latency, connection state).</summary>
    void FillStatus(ref EngineStatus status);
}
