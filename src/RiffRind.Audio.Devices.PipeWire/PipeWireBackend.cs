using System.Runtime.InteropServices;
using RiffRind.Audio.Engine;

namespace RiffRind.Audio.Devices.PipeWire;

/// <summary>
/// Native PipeWire backend (ADR 0002): a pw_filter with DSP ports whose process callback runs on
/// PipeWire's RT data thread. Devices are discovered and linked through the registry, and links are
/// re-created when a device disappears and comes back (e.g. a USB re-enumeration).
/// </summary>
/// <remarks>
/// One instance per process: native callbacks find it through a static field.
/// Everything except <see cref="OnProcess"/> runs on the control thread (holding the loop lock) or
/// on the PipeWire loop thread (which holds the lock while dispatching).
/// </remarks>
public sealed unsafe class PipeWireBackend : IAudioBackend
{
    /// <summary>The kernel the audio thread drives (set by <see cref="Start"/>).</summary>
    private static IAudioCallback? _callback;
    private const string NodeName = "riffrind";

    private static PipeWireBackend? _instance;

    // Native state; event tables and hooks must stay at fixed addresses while registered.
    private nint _loop, _context, _core, _registry, _filter;
    private Pw.CoreEvents* _coreEvents;
    private Pw.RegistryEvents* _registryEvents;
    private Pw.FilterEvents* _filterEvents;
    private void* _coreHook, _registryHook, _filterHook;
    private int _syncSeq = -1;
    private bool _syncDone;

    // Accessed by the RT thread: port data pointers, written before connect and cleared after disconnect.
    private static readonly void*[] InPorts = new void*[EngineAbi.MaxInputs];
    private static int _inputCount;
    private static void* _outL, _outR;

    private readonly PwGraph _graph = new();
    private readonly Dictionary<(uint Out, uint In), nint> _links = new();
    private readonly bool[] _inputConnected = new bool[EngineAbi.MaxInputs];   // as Reconcile last found them
    private bool _outputConnected;
    private EngineConfig _config;
    private List<(string Device, int Channel)> _inputs = [];
    private bool _running;
    private uint _ourNodeId = Pw.IdInvalid;
    private LatencyParam? _captureLatency, _playbackLatency;
    private Pw.PortEvents* _portEvents;
    private readonly (nint Proxy, nint Hook)[] _portProxies = new (nint, nint)[2]; // [0] our "in_1", [1] our "out_l"

    private bool? _available;

    public BackendKind Kind => BackendKind.PipeWire;
    public string Name => _available == true ? $"PipeWire {Pw.LibraryVersion}" : "PipeWire";
    public string? LastError { get; private set; }

    public bool IsAvailable => _available ??= TryConnect();

    private bool TryConnect()
    {
        try
        {
            Connect();
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            LastError = e.Message;
            Disconnect();
            return false;
        }
    }

    private void Connect()
    {
        if (_instance is not null && _instance != this) throw new InvalidOperationException("Only one PipeWire backend per process.");
        _instance = this;
        Pw.Init(null, null);

        _loop = Pw.ThreadLoopNew("riffrind-pw", 0);
        _context = Pw.ContextNew(Pw.ThreadLoopGetLoop(_loop), 0, 0);
        if (_context == 0) throw new InvalidOperationException("pw_context_new failed");
        if (Pw.ThreadLoopStart(_loop) < 0) throw new InvalidOperationException("pw_thread_loop_start failed");

        Pw.ThreadLoopLock(_loop);
        try
        {
            _core = Pw.ContextConnect(_context, 0, 0);
            if (_core == 0) throw new InvalidOperationException("Cannot connect to the PipeWire daemon.");

            _coreEvents = Alloc<Pw.CoreEvents>();
            _coreEvents->Version = 1;
            _coreEvents->Done = &OnCoreDone;
            _coreEvents->Error = &OnCoreError;
            _coreHook = NativeMemory.AllocZeroed(Pw.Layout.HookSize);
            Pw.CoreAddListener(_core, _coreHook, _coreEvents, 0);

            _registry = Pw.CoreGetRegistry(_core);
            _registryEvents = Alloc<Pw.RegistryEvents>();
            _registryEvents->Version = 0;
            _registryEvents->Global = &OnGlobal;
            _registryEvents->GlobalRemove = &OnGlobalRemove;
            _registryHook = NativeMemory.AllocZeroed(Pw.Layout.HookSize);
            Pw.RegistryAddListener(_registry, _registryHook, _registryEvents, 0);

            RoundTrip(); // all existing globals have been announced after this
        }
        finally
        {
            Pw.ThreadLoopUnlock(_loop);
        }
    }

    private static T* Alloc<T>() where T : unmanaged => (T*)NativeMemory.AllocZeroed((nuint)sizeof(T));

