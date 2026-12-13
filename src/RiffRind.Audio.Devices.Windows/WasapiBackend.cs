using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using RiffRind.Audio.Engine;
using static RiffRind.Audio.Devices.Windows.Wasapi;
using static RiffRind.Audio.Devices.Windows.Win32;

namespace RiffRind.Audio.Devices.Windows;

/// <summary>
/// WASAPI exclusive mode, event driven (ADR 0002, PLAN M3). The output device is the master clock: its
/// render thread pulls each input from a <see cref="DriftCompensator"/>, which capture threads (one per
/// distinct input device) fill using the device's own capture timestamps. Inputs sharing a device share
/// its stream. Device ids are MMDevice endpoint ids.
/// </summary>
/// <remarks>
/// With <see cref="EngineFlags.AllowSharedMode"/>, a device that refuses exclusive mode (disabled, in use, or
/// Wine) is opened in shared mode instead: it then runs at the mix format and Windows' engine period (≈10 ms).
/// Not yet: re-opening the output after it disappears (the engine reports an error; inputs do reconnect),
/// same-clock detection (an input on the output's own interface still goes through the compensator; the
/// cost is one input period of latency, not quality).
/// </remarks>
public sealed unsafe class WasapiBackend : IAudioBackend
{
    /// <summary>The kernel the audio thread drives (set by <see cref="Start"/>).</summary>
    private static IAudioCallback? _callback;
    private RenderStream? _render;
    private readonly List<CaptureStream> _captures = [];
    private readonly DriftCompensator?[] _compensators = new DriftCompensator?[EngineAbi.MaxInputs];
    private readonly CaptureStream?[] _captureOf = new CaptureStream?[EngineAbi.MaxInputs];
    private int _inputCount;
    private int _xrunPending;
    private string? _lastError;
    private bool? _available;

    public BackendKind Kind => BackendKind.Wasapi;
    public string Name => "WASAPI (exclusive)";

    public bool IsAvailable => OperatingSystem.IsWindows() && (_available ??= Probe());

