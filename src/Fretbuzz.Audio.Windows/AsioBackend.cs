using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Fretbuzz.Engine;
using Microsoft.Win32;
using static Fretbuzz.Audio.Windows.Win32;

namespace Fretbuzz.Audio.Windows;

/// <summary>
/// ASIO backend (64-bit Windows). One driver provides inputs and outputs on one clock, so the engine runs
/// directly in the driver's buffer switch. Device ids are the driver names (HKLM\SOFTWARE\ASIO subkeys); inputs
/// and output must name the same driver. The driver is created and called on a dedicated STA thread.
/// </summary>
/// <remarks>
/// ASIO is a Steinberg trademark: shipping a build that says "ASIO" needs Steinberg's (free) licence agreement.
/// When the driver asks for a reset (buffer size or rate changed in its control panel) the backend restarts on
/// the next status poll.
/// </remarks>
public sealed unsafe class AsioBackend : IAudioBackend
{
    /// <summary>The kernel the audio thread drives (set by <see cref="Start"/>).</summary>
    private static IAudioCallback? _callback;
    // Callback state: ASIO hosts one driver per process, and the callbacks carry no context pointer.
    private static nint _driver;
    private static Asio.BufferInfo* _infos;
    private static readonly int[] InputSlot = new int[EngineAbi.MaxInputs];
    private static readonly SampleType[] SlotType = new SampleType[EngineAbi.MaxInputs + 2];
    private static int _inputCount, _outLSlot, _outRSlot, _frames, _rate;
    private static float* _scratch;
    private static bool _outputReady;
    private static int _xrunPending, _resetPending;
    private static long _position;

    private StaThread? _sta;
    private Asio.Callbacks* _callbacks;
    private EngineConfig _config;
    private bool _running;
    private string? _lastError;
    private int _inputLatency, _outputLatency;
    private readonly Dictionary<string, (DeviceInfo In, DeviceInfo Out)> _deviceCache = new();

    public BackendKind Kind => BackendKind.Asio;
    public string Name => "ASIO";

    public bool IsAvailable => OperatingSystem.IsWindows() && Environment.Is64BitProcess && Drivers().Count > 0;

