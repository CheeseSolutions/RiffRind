using RiffRind.Audio.Engine;

namespace RiffRind.Audio.Devices.CoreAudio;

/// <summary>
/// macOS CoreAudio (AUHAL) backend: a stub until there is hardware to develop against (PLAN: macOS is stub only).
/// Planned shape: one AUHAL unit on the output device as master clock, input devices through
/// <see cref="DriftCompensator"/> unless they share the output's clock (aggregate device).
/// </summary>
public sealed class CoreAudioBackend : IAudioBackend
{
    public BackendKind Kind => BackendKind.CoreAudio;
    public string Name => "CoreAudio";
    public bool IsAvailable => false;
    public IReadOnlyList<DeviceInfo> ListDevices() => [];
    public string? Start(in EngineConfig config, IAudioCallback callback) => "The CoreAudio backend is not implemented yet.";
    public void Stop() { }

    public BackendStatus GetStatus(int frames, int sampleRate) => BackendStatus.Stopped();

    public void Dispose() { }
}