    private static bool Probe()
    {
        try { return RunMta(() => { Release(CreateEnumerator()); return true; }); }
        catch (Exception e) when (e is WasapiException or DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    /// <summary>Runs <paramref name="work"/> on a fresh MTA thread (COM objects never cross apartments).</summary>
    private static T RunMta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var hr = CoInitializeEx(0, COINIT_MULTITHREADED);
            try { result = work(); }
            catch (Exception e) { error = e; }
            finally { if (hr >= 0) CoUninitialize(); }
        })
        { Name = "RiffRind WASAPI control" };
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
        return result;
    }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        if (!IsAvailable) return [];
        return RunMta(() =>
        {
            var result = new List<DeviceInfo>();
            var enumerator = CreateEnumerator();
            try
            {
                Add(result, enumerator, ECapture, DeviceDirection.Input);
                Add(result, enumerator, ERender, DeviceDirection.Output);
            }
            finally { Release(enumerator); }
            return result;
        });
    }

    private static void Add(List<DeviceInfo> result, nint enumerator, int flow, DeviceDirection direction)
    {
        nint collection;
        if (EnumAudioEndpoints(enumerator, flow, DeviceStateActive, &collection) < 0) return;
        try
        {
            uint count;
            GetCount(collection, &count);
            for (uint i = 0; i < count; i++)
            {
                nint device;
                if (Item(collection, i, &device) < 0) continue;
                try
                {
                    var (channels, names) = Channels(device);
                    result.Add(new DeviceInfo
                    {
                        Direction = direction,
                        ChannelCount = channels,
                        Id = DeviceId(device),
                        Description = FriendlyName(device),
                        Channels = names,
                    });
                }
                finally { Release(device); }
            }
        }
        finally { Release(collection); }
    }

    public string? Start(in EngineConfig config, IAudioCallback callback)
    {
        if (!IsAvailable) return "WASAPI is not available.";
        Stop();
        _lastError = null;
        var inputs = config.InputList();
        if (inputs.Any(i => i.Device.Length == 0) || config.OutputDevice.Length == 0) return _lastError = "Choose an output and a device for every input.";
        (_callback = callback).OnStart(inputs.Count);

        var frames = Math.Clamp(config.Frames, 16, IAudioCallback.MaxFrames);
        var allowShared = (config.Flags & EngineFlags.AllowSharedMode) != 0;
        _render = new RenderStream(this, config.OutputDevice, frames, allowShared);
        if (_render.Launch() is { } renderError) { Stop(); return _lastError = $"Output: {renderError}"; }

        foreach (var group in inputs.Select((input, k) => (input.Device, input.Channel, Index: k)).GroupBy(x => x.Device))
        {
            var capture = new CaptureStream(this, group.Key, _render.Rate, frames, allowShared, [.. group.Select(x => (x.Index, x.Channel))]);
            _captures.Add(capture);
            if (capture.Launch() is { } captureError) { Stop(); return _lastError = $"Input {group.First().Index + 1}: {captureError}"; }
            foreach (var (index, channel) in capture.Inputs)
            {
                if (channel >= capture.Channels) { Stop(); return _lastError = $"Input {index + 1}: the device has {capture.Channels} channel(s)."; }
                _captureOf[index] = capture;
                _compensators[index] = new DriftCompensator(capture.Rate, _render.Rate,
                    DriftCompensator.RecommendedTargetFill(capture.BufferFrames, _render.BufferFrames, capture.Rate), maxPullFrames: _render.BufferFrames);
            }
        }
        _inputCount = inputs.Count;

        foreach (var capture in _captures) capture.Go();
        _render.Go();
        return null;
    }

    public void Stop()
    {
        _render?.RequestStop();
        foreach (var capture in _captures) capture.RequestStop();
        _render?.Join();
        foreach (var capture in _captures) capture.Join();
        _render = null;
        _captures.Clear();
        for (var k = 0; k < _compensators.Length; k++)
        {
            _compensators[k]?.Dispose();
            _compensators[k] = null;
            _captureOf[k] = null;
        }
        _inputCount = 0;
    }

    public BackendStatus GetStatus(int frames, int sampleRate)
    {
        var render = _render;
        if (render is null) return BackendStatus.Stopped(_lastError is null ? EngineState.Stopped : EngineState.Error);
        var status = BackendStatus.Stopped(render.Lost ? EngineState.Error : EngineState.Running);
        status.OutputConnected = !render.Lost;
        status.PlaybackLatencyFrames = render.LatencyFrames;
        var capture = 0;
        for (var k = 0; k < _inputCount; k++)
        {
            var stream = _captureOf[k];
            status.SetInput(k, stream is { Connected: true });
            if (stream is null || _compensators[k] is not { } c) continue;
            // Device latency + buffered input + filter delay, converted to output frames.
            var latency = (stream.LatencyFrames + c.TargetFill + 8) * (double)render.Rate / stream.Rate;
            capture = Math.Max(capture, (int)Math.Round(latency));
        }
        status.CaptureLatencyFrames = capture;
        return status;
    }

    public void Dispose() => Stop();

    private void FlagXrun() => Volatile.Write(ref _xrunPending, 1);

    /// <summary>One exclusive-mode stream, owned by its own thread (COM objects are created and used there).</summary>
    [SuppressMessage("Design", "CA1001", Justification = "Join ends a stream thread's life and disposes them.")]
    private abstract class StreamThread
    {
        protected readonly WasapiBackend Backend;
        protected readonly string DeviceId;
        protected readonly int PreferredRate, Frames;
        private readonly bool _isRender, _allowShared;
        /// <summary>Opened in shared mode (fallback): buffers vary per event, latency is higher.</summary>
        public bool Shared { get; private set; }
        private readonly ManualResetEventSlim _opened = new(), _go = new();
        private Thread? _thread;
        private string? _openError;
        protected volatile bool StopRequested;

        protected nint Client, Service;
        /// <summary>Lives as long as this object (reused across reconnects) so RequestStop can always signal it.</summary>
        protected readonly nint Event = CreateEvent();
        public int Rate { get; private set; }
        public int Channels { get; private set; }
        public int BufferFrames { get; private set; }
        public int LatencyFrames { get; private set; }
        protected SampleType Type;
        protected int SampleBytes, FrameBytes;

        protected StreamThread(WasapiBackend backend, string deviceId, int preferredRate, int frames, bool isRender, bool allowShared)
        {
            _allowShared = allowShared;
            Backend = backend;
            DeviceId = deviceId;
            PreferredRate = preferredRate;
            Frames = frames;
            _isRender = isRender;
        }

        /// <summary>Starts the thread and waits until the stream is open; returns an error message on failure.</summary>
        public string? Launch()
        {
            _thread = new Thread(ThreadMain) { Name = _isRender ? "RiffRind WASAPI render" : "RiffRind WASAPI capture", IsBackground = true };
            _thread.Start();
            _opened.Wait();
            return _openError;
        }

        public void Go() => _go.Set();

        public void RequestStop()
        {
            StopRequested = true;
            _go.Set();
            if (Event != 0) _ = SetEvent(Event);
        }

        public void Join()
        {
            _thread?.Join();
            if (Event != 0) _ = CloseHandle(Event);
            _opened.Dispose();
            _go.Dispose();
        }

        private void ThreadMain()
        {
            var hr = CoInitializeEx(0, COINIT_MULTITHREADED);
            try
            {
                try { Open(PreferredRate, requireRate: false, shared: false); }
                catch (WasapiException e) when (_allowShared && e.HResult is E_ExclusiveModeNotAllowed or E_DeviceInUse or E_UnsupportedFormat)
                {
                    try { Open(PreferredRate, requireRate: false, shared: true); }
                    catch (WasapiException shared) { _openError = shared.Message; }
                }
                catch (WasapiException e) { _openError = e.Message; }
                _opened.Set();
                if (_openError is not null) return;
                _go.Wait();
                if (!StopRequested) Run();
            }
            finally
            {
                Close();
                if (hr >= 0) CoUninitialize();
            }
        }

        protected abstract void Run();

        /// <summary>Opens the device exclusively at the preferred rate if possible, else its mix rate or a common one.</summary>
        protected void Open(int preferredRate, bool requireRate, bool shared)
        {
            Shared = shared;
            var enumerator = CreateEnumerator();
            nint device = 0;
            try
            {
                int hr;
                fixed (char* id = DeviceId) hr = GetDevice(enumerator, id, &device);
                if (hr < 0) throw new WasapiException(hr, "Device not found");
                Client = ActivateClient(device);

                WaveFormatExtensibleData* mix;
                Check(GetMixFormat(Client, &mix), "Reading the mix format");
                int channels = mix->Channels, mixRate = (int)mix->SamplesPerSec;
                if (shared)
                {
                    // Shared mode runs at the mix format: copy it (WAVEFORMATEX is 18 bytes + cbSize).
                    WaveFormatExtensibleData mixCopy = default;
                    Buffer.MemoryCopy(mix, &mixCopy, sizeof(WaveFormatExtensibleData), Math.Min(sizeof(WaveFormatExtensibleData), 18 + mix->ExtraSize));
                    var codec = MixCodec(mix);
                    CoTaskMemFree((nint)mix);
                    if (codec is null) throw new WasapiException(E_UnsupportedFormat, "Reading the mix format");
                    if (requireRate && mixRate != preferredRate) throw new WasapiException(E_UnsupportedFormat, "The mix rate changed");
                    OpenShared(device, mixCopy, codec.Value);
                    return;
                }
                CoTaskMemFree((nint)mix);

                var rates = requireRate ? [preferredRate] : new[] { preferredRate, mixRate, 48000, 44100, 96000 }.Where(r => r > 0).Distinct().ToArray();
                SampleType[] types = [SampleType.Float32, SampleType.Int32, SampleType.Int32Lsb24, SampleType.Int24, SampleType.Int16];
                WaveFormatExtensibleData format = default;
                var found = false;
                var tried = new List<string>();
                foreach (var rate in rates)
                {
                    foreach (var type in types)
                    {
                        format = Format(rate, channels, type);
                        var supported = IsFormatSupported(Client, ShareModeExclusive, &format);
                        // Anything but "not this format" (exclusive mode disabled, device busy) won't change with the format.
                        if (supported is not (S_OK or S_FALSE or E_UnsupportedFormat)) throw new WasapiException(supported, "Opening the device in exclusive mode");
                        if (supported != S_OK) { tried.Add($"{rate}/{type}/{channels}ch {Hr(supported)}"); continue; }
                        Type = Codec(type);
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                if (!found) throw new WasapiException(E_UnsupportedFormat, $"Choosing a format (tried {string.Join(", ", tried)})");
                Rate = (int)format.SamplesPerSec;
                Channels = channels;
                SampleBytes = format.BitsPerSample / 8;
                FrameBytes = format.BlockAlign;

                long defaultPeriod, minimumPeriod;
                Check(GetDevicePeriod(Client, &defaultPeriod, &minimumPeriod), "Reading the device period");
                var period = Math.Max(minimumPeriod, (long)Math.Round(Frames * 1e7 / Rate));
                hr = Initialize(Client, ShareModeExclusive, StreamFlagsEventCallback, period, period, &format);
                if (hr == E_BufferSizeNotAligned)
                {
                    // Documented dance: ask for the aligned size, re-activate, initialize with that period.
                    uint aligned;
                    Check(GetBufferSize(Client, &aligned), "Reading the aligned buffer size");
                    Release(Client);
                    Client = 0;
                    Client = ActivateClient(device);
                    period = (long)Math.Round(aligned * 1e7 / Rate);
                    hr = Initialize(Client, ShareModeExclusive, StreamFlagsEventCallback, period, period, &format);
                }
                Check(hr, "Opening the device in exclusive mode");

                uint bufferFrames;
                Check(GetBufferSize(Client, &bufferFrames), "Reading the buffer size");
                BufferFrames = (int)bufferFrames;
                FinishOpen();
            }
            catch
            {
                Close();
                throw;
            }
            finally
            {
                Release(device);
                Release(enumerator);
            }
        }

        private void OpenShared(nint device, WaveFormatExtensibleData format, SampleType type)
        {
            Rate = (int)format.SamplesPerSec;
            Channels = format.Channels;
            Type = type;
            SampleBytes = format.BitsPerSample / 8;
            FrameBytes = format.BlockAlign;
            // Ask for our block size; Windows rounds up to its engine period and adds its own buffering.
            var duration = (long)Math.Round(Frames * 1e7 / Rate);
            Check(Initialize(Client, ShareModeShared, StreamFlagsEventCallback, duration, 0, &format), "Opening the device in shared mode");
            FinishOpen();
        }

        private void FinishOpen()
        {
            uint bufferFrames;
            Check(GetBufferSize(Client, &bufferFrames), "Reading the buffer size");
            BufferFrames = (int)bufferFrames;
            if (BufferFrames > IAudioCallback.MaxFrames) throw new WasapiException(E_UnsupportedFormat, $"Buffer of {BufferFrames} frames is too large");
            long latency;
            LatencyFrames = GetStreamLatency(Client, &latency) >= 0 && latency > 0 ? (int)Math.Round(latency * 1e-7 * Rate) : BufferFrames;
            if (Shared) LatencyFrames += BufferFrames; // the shared engine's own buffer on top of the stream latency

            Check(SetEventHandle(Client, Event), "Setting the event handle");
            var iid = _isRender ? IidAudioRenderClient : IidAudioCaptureClient;
            nint service;
            Check(GetService(Client, &iid, &service), "Getting the stream service");
            Service = service;
        }

        private static nint ActivateClient(nint device)
        {
            nint client;
            var iid = IidAudioClient;
            Check(Activate(device, &iid, CLSCTX_ALL, &client), "Activating the audio client");
            return client;
        }

        protected void Close()
        {
            if (Client != 0) Wasapi.Stop(Client);
            Release(Service);
            Release(Client);
            Service = Client = 0;
        }

        protected static void Check(int hr, string what)
        {
            if (hr < 0) throw new WasapiException(hr, what);
        }
    }

    /// <summary>The master: pulls every input, runs the engine, writes the device buffer.</summary>
    private sealed class RenderStream(WasapiBackend backend, string deviceId, int frames, bool allowShared)
        : StreamThread(backend, deviceId, 48000, frames, isRender: true, allowShared)
    {
        private volatile bool _lost;
        public bool Lost => _lost;

        protected override void Run()
        {
            var bufferFrames = BufferFrames;
            var n = bufferFrames;
            var inputCount = Backend._inputCount;
            var scratch = (float*)NativeMemory.AlignedAlloc((nuint)(sizeof(float) * n * (EngineAbi.MaxInputs + 2)), 64);
            var inputs = stackalloc float*[EngineAbi.MaxInputs];
            for (var k = 0; k < EngineAbi.MaxInputs; k++) inputs[k] = scratch + k * n;
            float* outL = scratch + EngineAbi.MaxInputs * n, outR = outL + n;
            var timeoutMs = (uint)Math.Max(20, 4 * n * 1000 / Rate);
            var task = BoostThread();
            try
            {
                // Exclusive event mode: prime one silent period, then every event asks for exactly one period.
                // Shared mode: fill whatever the buffer has room for (padding = frames still queued).
                byte* data;
                if (RenderGetBuffer(Service, (uint)n, &data) >= 0) RenderReleaseBuffer(Service, (uint)n, BufferFlagsSilent);
                var shared = Shared;
                Check(Wasapi.Start(Client), "Starting the output");
                long underruns = 0;
                while (!StopRequested)
                {
                    if (WaitForSingleObject(Event, timeoutMs) == WAIT_TIMEOUT) { Backend.FlagXrun(); continue; }
                    if (StopRequested) break;
                    var now = Monotonic.NowNs();
                    if (shared)
                    {
                        uint padding;
                        if (GetCurrentPadding(Client, &padding) == E_DeviceInvalidated) { _lost = true; break; }
                        n = bufferFrames - (int)padding;
                        if (n <= 0) continue;
                    }

                    long total = 0;
                    for (var k = 0; k < inputCount; k++)
                    {
                        var c = Backend._compensators[k];
                        if (c is null) { new Span<float>(inputs[k], n).Clear(); continue; }
                        c.Pull(new Span<float>(inputs[k], n), now);
                        total += c.Underruns + c.Resyncs;
                    }
                    var xrun = Interlocked.Exchange(ref Backend._xrunPending, 0) != 0 || total != underruns;
                    underruns = total;

                    _callback!.Process(inputs, inputCount, outL, outR, n, Rate, now, (long)(n * 1e9 / Rate), -1, xrun);

                    var hr = RenderGetBuffer(Service, (uint)n, &data);
                    if (hr == E_DeviceInvalidated) { _lost = true; break; }
                    if (hr < 0) continue;
                    SampleCodec.FromFloat(outL, Type, data, FrameBytes, n);
                    if (Channels > 1) SampleCodec.FromFloat(outR, Type, data + SampleBytes, FrameBytes, n);
                    for (var ch = 2; ch < Channels; ch++) SampleCodec.Silence(data + ch * SampleBytes, Type, FrameBytes, n);
                    RenderReleaseBuffer(Service, (uint)n, 0);
                }
            }
            catch (WasapiException) { _lost = true; }
            finally
            {
                UnboostThread(task);
                NativeMemory.AlignedFree(scratch);
            }
        }
    }

    /// <summary>One input device: converts the wanted channels and pushes them, timestamped, into the compensators.</summary>
    private sealed class CaptureStream(WasapiBackend backend, string deviceId, int preferredRate, int frames, bool allowShared, (int Index, int Channel)[] inputs)
        : StreamThread(backend, deviceId, preferredRate, frames, isRender: false, allowShared)
    {
        private const int Chunk = 1024;
        private volatile bool _connected = true;
        public bool Connected => _connected;
        public (int Index, int Channel)[] Inputs { get; } = inputs;

        protected override void Run()
        {
            var scratch = (float*)NativeMemory.AlignedAlloc(sizeof(float) * Chunk, 64);
            var task = BoostThread();
            var rate = Rate;
            try
            {
                Check(Wasapi.Start(Client), "Starting the input");
                while (!StopRequested)
                {
                    _ = WaitForSingleObject(Event, 200);
                    if (StopRequested) break;
                    if (Drain(scratch)) continue;

                    // Unplugged: release everything and retry once a second at the same rate.
                    _connected = false;
                    Close();
                    while (!StopRequested)
                    {
                        Thread.Sleep(1000);
                        if (StopRequested) break;
                        try
                        {
                            Open(rate, requireRate: true, shared: Shared);
                            Check(Wasapi.Start(Client), "Starting the input");
                            _connected = true;
                            break;
                        }
                        catch (WasapiException) { Close(); }
                    }
                }
            }
            catch (WasapiException) { _connected = false; }
            finally
            {
                UnboostThread(task);
                NativeMemory.AlignedFree(scratch);
            }
        }

        /// <summary>Moves every pending packet into the compensators; false if the device is gone.</summary>
        private bool Drain(float* scratch)
        {
            while (true)
            {
                uint pending;
                var hr = GetNextPacketSize(Service, &pending);
                if (hr == E_DeviceInvalidated) return false;
                if (hr < 0 || pending == 0) return true;

                byte* data;
                uint frames, flags;
                ulong devicePosition, qpcPosition;
                hr = CaptureGetBuffer(Service, &data, &frames, &flags, &devicePosition, &qpcPosition);
                if (hr == E_DeviceInvalidated) return false;
                if (hr < 0) return true;
                if ((flags & BufferFlagsDiscontinuity) != 0) Backend.FlagXrun();

                // qpcPosition is in 100 ns units of QueryPerformanceCounter, the clock behind Monotonic on Windows.
                // QPC time of the packet's first frame, but never later than "now minus the packet" (Wine, for one,
                // stamps packets at delivery): a sample can't arrive before it was recorded.
                var durationNs = (long)(frames * 1e9 / Rate);
                var latestFirstNs = Monotonic.NowNs() - durationNs;
                var firstNs = qpcPosition != 0 ? Math.Min((long)qpcPosition * 100, latestFirstNs) : latestFirstNs;
                for (var offset = 0; offset < frames; offset += Chunk)
                {
                    var count = Math.Min(Chunk, (int)frames - offset);
                    var arrivalNs = firstNs + (long)((offset + count) * 1e9 / Rate);
                    foreach (var (index, channel) in Inputs)
                    {
                        if ((flags & BufferFlagsSilent) != 0) new Span<float>(scratch, count).Clear();
                        else SampleCodec.ToFloat(data + offset * FrameBytes + channel * SampleBytes, FrameBytes, Type, scratch, count);
                        Backend._compensators[index]?.Push(new ReadOnlySpan<float>(scratch, count), arrivalNs);
                    }
                }
                CaptureReleaseBuffer(Service, frames);
            }
        }
    }
}