    private static List<(string Name, Guid Clsid)> Drivers()
    {
        if (!OperatingSystem.IsWindows()) return [];
        try { return ReadDrivers(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return []; }
    }

    [SupportedOSPlatform("windows")]
    private static List<(string Name, Guid Clsid)> ReadDrivers()
    {
        var result = new List<(string, Guid)>();
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ASIO");
        if (root is null) return result;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name);
            if (key?.GetValue("CLSID") is string text && Guid.TryParse(text, out var clsid)) result.Add((name, clsid));
        }
        return result;
    }

    private StaThread Sta => _sta ??= new StaThread("Fretbuzz ASIO");

    /// <summary>Creates and initializes a driver (STA thread only). Throws with the driver's message on failure.</summary>
    private static nint Load(Guid clsid)
    {
        nint driver;
        var hr = CoCreateInstance(&clsid, 0, CLSCTX_INPROC_SERVER, &clsid, &driver); // ASIO uses the CLSID as the IID
        if (hr < 0) throw new InvalidOperationException($"loading the driver failed ({Hr(hr)})");
        if (Asio.Init(driver, 0) == 0)
        {
            var message = Asio.ErrorMessage(driver);
            Release(driver);
            throw new InvalidOperationException(message.Length > 0 ? message : "the driver failed to initialize");
        }
        return driver;
    }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        if (!IsAvailable) return [];
        var result = new List<DeviceInfo>();
        foreach (var (name, clsid) in Drivers())
        {
            if (!_deviceCache.TryGetValue(name, out var devices)) // the running driver is always cached (by Open)
            {
                try
                {
                    devices = Sta.Invoke(() => Describe(name, clsid));
                    _deviceCache[name] = devices;
                }
                catch (InvalidOperationException) { continue; } // not installed hardware, busy, ...
            }
            if (devices.In.ChannelCount > 0) result.Add(devices.In);
            if (devices.Out.ChannelCount > 0) result.Add(devices.Out);
        }
        return result;
    }

    private static (DeviceInfo, DeviceInfo) Describe(string name, Guid clsid)
    {
        var driver = Load(clsid);
        try
        {
            int inputs, outputs;
            Asio.GetChannels(driver, &inputs, &outputs);
            return (Info(driver, name, DeviceDirection.Input, inputs), Info(driver, name, DeviceDirection.Output, outputs));
        }
        finally { Release(driver); }
    }

    private static DeviceInfo Info(nint driver, string name, DeviceDirection direction, int count)
    {
        var names = new List<string>(count);
        for (var c = 0; c < count; c++)
        {
            var info = new Asio.ChannelInfo { Channel = c, IsInput = direction == DeviceDirection.Input ? 1 : 0 };
            names.Add(Asio.GetChannelInfo(driver, &info) == Asio.Ok ? Asio.Name(info) : $"{c + 1}");
        }
        return new DeviceInfo { Direction = (int)direction, ChannelCount = count, Id = name, Description = name, Channels = string.Join(',', names) };
    }

    public string? Start(in EngineConfig config, IAudioCallback callback)
    {
        if (!IsAvailable) return "No ASIO driver is installed.";
        Stop();
        _config = config;
        var inputs = config.InputList();
        var driverName = config.OutputDevice;
        if (inputs.Any(i => i.Device != driverName))
            return _lastError = "ASIO runs one driver at a time: choose the same driver for the output and every input.";
        var entry = Drivers().FirstOrDefault(d => d.Name == driverName);
        if (entry.Name is null) return _lastError = $"ASIO driver \"{driverName}\" is not installed.";

        try
        {
            var frames = Math.Clamp(config.Frames, 16, IAudioCallback.MaxFrames);
            Sta.Invoke(() => Open(entry.Name, entry.Clsid, inputs, frames));
            (_callback = callback).OnStart(inputs.Count);
            var error = Sta.Invoke(() => Asio.Start(_driver));
            if (error != Asio.Ok) throw new InvalidOperationException($"start failed: {Asio.Describe(error)}");
            _running = true;
            _lastError = null;
            return null;
        }
        catch (InvalidOperationException e)
        {
            Stop();
            return _lastError = $"ASIO: {e.Message}";
        }
    }

    /// <summary>STA thread: load, configure and create buffers (not started yet).</summary>
    private void Open(string name, Guid clsid, List<(string Device, int Channel)> inputs, int wantedFrames)
    {
        _driver = Load(clsid);
        int inputChannels, outputChannels;
        Check(Asio.GetChannels(_driver, &inputChannels, &outputChannels), "reading the channel count");
        _deviceCache[name] = (Info(_driver, name, DeviceDirection.Input, inputChannels), Info(_driver, name, DeviceDirection.Output, outputChannels));
        if (outputChannels < 1) throw new InvalidOperationException("the driver has no outputs");
        for (var k = 0; k < inputs.Count; k++)
            if (inputs[k].Channel >= inputChannels) throw new InvalidOperationException($"input {k + 1}: the driver has {inputChannels} input channel(s)");

        if (Asio.CanSampleRate(_driver, 48000) == Asio.Ok) Asio.SetSampleRate(_driver, 48000);
        double rate;
        Check(Asio.GetSampleRate(_driver, &rate), "reading the sample rate");
        _rate = (int)Math.Round(rate);

        int min, max, preferred, granularity;
        Check(Asio.GetBufferSize(_driver, &min, &max, &preferred, &granularity), "reading the buffer sizes");
        _frames = Asio.ChooseBufferSize(wantedFrames, min, max, preferred, granularity);
        if (_frames > IAudioCallback.MaxFrames) throw new InvalidOperationException($"buffer of {_frames} frames is too large");

        // Buffer slots: each distinct input channel once, then output L (and R).
        var channels = inputs.Select(i => i.Channel).Distinct().ToList();
        var count = channels.Count + Math.Min(2, outputChannels);
        _infos = (Asio.BufferInfo*)NativeMemory.AllocZeroed((nuint)(sizeof(Asio.BufferInfo) * count));
        for (var s = 0; s < channels.Count; s++) _infos[s] = new Asio.BufferInfo { IsInput = 1, ChannelNum = channels[s] };
        _outLSlot = channels.Count;
        _outRSlot = outputChannels >= 2 ? channels.Count + 1 : -1;
        _infos[_outLSlot] = new Asio.BufferInfo { IsInput = 0, ChannelNum = 0 };
        if (_outRSlot >= 0) _infos[_outRSlot] = new Asio.BufferInfo { IsInput = 0, ChannelNum = 1 };
        for (var k = 0; k < inputs.Count; k++) InputSlot[k] = channels.IndexOf(inputs[k].Channel);
        _inputCount = inputs.Count;

        for (var s = 0; s < count; s++)
        {
            var info = new Asio.ChannelInfo { Channel = _infos[s].ChannelNum, IsInput = _infos[s].IsInput };
            Check(Asio.GetChannelInfo(_driver, &info), "reading channel info");
            SlotType[s] = Asio.Codec(info.Type) ?? throw new InvalidOperationException($"unsupported sample type {info.Type}");
        }

        _callbacks = (Asio.Callbacks*)NativeMemory.Alloc((nuint)sizeof(Asio.Callbacks));
        _callbacks->BufferSwitch = &OnBufferSwitch;
        _callbacks->SampleRateDidChange = &OnSampleRateDidChange;
        _callbacks->AsioMessage = &OnAsioMessage;
        _callbacks->BufferSwitchTimeInfo = &OnBufferSwitchTimeInfo;
        _scratch = (float*)NativeMemory.AlignedAlloc((nuint)(sizeof(float) * _frames * (EngineAbi.MaxInputs + 2)), 64);
        Check(Asio.CreateBuffers(_driver, _infos, count, _frames, _callbacks), "creating buffers");

        int inLatency, outLatency;
        if (Asio.GetLatencies(_driver, &inLatency, &outLatency) == Asio.Ok) (_inputLatency, _outputLatency) = (inLatency, outLatency);
        else (_inputLatency, _outputLatency) = (-1, -1);
        _outputReady = Asio.OutputReady(_driver) == Asio.Ok;
        _position = 0;
        _xrunPending = _resetPending = 0;
    }

    private static void Check(int error, string what)
    {
        if (error != Asio.Ok) throw new InvalidOperationException($"{what}: {Asio.Describe(error)}");
    }

    public void Stop()
    {
        if (_driver != 0)
        {
            var driver = _driver;
            Sta.Invoke(() =>
            {
                if (_running) Asio.Stop(driver);
                if (_infos is not null) Asio.DisposeBuffers(driver);
                Release(driver);
            });
        }
        _running = false;
        _driver = 0;
        if (_infos is not null) NativeMemory.Free(_infos);
        if (_callbacks is not null) NativeMemory.Free(_callbacks);
        if (_scratch is not null) NativeMemory.AlignedFree(_scratch);
        _infos = null;
        _callbacks = null;
        _scratch = null;
        _inputCount = 0;
    }

    public void FillStatus(ref EngineStatus status)
    {
        // A driver reset request (control panel change) means: tear down and start again with the same settings.
        if (_running && Interlocked.Exchange(ref _resetPending, 0) != 0)
        {
            _deviceCache.Remove(_config.OutputDevice);
            if (_callback is not null) Start(_config, _callback);
        }
        status.Backend = (int)BackendKind.Asio;
        status.State = (int)(_running ? EngineState.Running : _lastError is null ? EngineState.Stopped : EngineState.Error);
        status.CaptureLatencyFrames = _running ? _inputLatency : -1;
        status.PlaybackLatencyFrames = _running ? _outputLatency : -1;
        status.OutputConnected = _running ? 1 : 0;
        for (var k = 0; k < _inputCount; k++) status.Inputs[k].Connected = _running ? 1 : 0;
    }

    public void Dispose()
    {
        Stop();
        _sta?.Dispose();
        _sta = null;
    }

    // ---- Driver callbacks (driver's real-time thread) ----

    [UnmanagedCallersOnly]
    private static void OnBufferSwitch(int index, int directProcess) => Process(index);

    [UnmanagedCallersOnly]
    private static nint OnBufferSwitchTimeInfo(nint time, int index, int directProcess)
    {
        Process(index);
        return time;
    }

    [UnmanagedCallersOnly]
    private static void OnSampleRateDidChange(double rate) => Volatile.Write(ref _resetPending, 1);

    [UnmanagedCallersOnly]
    private static int OnAsioMessage(int selector, int value, nint message, double* opt)
    {
        switch (selector)
        {
            case Asio.SelectorSupported:
                return value is Asio.EngineVersion or Asio.ResetRequest or Asio.BufferSizeChange or Asio.ResyncRequest
                    or Asio.LatenciesChanged or Asio.Overload ? 1 : 0;
            case Asio.EngineVersion: return 2;
            case Asio.ResetRequest:
            case Asio.BufferSizeChange:
            case Asio.LatenciesChanged:
                Volatile.Write(ref _resetPending, 1);
                return 1;
            case Asio.ResyncRequest:
            case Asio.Overload:
                Volatile.Write(ref _xrunPending, 1);
                return 1;
            default: return 0; // includes SupportsTimeInfo: we use the plain buffer switch
        }
    }

    private static void Process(int index)
    {
        var infos = _infos;
        var scratch = _scratch;
        if (infos is null || scratch is null) return;
        var n = _frames;
        var now = Monotonic.NowNs();
        var inputs = stackalloc float*[EngineAbi.MaxInputs];
        for (var k = 0; k < _inputCount; k++)
        {
            inputs[k] = scratch + k * n;
            var slot = InputSlot[k];
            var buffer = (byte*)(index == 0 ? infos[slot].Buffer0 : infos[slot].Buffer1);
            SampleCodec.ToFloat(buffer, SampleCodec.BytesPerSample(SlotType[slot]), SlotType[slot], inputs[k], n);
        }
        float* outL = scratch + EngineAbi.MaxInputs * n, outR = outL + n;
        var xrun = Interlocked.Exchange(ref _xrunPending, 0) != 0;
        _callback!.Process(inputs, _inputCount, outL, outR, n, _rate, now, (long)(n * 1e9 / _rate), _position, xrun);
        _position += n;

        Write(infos, _outLSlot, index, outL, n);
        if (_outRSlot >= 0) Write(infos, _outRSlot, index, outR, n);
        if (_outputReady) Asio.OutputReady(_driver);
    }

    private static void Write(Asio.BufferInfo* infos, int slot, int index, float* samples, int n)
    {
        var buffer = (byte*)(index == 0 ? infos[slot].Buffer0 : infos[slot].Buffer1);
        SampleCodec.FromFloat(samples, SlotType[slot], buffer, SampleCodec.BytesPerSample(SlotType[slot]), n);
    }
}
