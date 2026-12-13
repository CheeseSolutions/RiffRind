using System.Diagnostics.CodeAnalysis;
using RiffRind.Audio.Engine;

namespace RiffRind.Audio.Devices;

/// <summary>
/// An audio backend: device enumeration, and a stream that drives an <see cref="IAudioCallback"/> from its real-time thread.
/// All members are called from the control thread, never from the audio thread.
/// </summary>
public interface IAudioBackend : IDisposable
{
    BackendKind Kind { get; }
    string Name { get; }

    /// <summary>Whether the backend's native library and server are reachable. Must not throw.</summary>
    bool IsAvailable { get; }

    IReadOnlyList<DeviceInfo> ListDevices();

    /// <summary>Starts processing into <paramref name="callback"/>; returns null on success or an error message.</summary>
    string? Start(in EngineConfig config, IAudioCallback callback);

    void Stop();

    /// <summary>
    /// What the backend knows of its stream: state, latencies, what is connected. <paramref name="frames"/> and
    /// <paramref name="sampleRate"/> are the cycle the engine last ran (0 before the first), for backends that report
    /// latency in cycles.
    /// </summary>
    BackendStatus GetStatus(int frames, int sampleRate);
}

/// <summary>A backend's own part of the engine's status (the engine adds timing, levels and counters).</summary>
[SuppressMessage("Design", "CA1051", Justification = "Plain data a backend fills in place for the engine.")]
public struct BackendStatus
{
    public EngineState State;
    /// <summary>Frames from the converter to the callback and from the callback to the converter; −1 while unknown.</summary>
    public float CaptureLatencyFrames, PlaybackLatencyFrames;
    public bool OutputConnected;
    /// <summary>Bit k: input k is connected.</summary>
    public int InputsConnected;

    /// <summary>Stopped, latencies unknown, nothing connected.</summary>
    public static BackendStatus Stopped(EngineState state = EngineState.Stopped) =>
        new() { State = state, CaptureLatencyFrames = -1, PlaybackLatencyFrames = -1 };

    public void SetInput(int k, bool connected)
    {
        if (connected) InputsConnected |= 1 << k; else InputsConnected &= ~(1 << k);
    }
}
