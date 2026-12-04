using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

/// <summary>
/// The engine as the app runs it: started with the machine's devices, restarted when those change, its levels kept
/// in step with the settings, its status read once per frame. One thread (the UI's).
/// </summary>
public sealed class EngineSession
{
    private const double DeviceRefreshSeconds = 2;
    private readonly SettingsStore _settings;
    private IReadOnlyList<DeviceInfo> _devices = [];
    private double _devicesAt = double.NegativeInfinity;
    private EngineStatus _status;
    private IReadOnlyList<Seat> _seats = [];

    /// <param name="note">Why the engine isn't the isolated one (in-process fallback), or null.</param>
    public EngineSession(IEngine engine, SettingsStore settings, string? note = null)
    {
        Engine = engine;
        Note = note;
        _settings = settings;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>The engine itself, inside AppCore only: the screens go through this session and the services of <see cref="AppHost"/>.</summary>
    internal IEngine Engine { get; }
    /// <summary>How the engine runs (isolated runtime, in process).</summary>
    public string Mode => Engine.Mode;
    public bool IsBackendAvailable(BackendKind kind) => Engine.IsBackendAvailable(kind);
    /// <summary>The glitch and timing counters back to zero.</summary>
    public void ResetStats() => Engine.ResetStats();
    public string? Note { get; }

    /// <summary>The status as of the last <see cref="Update"/> (peaks are "since the previous one").</summary>
    public ref readonly EngineStatus Status => ref _status;
    /// <summary>Start was asked for and succeeded (the backend may still report an error state later, see <see cref="IsRunning"/>).</summary>
    public bool Started { get; private set; }
    /// <summary>Audio is flowing.</summary>
    public bool IsRunning => Started && _status.State == EngineState.Running;
    /// <summary>Why the last start failed, or null.</summary>
    public string? Error { get; private set; }
    /// <summary>The current backend's devices, refreshed every couple of seconds.</summary>
    public IReadOnlyList<DeviceInfo> Devices => _devices;

    /// <summary>
    /// Before the engine stops or restarts (true: it restarts because the audio settings changed; false: stopping was
    /// asked for). Whoever reads a tap finishes here.
    /// </summary>
    public event Action<bool>? Stopping;

    private static double Now => Environment.TickCount64 / 1000.0;

    public void Start()
    {
        Stopping?.Invoke(true);
        _seats = _settings.Roster.Seats;
        Error = Engine.Start(_settings.Machine.ToEngineConfig(_seats));
        Started = Error is null;
        ApplyLevels();
    }

    public void Stop()
    {
        Stopping?.Invoke(false);
        Engine.Stop();
        Started = false;
    }

    /// <summary>Sends every level in the settings to the engine (start-up; after something overrode one).</summary>
    public void ApplyLevels()
    {
        var machine = _settings.Machine;
        var seats = _settings.Roster.Seats;
        for (var k = 0; k < seats.Count; k++) Engine.SetParam(ParamId.InputGainDb, seats[k].Index, seats[k].Gear.Audio.GainDb);
        Engine.SetParam(ParamId.OutputVolumeDb, 0, machine.OutputVolumeDb);
        Engine.SetParam(ParamId.Mute, 0, machine.Mute ? 1 : 0);
    }

    public void RefreshDevices()
    {
        _devices = Engine.ListDevices(_settings.Machine.Backend);
        _devicesAt = Now;
        // What is plugged in decides who sits where (docs/flows.md).
        _settings.Roster.SetInputs(_devices.Where(d => d.Direction == DeviceDirection.Input).Select(d => (d.Id, d.Description)));
    }

    public DeviceInfo? FindDevice(string id, DeviceDirection direction)
    {
        foreach (var d in _devices)
            if (d.Id == id && d.Direction == direction) return d;
        return null;
    }

    /// <summary>Every frame: the status, and the device list now and then.</summary>
    public void Update()
    {
        if (Now - _devicesAt > DeviceRefreshSeconds) RefreshDevices();
        _status = Engine.GetStatus();
    }

    private void OnSettingsChanged(MachineSettings previous)
    {
        var machine = _settings.Machine;
        var seats = _settings.Roster.Seats;
        var before = _seats;
        _seats = seats;
        // Only what changed: a screen may have overridden a level meanwhile (the tuner mutes, calibration silences the guitar).
        for (var k = 0; k < seats.Count; k++)
            if (k >= before.Count || seats[k].Gear.Audio.GainDb != before[k].Gear.Audio.GainDb || seats[k].Gear.Id != before[k].Gear.Id)
                Engine.SetParam(ParamId.InputGainDb, seats[k].Index, seats[k].Gear.Audio.GainDb);
        if (machine.OutputVolumeDb != previous.OutputVolumeDb) Engine.SetParam(ParamId.OutputVolumeDb, 0, machine.OutputVolumeDb);
        if (machine.Mute != previous.Mute) Engine.SetParam(ParamId.Mute, 0, machine.Mute ? 1 : 0);

        if (machine.Backend != previous.Backend)
        {
            // Another backend has other devices: nothing to restart with until they are chosen.
            if (Started) Stop();
            RefreshDevices();
            return;
        }
        var sameInputs = seats.Count == before.Count;
        for (var k = 0; sameInputs && k < seats.Count; k++)
            sameInputs = seats[k].Gear.Audio.Device == before[k].Gear.Audio.Device && seats[k].Gear.Audio.Channel == before[k].Gear.Audio.Channel;
        var same = sameInputs && machine.Frames == previous.Frames && machine.AllowSharedMode == previous.AllowSharedMode
            && machine.OutputDevice == previous.OutputDevice;
        if (same || !machine.IsConfigured) return;
        // Devices, channels, the buffer or the mode changed. An output chosen for the first time starts the audio too.
        if (Started || (machine.AutoStart && previous.OutputDevice.Length == 0)) Start();
    }
}
