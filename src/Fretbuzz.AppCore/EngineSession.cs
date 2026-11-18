using Fretbuzz.Engine;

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

    /// <param name="note">Why the engine isn't the isolated one (in-process fallback), or null.</param>
    public EngineSession(IEngine engine, SettingsStore settings, string? note = null)
    {
        Engine = engine;
        Note = note;
        _settings = settings;
        settings.Changed += OnSettingsChanged;
    }

    public IEngine Engine { get; }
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

    /// <summary>Before the engine stops or restarts, with the reason (null: asked for). Whoever reads a tap finishes here.</summary>
    public event Action<string?>? Stopping;

    private static double Now => Environment.TickCount64 / 1000.0;

    public void Start()
    {
        Stopping?.Invoke("the audio settings changed");
        Error = Engine.Start(_settings.Machine.ToEngineConfig());
        Started = Error is null;
    }

    public void Stop()
    {
        Stopping?.Invoke(null);
        Engine.Stop();
        Started = false;
    }

    /// <summary>Sends every level in the settings to the engine (start-up; after something overrode one).</summary>
    public void ApplyLevels()
    {
        var machine = _settings.Machine;
        for (var k = 0; k < machine.Inputs.Count; k++) Engine.SetParam(ParamId.InputGainDb, k, machine.Inputs[k].GainDb);
        Engine.SetParam(ParamId.OutputVolumeDb, 0, machine.OutputVolumeDb);
        Engine.SetParam(ParamId.Mute, 0, machine.Mute ? 1 : 0);
    }

    public void RefreshDevices()
    {
        _devices = Engine.ListDevices(_settings.Machine.Backend);
        _devicesAt = Now;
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
        if (ReferenceEquals(machine, previous)) return;
        // Only what changed: a screen may have overridden a level meanwhile (the tuner mutes, calibration silences the guitar).
        for (var k = 0; k < machine.Inputs.Count; k++)
            if (k >= previous.Inputs.Count || machine.Inputs[k].GainDb != previous.Inputs[k].GainDb)
                Engine.SetParam(ParamId.InputGainDb, k, machine.Inputs[k].GainDb);
        if (machine.OutputVolumeDb != previous.OutputVolumeDb) Engine.SetParam(ParamId.OutputVolumeDb, 0, machine.OutputVolumeDb);
        if (machine.Mute != previous.Mute) Engine.SetParam(ParamId.Mute, 0, machine.Mute ? 1 : 0);

        if (machine.Backend != previous.Backend)
        {
            // Another backend has other devices: nothing to restart with until they are chosen.
            if (Started) Stop();
            RefreshDevices();
        }
        else if (Started && machine.IsConfigured && !machine.SameEngineConfig(previous)) Start();
    }
}
