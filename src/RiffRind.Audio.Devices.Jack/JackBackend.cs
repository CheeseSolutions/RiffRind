using System.Runtime.InteropServices;
using RiffRind.Audio.Engine;
namespace RiffRind.Audio.Devices.Jack;

/// <summary>
/// JACK API fallback backend (ADR 0002), for JACK2 systems or when native PipeWire is unavailable.
/// Devices are the physical port groups ("system", or the device names under pipewire-jack).
/// Unlike the PipeWire backend it does not relink a device that disappears and comes back.
/// </summary>
public sealed unsafe class JackBackend : IAudioBackend
{
    /// <summary>The kernel the audio thread drives (set by <see cref="Start"/>).</summary>
    private static IAudioCallback? _callback;
    private static nint _client, _outL, _outR;
    private static readonly nint[] InPorts = new nint[EngineAbi.MaxInputs];
    private static int _inputCount;
    private static int _xrunPending;
    private EngineConfig _config;
    private string? _lastError;
    private bool? _available;

    public BackendKind Kind => BackendKind.Jack;
    public string Name => "JACK";

    public bool IsAvailable => _available ??= Probe();

    private static bool Probe()
    {
        try
        {
            var client = JackApi.ClientOpen("riffrind-probe", JackApi.NoStartServer, out _);
            if (client == 0) return false;
            _ = JackApi.ClientClose(client);
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        if (!IsAvailable) return [];
        var client = _client != 0 ? _client : JackApi.ClientOpen("riffrind-list", JackApi.NoStartServer, out _);
        if (client == 0) return [];
        try
        {
            var result = new List<DeviceInfo>();
            // A physical *output* port delivers capture data, so it belongs to an input device.
            Add(result, client, JackApi.PortFlags.IsPhysical | JackApi.PortFlags.IsOutput, DeviceDirection.Input);
            Add(result, client, JackApi.PortFlags.IsPhysical | JackApi.PortFlags.IsInput, DeviceDirection.Output);
            return result;
        }
        finally
        {
            if (client != _client) _ = JackApi.ClientClose(client);
        }
    }

    private static void Add(List<DeviceInfo> result, nint client, JackApi.PortFlags flags, DeviceDirection direction)
    {
        var ports = JackApi.GetPorts(client, null, JackApi.DefaultAudioType, flags);
        foreach (var group in ports.GroupBy(ClientOf))
        {
            result.Add(new DeviceInfo
            {
                Direction = direction,
                ChannelCount = group.Count(),
                Id = group.Key,
                Description = group.Key,
                Channels = string.Join(',', group.Select(p => p[(p.IndexOf(':') + 1)..])),
            });
        }
    }

    private static string ClientOf(string port) => port[..Math.Max(0, port.IndexOf(':'))];

    public string? Start(in EngineConfig config, IAudioCallback callback)
    {
        if (!IsAvailable) return "JACK server not available.";
        Stop();
        _config = config;
        _lastError = null;
        var inputs = config.InputList();
        (_callback = callback).OnStart(inputs.Count);

        _client = JackApi.ClientOpen("riffrind", JackApi.NoStartServer, out var status);
        if (_client == 0) return _lastError = $"jack_client_open failed (status 0x{status:x})";
        _ = JackApi.SetBufferSize(_client, (uint)Math.Clamp(config.Frames, 16, 8192)); // (refused: the server's own size stands)
        if (JackApi.SetProcessCallback(_client, &OnProcess, 0) != 0) { Stop(); return _lastError = "jack_set_process_callback failed"; }
        _ = JackApi.SetXrunCallback(_client, &OnXrun, 0); // (refused: xruns go uncounted, the sound is the same)
        for (var k = 0; k < inputs.Count; k++)
            InPorts[k] = JackApi.PortRegister(_client, $"in_{k + 1}", JackApi.DefaultAudioType, JackApi.PortFlags.IsInput, 0);
        _inputCount = inputs.Count;
        _outL = JackApi.PortRegister(_client, "out_l", JackApi.DefaultAudioType, JackApi.PortFlags.IsOutput, 0);
        _outR = JackApi.PortRegister(_client, "out_r", JackApi.DefaultAudioType, JackApi.PortFlags.IsOutput, 0);
        if (JackApi.Activate(_client) != 0) { Stop(); return _lastError = "jack_activate failed"; }

        var physicalOut = JackApi.GetPorts(_client, null, JackApi.DefaultAudioType, JackApi.PortFlags.IsPhysical | JackApi.PortFlags.IsOutput);
        for (var k = 0; k < inputs.Count; k++)
        {
            var (device, channel) = inputs[k];
            var capture = physicalOut.Where(p => ClientOf(p) == device).ToList();
            if (channel >= 0 && channel < capture.Count) JackApi.Connect(_client, capture[channel], JackApi.PortName(InPorts[k]));
        }
        var outputDevice = config.OutputDevice;
        var playback = JackApi.GetPorts(_client, null, JackApi.DefaultAudioType, JackApi.PortFlags.IsPhysical | JackApi.PortFlags.IsInput)
            .Where(p => ClientOf(p) == outputDevice).ToList();
        if (playback.Count >= 1) JackApi.Connect(_client, JackApi.PortName(_outL), playback[0]);
        if (playback.Count >= 2) JackApi.Connect(_client, JackApi.PortName(_outR), playback[1]);
        return null;
    }

    public void Stop()
    {
        if (_client == 0) return;
        _ = JackApi.Deactivate(_client);
        _ = JackApi.ClientClose(_client);
        _client = _outL = _outR = 0;
        _inputCount = 0;
        Array.Clear(InPorts);
    }

    public BackendStatus GetStatus(int frames, int sampleRate)
    {
        var status = BackendStatus.Stopped(_client != 0 ? EngineState.Running : _lastError is null ? EngineState.Stopped : EngineState.Error);
        if (_client == 0) return status;
        for (var k = 0; k < _inputCount; k++)
        {
            JackApi.PortGetLatencyRange(InPorts[k], JackApi.LatencyMode.Capture, out var c);
            status.SetInput(k, c.Max > 0);
            if (k == 0) status.CaptureLatencyFrames = c.Max;
        }
        JackApi.PortGetLatencyRange(_outL, JackApi.LatencyMode.Playback, out var p);
        status.PlaybackLatencyFrames = p.Max;
        status.OutputConnected = p.Max > 0;
        return status;
    }

    public void Dispose() => Stop();

    [UnmanagedCallersOnly]
    private static int OnXrun(nint arg)
    {
        Volatile.Write(ref _xrunPending, 1);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int OnProcess(uint frames, nint arg)
    {
        JackApi.GetCycleTimes(_client, out var currentFrames, out var currentUsecs, out _, out var periodUsecs);
        var xrun = Interlocked.Exchange(ref _xrunPending, 0) != 0;
        var inputs = stackalloc float*[EngineAbi.MaxInputs];
        for (var k = 0; k < _inputCount; k++) inputs[k] = JackApi.PortGetBuffer(InPorts[k], frames);
        _callback!.Process(inputs, _inputCount, JackApi.PortGetBuffer(_outL, frames), JackApi.PortGetBuffer(_outR, frames),
            (int)frames, (int)JackApi.GetSampleRate(_client), (long)currentUsecs * 1000, (long)(periodUsecs * 1000), currentFrames, xrun);
        return 0;
    }
}