    /// <summary>Waits until the server has processed everything we sent. Caller holds the loop lock.</summary>
    private void RoundTrip()
    {
        _syncDone = false;
        _syncSeq = Pw.CoreSync(_core, Pw.IdCore, 0);
        var deadline = Environment.TickCount64 + 3000;
        while (!_syncDone && Environment.TickCount64 < deadline) _ = Pw.ThreadLoopTimedWait(_loop, 1);
    }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        if (!IsAvailable) return [];
        Pw.ThreadLoopLock(_loop);
        try { return _graph.Devices(_ourNodeId); }
        finally { Pw.ThreadLoopUnlock(_loop); }
    }

    public string? Start(in EngineConfig config, IAudioCallback callback)
    {
        if (!IsAvailable) return LastError ?? "PipeWire is not available.";
        if (_running) Stop();
        _config = config;
        _inputs = config.InputList();
        _captureLatency = _playbackLatency = null;
        LastError = null;
        (_callback = callback).OnStart(_inputs.Count);

        var frames = Math.Clamp(config.Frames, 16, 8192);
        Pw.ThreadLoopLock(_loop);
        try
        {
            var props = Pw.PropertiesNewString(
                $"media.type=Audio media.category=Filter media.role=DSP node.name={NodeName} node.description=RiffRind " +
                $"node.latency={frames}/48000 node.force-quantum={frames} node.always-process=true node.want-driver=true");
            _filter = Pw.FilterNew(_core, NodeName, props);
            if (_filter == 0) return "pw_filter_new failed";

            _filterEvents = Alloc<Pw.FilterEvents>();
            _filterEvents->Version = 1;
            _filterEvents->StateChanged = &OnStateChanged;
            _filterEvents->Process = &OnProcess;
            _filterHook = NativeMemory.AllocZeroed(Pw.Layout.HookSize);
            Pw.FilterAddListener(_filter, _filterHook, _filterEvents, 0);

            for (var k = 0; k < _inputs.Count; k++) InPorts[k] = AddPort(Pw.DirectionInput, PwGraph.InputPortName(k));
            Volatile.Write(ref _inputCount, _inputs.Count);
            _outL = AddPort(Pw.DirectionOutput, "out_l");
            _outR = AddPort(Pw.DirectionOutput, "out_r");
            var rc = Pw.FilterConnect(_filter, Pw.FilterFlagRtProcess, null, 0);
            if (rc < 0) { DestroyFilter(); return $"pw_filter_connect failed ({rc})"; }

            _running = true;
            RoundTrip();
            Reconcile();
            RoundTrip(); // let link errors (if any) arrive before we return
            return LastError;
        }
        finally
        {
            Pw.ThreadLoopUnlock(_loop);
        }
    }

    private void* AddPort(uint direction, string name) =>
        Pw.FilterAddPort(_filter, direction, Pw.PortFlagMapBuffers, 8,
            Pw.PropertiesNewString($"format.dsp=\"32 bit float mono audio\" port.name={name}"), null, 0);

    public void Stop()
    {
        if (_loop == 0 || !_running) return;
        Pw.ThreadLoopLock(_loop);
        try
        {
            _running = false;
            foreach (var proxy in _links.Values) Pw.ProxyDestroy(proxy);
            _links.Clear();
            Array.Clear(_inputConnected);
            _outputConnected = false;
            ReleasePortProxies();
            DestroyFilter();
        }
        finally
        {
            Pw.ThreadLoopUnlock(_loop);
        }
    }

    private void DestroyFilter()
    {
        if (_filter == 0) return;
        _ = Pw.FilterDisconnect(_filter);
        Pw.FilterDestroy(_filter); // also removes our listener hook
        _filter = 0;
        Volatile.Write(ref _inputCount, 0);
        Array.Clear(InPorts);
        _outL = _outR = null;
        _ourNodeId = Pw.IdInvalid;
        NativeMemory.Free(_filterEvents); _filterEvents = null;
        NativeMemory.Free(_filterHook); _filterHook = null;
    }

    public BackendStatus GetStatus(int frames, int sampleRate)
    {
        var status = BackendStatus.Stopped();
        if (_loop == 0) return status;
        Pw.ThreadLoopLock(_loop);
        try
        {
            status.State = _running ? EngineState.Running : LastError is null ? EngineState.Stopped : EngineState.Error;
            if (!_running) return status;
            // Read from what Reconcile last found: this is polled every frame of the UI, and garbage made here is
            // collected in the engine's runtime, under the audio thread.
            for (var k = 0; k < _inputs.Count && k < _inputConnected.Length; k++) status.SetInput(k, _inputConnected[k]);
            status.OutputConnected = _outputConnected;
            var quantum = frames > 0 ? frames : _config.Frames;
            var rate = sampleRate > 0 ? sampleRate : 48000;
            if (_captureLatency is { } c) status.CaptureLatencyFrames = (float)c.Frames(quantum, rate);
            if (_playbackLatency is { } p) status.PlaybackLatencyFrames = (float)p.Frames(quantum, rate);
        }
        finally
        {
            Pw.ThreadLoopUnlock(_loop);
        }
        return status;
    }

    /// <summary>Creates missing links and forgets links whose ports went away. Loop thread / lock held.</summary>
    private void Reconcile()
    {
        if (!_running || _ourNodeId == Pw.IdInvalid) return;
        var desired = _graph.DesiredLinks(_ourNodeId, _inputs, _config.OutputDevice);
        foreach (var key in _links.Keys.Where(k => !desired.Contains(k)).ToList())
        {
            Pw.ProxyDestroy(_links[key]);
            _links.Remove(key);
        }
        foreach (var link in desired)
            if (!_links.ContainsKey(link)) _links[link] = CreateLink(link.OutputPort, link.InputPort);
        NoteConnections(desired);
        WatchPortLatency(0, PwGraph.InputPortName(0));
        WatchPortLatency(1, "out_l");
    }

    /// <summary>Which of our ports are linked to what they should be, for <see cref="GetStatus"/>. Loop thread / lock held.</summary>
    private void NoteConnections(IReadOnlyCollection<(uint OutputPort, uint InputPort)> desired)
    {
        var ours = _graph.Ports.Values.Where(p => p.NodeId == _ourNodeId).ToList();
        for (var k = 0; k < _inputConnected.Length; k++)
        {
            var portId = k < _inputs.Count ? ours.FirstOrDefault(p => !p.IsOutput && p.Name == PwGraph.InputPortName(k))?.Id : null;
            _inputConnected[k] = portId is not null && desired.Any(l => l.InputPort == portId && _links.ContainsKey(l));
        }
        var outIds = ours.Where(p => p.IsOutput).Select(p => p.Id).ToHashSet();
        _outputConnected = desired.Any(l => outIds.Contains(l.OutputPort) && _links.ContainsKey(l));
    }

    /// <summary>
    /// pw_filter doesn't pass SPA_PARAM_Latency to param_changed, so we bind our own port as a proxy
    /// and subscribe to its Latency param. PipeWire propagates the device latency onto our ports.
    /// </summary>
    private void WatchPortLatency(int slot, string portName)
    {
        if (_portProxies[slot].Proxy != 0) return;
        var port = _graph.Ports.Values.FirstOrDefault(p => p.NodeId == _ourNodeId && p.Name == portName);
        if (port is null) return;
        if (_portEvents == null)
        {
            _portEvents = Alloc<Pw.PortEvents>();
            _portEvents->Param = &OnPortParam;
        }
        nint proxy;
        fixed (byte* type = "PipeWire:Interface:Port\0"u8) proxy = Pw.RegistryBind(_registry, port.Id, type, Pw.VersionPort);
        if (proxy == 0) return;
        var hook = (nint)NativeMemory.AllocZeroed(Pw.Layout.HookSize);
        Pw.PortAddListener(proxy, (void*)hook, _portEvents, slot);
        var ids = stackalloc uint[] { Pw.ParamLatency };
        Pw.PortSubscribeParams(proxy, ids, 1);
        _portProxies[slot] = (proxy, hook);
    }

    private void ReleasePortProxies()
    {
        for (var i = 0; i < _portProxies.Length; i++)
        {
            var (proxy, hook) = _portProxies[i];
            if (proxy != 0) Pw.ProxyDestroy(proxy); // removes the listener hook
            if (hook != 0) NativeMemory.Free((void*)hook);
            _portProxies[i] = default;
        }
    }

    private nint CreateLink(uint outputPort, uint inputPort)
    {
        // object.linger=false: the link is owned by our client and goes away with it.
        string[] kv = ["link.output.port", outputPort.ToString(), "link.input.port", inputPort.ToString(), "object.linger", "false"];
        var strings = new nint[kv.Length];
        var items = stackalloc Pw.SpaDictItem[kv.Length / 2];
        try
        {
            for (var i = 0; i < kv.Length; i++) strings[i] = Marshal.StringToCoTaskMemUTF8(kv[i]);
            for (var i = 0; i < kv.Length / 2; i++) items[i] = new Pw.SpaDictItem { Key = (byte*)strings[2 * i], Value = (byte*)strings[2 * i + 1] };
            var dict = new Pw.SpaDict { NItems = (uint)(kv.Length / 2), Items = items };
            fixed (byte* factory = "link-factory\0"u8)
            fixed (byte* type = "PipeWire:Interface:Link\0"u8)
                return Pw.CoreCreateObject(_core, factory, type, Pw.VersionLink, &dict);
        }
        finally
        {
            foreach (var s in strings) Marshal.FreeCoTaskMem(s);
        }
    }

    private void Disconnect()
    {
        if (_loop != 0) Pw.ThreadLoopStop(_loop);
        if (_core != 0) _ = Pw.CoreDisconnect(_core); // destroys the registry proxy and remaining link proxies
        if (_context != 0) Pw.ContextDestroy(_context);
        if (_loop != 0) Pw.ThreadLoopDestroy(_loop);
        _core = _context = _loop = _registry = 0;
        NativeMemory.Free(_coreEvents); _coreEvents = null;
        NativeMemory.Free(_registryEvents); _registryEvents = null;
        NativeMemory.Free(_coreHook); _coreHook = null;
        NativeMemory.Free(_registryHook); _registryHook = null;
        NativeMemory.Free(_portEvents); _portEvents = null;
        if (_instance == this) _instance = null;
    }

    public void Dispose()
    {
        Stop();
        if (_loop != 0) Disconnect();
        _available = null;
    }

    // ---------------- native callbacks ----------------

    [UnmanagedCallersOnly]
    private static void OnCoreDone(nint data, uint id, int seq)
    {
        var self = _instance;
        if (self is null || id != Pw.IdCore || seq != self._syncSeq) return;
        self._syncDone = true;
        Pw.ThreadLoopSignal(self._loop, false);
    }

    [UnmanagedCallersOnly]
    private static void OnCoreError(nint data, uint id, int seq, int res, byte* message)
    {
        var self = _instance;
        if (self is null) return;
        self.LastError = $"PipeWire error on object {id}: {Marshal.PtrToStringUTF8((nint)message)} ({res})";
    }

    [UnmanagedCallersOnly]
    private static void OnGlobal(nint data, uint id, uint permissions, byte* type, uint version, Pw.SpaDict* props)
    {
        var self = _instance;
        if (self is null) return;
        var typeName = Marshal.PtrToStringUTF8((nint)type);
        if (typeName == Pw.TypeNode) self._graph.AddNode(id, Pw.ToDictionary(props));
        else if (typeName == Pw.TypePort) self._graph.AddPort(id, Pw.ToDictionary(props));
        else return;
        self.Reconcile();
    }

    [UnmanagedCallersOnly]
    private static void OnGlobalRemove(nint data, uint id)
    {
        var self = _instance;
        if (self is null || !self._graph.Remove(id)) return;
        self.Reconcile();
    }

    [UnmanagedCallersOnly]
    private static void OnStateChanged(nint data, int oldState, int state, byte* error)
    {
        var self = _instance;
        if (self is null || self._filter == 0) return;
        if (state < 0) self.LastError = $"Filter error: {Marshal.PtrToStringUTF8((nint)error)}";
        var nodeId = Pw.FilterGetNodeId(self._filter);
        if (nodeId != self._ourNodeId)
        {
            self._ourNodeId = nodeId;
            self.Reconcile();
        }
    }

    [UnmanagedCallersOnly]
    private static void OnPortParam(nint data, int seq, uint id, uint index, uint next, byte* param)
    {
        var self = _instance;
        if (self is null || id != Pw.ParamLatency || LatencyParam.Parse(param) is not { } latency) return;
        // Our input port carries the capture side (direction input), our output port the playback side.
        if (data == 0 && latency.Direction == Pw.DirectionInput) self._captureLatency = latency;
        else if (data == 1 && latency.Direction == Pw.DirectionOutput) self._playbackLatency = latency;
    }

    [UnmanagedCallersOnly]
    private static void OnProcess(nint data, Pw.SpaIoPosition* pos)
    {
        var n = (uint)pos->Duration;
        if (n == 0) return;
        var rate = pos->RateDenom == 0 ? 48000 : (int)(pos->RateDenom / Math.Max(1, pos->RateNum));
        var periodNs = (long)(n * 1_000_000_000UL / (ulong)rate);
        var inputCount = Volatile.Read(ref _inputCount);
        var inputs = stackalloc float*[EngineAbi.MaxInputs];
        for (var k = 0; k < inputCount; k++) inputs[k] = InPorts[k] == null ? null : Pw.FilterGetDspBuffer(InPorts[k], n);
        _callback!.Process(inputs, inputCount,
            _outL == null ? null : Pw.FilterGetDspBuffer(_outL, n),
            _outR == null ? null : Pw.FilterGetDspBuffer(_outR, n),
            (int)n, rate, (long)pos->Nsec, periodNs, (long)pos->Position,
            (pos->ClockFlags & Pw.SpaIoPosition.ClockFlagXrunRecover) != 0);
    }
}
