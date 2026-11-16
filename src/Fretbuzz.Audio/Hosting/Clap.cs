using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Fretbuzz.Audio.Hosting;

// CLAP 1.2 ABI (github.com/free-audio/clap, MIT). Field for field from the headers; C bool is a byte.

[StructLayout(LayoutKind.Sequential)]
internal struct ClapVersion { public uint Major, Minor, Revision; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginEntry
{
    public ClapVersion Version;
    public delegate* unmanaged<byte*, byte> Init;
    public delegate* unmanaged<void> Deinit;
    public delegate* unmanaged<byte*, void*> GetFactory;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginFactory
{
    public delegate* unmanaged<ClapPluginFactory*, uint> GetPluginCount;
    public delegate* unmanaged<ClapPluginFactory*, uint, ClapDescriptor*> GetPluginDescriptor;
    public delegate* unmanaged<ClapPluginFactory*, ClapHost*, byte*, ClapPluginStruct*> CreatePlugin;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapDescriptor
{
    public ClapVersion Version;
    public byte* Id, Name, Vendor, Url, ManualUrl, SupportUrl, VersionText, Description;
    public byte** Features;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapHost
{
    public ClapVersion Version;
    public nint HostData;
    public byte* Name, Vendor, Url, VersionText;
    public delegate* unmanaged<ClapHost*, byte*, void*> GetExtension;
    public delegate* unmanaged<ClapHost*, void> RequestRestart;
    public delegate* unmanaged<ClapHost*, void> RequestProcess;
    public delegate* unmanaged<ClapHost*, void> RequestCallback;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginStruct
{
    public ClapDescriptor* Desc;
    public void* PluginData;
    public delegate* unmanaged<ClapPluginStruct*, byte> Init;
    public delegate* unmanaged<ClapPluginStruct*, void> Destroy;
    public delegate* unmanaged<ClapPluginStruct*, double, uint, uint, byte> Activate;
    public delegate* unmanaged<ClapPluginStruct*, void> Deactivate;
    public delegate* unmanaged<ClapPluginStruct*, byte> StartProcessing;
    public delegate* unmanaged<ClapPluginStruct*, void> StopProcessing;
    public delegate* unmanaged<ClapPluginStruct*, void> Reset;
    public delegate* unmanaged<ClapPluginStruct*, ClapProcess*, int> Process;
    public delegate* unmanaged<ClapPluginStruct*, byte*, void*> GetExtension;
    public delegate* unmanaged<ClapPluginStruct*, void> OnMainThread;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapAudioBuffer
{
    public float** Data32;
    public double** Data64;
    public uint ChannelCount;
    public uint Latency;
    public ulong ConstantMask;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapProcess
{
    public long SteadyTime;
    public uint FramesCount;
    public void* Transport;
    public ClapAudioBuffer* AudioInputs;
    public ClapAudioBuffer* AudioOutputs;
    public uint AudioInputsCount;
    public uint AudioOutputsCount;
    public ClapInputEvents* InEvents;
    public ClapOutputEvents* OutEvents;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapInputEvents
{
    public void* Ctx;
    public delegate* unmanaged<ClapInputEvents*, uint> Size;
    public delegate* unmanaged<ClapInputEvents*, uint, ClapEventHeader*> Get;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapOutputEvents
{
    public void* Ctx;
    public delegate* unmanaged<ClapOutputEvents*, ClapEventHeader*, byte> TryPush;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ClapEventHeader
{
    public uint Size, Time;
    public ushort SpaceId, Type;
    public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapParamValueEvent
{
    public ClapEventHeader Header;
    public uint ParamId;
    public void* Cookie;
    public int NoteId;
    public short PortIndex, Channel, Key;
    public double Value;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapParamInfo
{
    public uint Id;
    public uint Flags;
    public void* Cookie;
    public fixed byte Name[256];
    public fixed byte Module[1024];
    public double MinValue, MaxValue, DefaultValue;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapAudioPortInfo
{
    public uint Id;
    public fixed byte Name[256];
    public uint Flags;
    public uint ChannelCount;
    public byte* PortType;
    public uint InPlacePair;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginParams
{
    public delegate* unmanaged<ClapPluginStruct*, uint> Count;
    public delegate* unmanaged<ClapPluginStruct*, uint, ClapParamInfo*, byte> GetInfo;
    public delegate* unmanaged<ClapPluginStruct*, uint, double*, byte> GetValue;
    public delegate* unmanaged<ClapPluginStruct*, uint, double, byte*, uint, byte> ValueToText;
    public delegate* unmanaged<ClapPluginStruct*, uint, byte*, double*, byte> TextToValue;
    public delegate* unmanaged<ClapPluginStruct*, ClapInputEvents*, ClapOutputEvents*, void> Flush;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginAudioPorts
{
    public delegate* unmanaged<ClapPluginStruct*, byte, uint> Count;
    public delegate* unmanaged<ClapPluginStruct*, uint, byte, ClapAudioPortInfo*, byte> Get;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapStream
{
    public void* Ctx;
    public void* ReadOrWrite; // read(stream, buffer, size) or write(stream, buffer, size): int64
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginState
{
    public delegate* unmanaged<ClapPluginStruct*, ClapStream*, byte> Save;
    public delegate* unmanaged<ClapPluginStruct*, ClapStream*, byte> Load;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginLatency { public delegate* unmanaged<ClapPluginStruct*, uint> Get; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginTimer { public delegate* unmanaged<ClapPluginStruct*, uint, void> OnTimer; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginFd { public delegate* unmanaged<ClapPluginStruct*, int, uint, void> OnFd; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapWindow
{
    public byte* Api;
    public nint Handle; // union: x11 window id, HWND, NSView*
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ClapPluginGui
{
    public delegate* unmanaged<ClapPluginStruct*, byte*, byte, byte> IsApiSupported;
    public delegate* unmanaged<ClapPluginStruct*, byte**, byte*, byte> GetPreferredApi;
    public delegate* unmanaged<ClapPluginStruct*, byte*, byte, byte> Create;
    public delegate* unmanaged<ClapPluginStruct*, void> Destroy;
    public delegate* unmanaged<ClapPluginStruct*, double, byte> SetScale;
    public delegate* unmanaged<ClapPluginStruct*, uint*, uint*, byte> GetSize;
    public delegate* unmanaged<ClapPluginStruct*, byte> CanResize;
    public delegate* unmanaged<ClapPluginStruct*, void*, byte> GetResizeHints;
    public delegate* unmanaged<ClapPluginStruct*, uint*, uint*, byte> AdjustSize;
    public delegate* unmanaged<ClapPluginStruct*, uint, uint, byte> SetSize;
    public delegate* unmanaged<ClapPluginStruct*, ClapWindow*, byte> SetParent;
    public delegate* unmanaged<ClapPluginStruct*, ClapWindow*, byte> SetTransient;
    public delegate* unmanaged<ClapPluginStruct*, byte*, void> SuggestTitle;
    public delegate* unmanaged<ClapPluginStruct*, byte> Show;
    public delegate* unmanaged<ClapPluginStruct*, byte> Hide;
}

/// <summary>A plugin a CLAP file offers (from a scan).</summary>
public sealed record NativePluginDescription(PluginFormat Format, string Path, string Id, string Name, string Vendor,
    string Version, string[] Features, bool IsEffect);

/// <summary>A loaded <c>.clap</c> file. Stays loaded until the engine shuts down (unloading plugin code is unsafe).</summary>
internal sealed unsafe class ClapModule
{
    private static readonly Dictionary<string, ClapModule> Loaded = new(StringComparer.Ordinal);

    private ClapModule(nint lib, ClapPluginEntry* entry, ClapPluginFactory* factory)
    {
        Library = lib;
        Entry = entry;
        Factory = factory;
    }

    public nint Library { get; }
    public ClapPluginEntry* Entry { get; }
    public ClapPluginFactory* Factory { get; }

    public static ClapModule Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        if (Loaded.TryGetValue(path, out var module)) return module;
        var lib = NativeLibrary.Load(path);
        if (!NativeLibrary.TryGetExport(lib, "clap_entry", out var e)) throw new EntryPointNotFoundException($"{path} has no clap_entry");
        var entry = (ClapPluginEntry*)e;
        if (entry->Version.Major < 1) throw new BadImageFormatException($"CLAP version {entry->Version.Major}.{entry->Version.Minor} is too old");
        var pathUtf8 = Utf8.Alloc(path);
        if (entry->Init(pathUtf8) == 0) throw new IOException("the plugin's clap_entry.init failed");
        var idUtf8 = Utf8.Alloc("clap.plugin-factory");
        var factory = (ClapPluginFactory*)entry->GetFactory(idUtf8);
        if (factory == null) throw new EntryPointNotFoundException("no plugin factory");
        module = new ClapModule(lib, entry, factory);
        Loaded[path] = module;
        return module;
    }

    public List<NativePluginDescription> Describe(string path)
    {
        var result = new List<NativePluginDescription>();
        var n = Factory->GetPluginCount(Factory);
        for (uint i = 0; i < n; i++)
        {
            var d = Factory->GetPluginDescriptor(Factory, i);
            if (d == null) continue;
            var features = new List<string>();
            for (var f = d->Features; f != null && *f != null; f++) features.Add(Utf8.Read(*f));
            var effect = features.Contains("audio-effect") || !features.Contains("instrument") && !features.Contains("note-effect");
            result.Add(new NativePluginDescription(PluginFormat.Clap, path, Utf8.Read(d->Id), Utf8.Read(d->Name),
                Utf8.Read(d->Vendor), Utf8.Read(d->VersionText), [.. features], effect));
        }
        return result;
    }
}

/// <summary>A CLAP plugin instance.</summary>
internal sealed unsafe class ClapPlugin : NativePlugin
{
    private readonly ClapHost* _host;
    private readonly GCHandle _self;
    private ClapPluginStruct* _plugin;
    private ClapPluginParams* _params;
    private ClapPluginAudioPorts* _ports;
    private ClapPluginState* _state;
    private ClapPluginLatency* _latency;
    private ClapPluginTimer* _timer;
    private ClapPluginFd* _fd;
    private ClapPluginGui* _gui;

    // Process scaffolding, allocated once (native memory: the plugin holds pointers during process()).
    private readonly ClapProcess* _process;
    private readonly ClapAudioBuffer* _buffers;   // [0] input, [1] output
    private readonly float** _channels;           // [0..1] input, [2..3] output
    private readonly ClapInputEvents* _inEvents;
    private readonly ClapOutputEvents* _outEvents;
    private readonly ClapParamValueEvent* _events;
    private uint _eventCount;
    private const int MaxEvents = 256;
    private long _steadyTime;

    private int _callbackRequested, _restartRequested, _latencyChanged, _rescanParams;
    private PluginWindow? _window;
    private bool _floating;

    private ClapPlugin(string path, string id) : base(PluginFormat.Clap, path, id)
    {
        _self = GCHandle.Alloc(this);
        _host = (ClapHost*)NativeMemory.AllocZeroed((nuint)sizeof(ClapHost));
        *_host = new ClapHost
        {
            Version = new ClapVersion { Major = 1, Minor = 2, Revision = 0 },
            HostData = GCHandle.ToIntPtr(_self),
            Name = HostStrings.Name, Vendor = HostStrings.Vendor, Url = HostStrings.Url, VersionText = HostStrings.Version,
            GetExtension = &HostGetExtension,
            RequestRestart = &HostRequestRestart,
            RequestProcess = &HostRequestProcess,
            RequestCallback = &HostRequestCallback,
        };
        _process = (ClapProcess*)NativeMemory.AllocZeroed((nuint)sizeof(ClapProcess));
        _buffers = (ClapAudioBuffer*)NativeMemory.AllocZeroed(2, (nuint)sizeof(ClapAudioBuffer));
        _channels = (float**)NativeMemory.AllocZeroed(4, (nuint)sizeof(float*));
        _events = (ClapParamValueEvent*)NativeMemory.AllocZeroed(MaxEvents, (nuint)sizeof(ClapParamValueEvent));
        _inEvents = (ClapInputEvents*)NativeMemory.AllocZeroed((nuint)sizeof(ClapInputEvents));
        *_inEvents = new ClapInputEvents { Ctx = (void*)GCHandle.ToIntPtr(_self), Size = &InSize, Get = &InGet };
        _outEvents = (ClapOutputEvents*)NativeMemory.AllocZeroed((nuint)sizeof(ClapOutputEvents));
        *_outEvents = new ClapOutputEvents { Ctx = (void*)GCHandle.ToIntPtr(_self), TryPush = &OutTryPush };
    }

    public static ClapPlugin? Create(string path, string id, out string? error)
    {
        error = null;
        var module = ClapModule.Load(path);
        var plugin = new ClapPlugin(path, id);
        var idUtf8 = Utf8.Alloc(id);
        var p = module.Factory->CreatePlugin(module.Factory, plugin._host, idUtf8);
        NativeMemory.Free(idUtf8);
        if (p == null)
        {
            error = $"{System.IO.Path.GetFileName(path)} has no plugin \"{id}\"";
            plugin.FreeHost();
            return null;
        }
        plugin._plugin = p;
        if (p->Init(p) == 0)
        {
            error = $"{id}: init failed";
            p->Destroy(p);
            plugin._plugin = null;
            plugin.FreeHost();
            return null;
        }
        plugin.Name = Utf8.Read(p->Desc->Name);
        plugin.Vendor = Utf8.Read(p->Desc->Vendor);
        plugin._params = (ClapPluginParams*)plugin.Extension("clap.params");
        plugin._ports = (ClapPluginAudioPorts*)plugin.Extension("clap.audio-ports");
        plugin._state = (ClapPluginState*)plugin.Extension("clap.state");
        plugin._latency = (ClapPluginLatency*)plugin.Extension("clap.latency");
        plugin._timer = (ClapPluginTimer*)plugin.Extension("clap.timer-support");
        plugin._fd = (ClapPluginFd*)plugin.Extension("clap.posix-fd-support");
        plugin._gui = (ClapPluginGui*)plugin.Extension("clap.gui");
        plugin.ScanPorts();
        plugin.ScanParams();
        return plugin;
    }

    private void* Extension(string id)
    {
        var s = Utf8.Alloc(id);
        try { return _plugin->GetExtension(_plugin, s); }
        finally { NativeMemory.Free(s); }
    }

    private void ScanPorts()
    {
        InChannels = OutChannels = 2;
        if (_ports == null) return;
        ClapAudioPortInfo info;
        if (_ports->Count(_plugin, 1) > 0 && _ports->Get(_plugin, 0, 1, &info) != 0) InChannels = (int)Math.Clamp(info.ChannelCount, 1u, 2u);
        if (_ports->Count(_plugin, 0) > 0 && _ports->Get(_plugin, 0, 0, &info) != 0) OutChannels = (int)Math.Clamp(info.ChannelCount, 1u, 2u);
    }

    private void ScanParams()
    {
        if (_params == null) { Params = []; Values = []; IndexById = []; MarkParamsChanged(); return; }
        var n = _params->Count(_plugin);
        var ps = new List<NativeParam>();
        var values = new List<double>();
        var index = new Dictionary<uint, int>();
        ClapParamInfo info;
        for (uint i = 0; i < n; i++)
        {
            if (_params->GetInfo(_plugin, i, &info) == 0) continue;
            var f = info.Flags;
            ps.Add(new NativeParam(info.Id, Utf8.Read(info.Name, 256), Utf8.Read(info.Module, 1024), info.MinValue, info.MaxValue,
                info.DefaultValue, Stepped: (f & 1) != 0, Hidden: (f & 4) != 0, ReadOnly: (f & 8) != 0, Bypass: (f & 16) != 0,
                Steps: (f & 1) != 0 ? (int)Math.Round(info.MaxValue - info.MinValue) : 0));
            double v;
            values.Add(_params->GetValue(_plugin, info.Id, &v) != 0 ? v : info.DefaultValue);
            index[info.Id] = ps.Count - 1;
        }
        IndexById = index;
        Values = [.. values];
        Params = [.. ps];
        MarkParamsChanged();
    }

    private void RefreshValues()
    {
        if (_params == null) return;
        var ps = Params;
        var values = Values;
        for (var i = 0; i < ps.Length && i < values.Length; i++)
        {
            double v;
            if (_params->GetValue(_plugin, ps[i].Id, &v) != 0) Volatile.Write(ref values[i], v);
        }
    }

    public override bool HasGui => _gui != null && PluginWindow.Api is { } api && Supports(api);

    private bool Supports(string api)
    {
        var s = Utf8.Alloc(api);
        try { return _gui->IsApiSupported(_plugin, s, 0) != 0 || _gui->IsApiSupported(_plugin, s, 1) != 0; }
        finally { NativeMemory.Free(s); }
    }

    public override string ParamText(int index, double value)
    {
        var ps = Params;
        if ((uint)index >= (uint)ps.Length) return "";
        if (_params != null)
        {
            var buffer = stackalloc byte[256];
            buffer[0] = 0;
            if (_params->ValueToText(_plugin, ps[index].Id, value, buffer, 256) != 0) return Utf8.Read(buffer, 256);
        }
        return value.ToString(ps[index].Stepped ? "0" : "0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    protected override string? DoActivate(double sampleRate, int maxFrames)
    {
        if (_plugin->Activate(_plugin, sampleRate, 1, (uint)maxFrames) == 0) return $"{Name} refused to activate at {sampleRate} Hz";
        ScanPorts();
        Latency = _latency != null ? (int)_latency->Get(_plugin) : 0;
        return null;
    }

    protected override void DoDeactivate() => _plugin->Deactivate(_plugin);
    protected override bool DoStartProcessing() => _plugin->StartProcessing(_plugin) != 0;
    protected override void DoStopProcessing() => _plugin->StopProcessing(_plugin);
    protected override void DoReset() => _plugin->Reset(_plugin);

    private void LoadEvents(ParamChange* changes, int count)
    {
        _eventCount = (uint)Math.Min(count, MaxEvents);
        for (var i = 0; i < _eventCount; i++)
        {
            ref var e = ref _events[i];
            e.Header = new ClapEventHeader { Size = (uint)sizeof(ClapParamValueEvent), Time = 0, SpaceId = 0, Type = 5, Flags = 1 /* live */ };
            e.ParamId = changes[i].Id;
            e.Cookie = null;
            e.NoteId = -1;
            e.PortIndex = e.Channel = e.Key = -1;
            e.Value = changes[i].Value;
        }
    }

    protected override void DoProcess(float* left, float* right, int frames, ParamChange* changes, int count)
    {
        LoadEvents(changes, count);
        var inCh = InChannels;
        var outCh = OutChannels;
        // Inputs: mono plugins get a mono signal (a stereo one downmixed); stereo plugins get L/R (L twice if mono).
        if (inCh == 1 && right != null)
        {
            for (var i = 0; i < frames; i++) Mono[i] = 0.5f * (left[i] + right[i]);
            _channels[0] = Mono;
        }
        else _channels[0] = left;
        _channels[1] = right != null ? right : left;
        _channels[2] = OutL;
        _channels[3] = OutR;
        _buffers[0] = new ClapAudioBuffer { Data32 = _channels, ChannelCount = (uint)inCh };
        _buffers[1] = new ClapAudioBuffer { Data32 = _channels + 2, ChannelCount = (uint)outCh };
        *_process = new ClapProcess
        {
            SteadyTime = _steadyTime, FramesCount = (uint)frames, Transport = null,
            AudioInputs = _buffers, AudioOutputs = _buffers + 1, AudioInputsCount = 1, AudioOutputsCount = 1,
            InEvents = _inEvents, OutEvents = _outEvents,
        };
        _steadyTime += frames;
        var status = _plugin->Process(_plugin, _process);
        _eventCount = 0;
        if (status == 0) { Fault = $"{Name} reported a processing error"; return; }
        CopyOut(left, right, frames, outCh);
    }

    protected override void DoFlush(ParamChange* changes, int count)
    {
        if (_params == null) return;
        LoadEvents(changes, count);
        _params->Flush(_plugin, _inEvents, _outEvents);
        _eventCount = 0;
    }

    public override byte[]? SaveState(out string? error)
    {
        error = null;
        if (_state == null) { error = "the plugin can't save its state"; return null; }
        var buffer = new MemoryStream();
        var handle = GCHandle.Alloc(buffer);
        try
        {
            var stream = new ClapStream { Ctx = (void*)GCHandle.ToIntPtr(handle), ReadOrWrite = (delegate* unmanaged<ClapStream*, byte*, ulong, long>)&StreamWrite };
            if (_state->Save(_plugin, &stream) == 0) { error = "the plugin failed to save its state"; return null; }
            return buffer.ToArray();
        }
        finally { handle.Free(); }
    }

    public override string? LoadState(byte[] state)
    {
        if (_state == null) return "the plugin can't load a state";
        var reader = new MemoryStream(state, writable: false);
        var handle = GCHandle.Alloc(reader);
        try
        {
            var stream = new ClapStream { Ctx = (void*)GCHandle.ToIntPtr(handle), ReadOrWrite = (delegate* unmanaged<ClapStream*, byte*, ulong, long>)&StreamRead };
            if (_state->Load(_plugin, &stream) == 0) return "the plugin rejected the saved state";
        }
        finally { handle.Free(); }
        RefreshValues();
        return null;
    }

    public override void Idle()
    {
        if (IsDisposed) return;
        if (Interlocked.Exchange(ref _callbackRequested, 0) != 0) _plugin->OnMainThread(_plugin);
        if (Interlocked.Exchange(ref _rescanParams, 0) != 0) ScanParams();
        if (Interlocked.Exchange(ref _latencyChanged, 0) != 0 && Active && _latency != null) Latency = (int)_latency->Get(_plugin);
        if (Interlocked.Exchange(ref _restartRequested, 0) != 0 && Active)
        {
            var rate = SampleRate;
            Deactivate();
            Activate(rate);
        }
        if (_window is not null)
        {
            var e = _window.Poll();
            if (e.Closed) CloseGui();
            else if (e.Resized && _gui != null && !_floating)
            {
                uint w = (uint)e.Width, h = (uint)e.Height;
                if (_gui->AdjustSize(_plugin, &w, &h) != 0 && _gui->SetSize(_plugin, w, h) != 0 && (w != e.Width || h != e.Height))
                    _window.Resize((int)w, (int)h);
            }
        }
        base.Idle();
    }

    // ---------------- editor ----------------

    public override string? OpenGui()
    {
        if (GuiOpen) { _window?.Raise(); return null; }
        if (_gui == null) return "this plugin has no editor";
        if (PluginWindow.Api is not { } api) return "plugin editors aren't supported on this system yet";
        var apiUtf8 = Utf8.Alloc(api);
        try
        {
            if (_gui->IsApiSupported(_plugin, apiUtf8, 0) != 0 && _gui->Create(_plugin, apiUtf8, 0) != 0)
            {
                _floating = false;
                _gui->SetScale(_plugin, 1.0);
                uint w = 640, h = 480;
                _gui->GetSize(_plugin, &w, &h);
                var window = PluginWindow.Create(Name, (int)w, (int)h, _gui->CanResize(_plugin) != 0, out var error);
                if (window is null) { _gui->Destroy(_plugin); return error; }
                var parent = new ClapWindow { Api = apiUtf8, Handle = window.Handle };
                if (_gui->SetParent(_plugin, &parent) == 0) { _gui->Destroy(_plugin); window.Dispose(); return "the editor didn't attach to its window"; }
                _window = window;
                window.Show();
                _gui->Show(_plugin);
            }
            else if (_gui->IsApiSupported(_plugin, apiUtf8, 1) != 0 && _gui->Create(_plugin, apiUtf8, 1) != 0)
            {
                _floating = true;
                var title = Utf8.Alloc(Name);
                _gui->SuggestTitle(_plugin, title);
                NativeMemory.Free(title);
                _gui->Show(_plugin);
            }
            else return "the editor couldn't be created";
        }
        finally { NativeMemory.Free(apiUtf8); }
        GuiOpen = true;
        return null;
    }

    public override void CloseGui()
    {
        if (!GuiOpen) return;
        GuiOpen = false;
        _gui->Hide(_plugin);
        _gui->Destroy(_plugin);
        _window?.Dispose();
        _window = null;
    }

    protected override void DoDestroy()
    {
        MainLoop.RemoveAll(this);
        if (_plugin != null) _plugin->Destroy(_plugin);
        _plugin = null;
        FreeHost();
        NativeMemory.Free(_process);
        NativeMemory.Free(_buffers);
        NativeMemory.Free(_channels);
        NativeMemory.Free(_events);
        NativeMemory.Free(_inEvents);
        NativeMemory.Free(_outEvents);
    }

    private void FreeHost()
    {
        NativeMemory.Free(_host);
        if (_self.IsAllocated) _self.Free();
    }

    // ---------------- host callbacks (any thread; never allocate on the audio thread) ----------------

    private static ClapPlugin? Self(ClapHost* host) => host == null ? null : GCHandle.FromIntPtr(host->HostData).Target as ClapPlugin;
    private static ClapPlugin? Self(void* ctx) => GCHandle.FromIntPtr((nint)ctx).Target as ClapPlugin;

    [UnmanagedCallersOnly]
    private static void* HostGetExtension(ClapHost* host, byte* id) => HostExtensions.Get(id);

    [UnmanagedCallersOnly]
    private static void HostRequestRestart(ClapHost* host)
    {
        if (Self(host) is { } p) Volatile.Write(ref p._restartRequested, 1);
    }

    [UnmanagedCallersOnly]
    private static void HostRequestProcess(ClapHost* host) { } // we always process

    [UnmanagedCallersOnly]
    private static void HostRequestCallback(ClapHost* host)
    {
        if (Self(host) is { } p) Volatile.Write(ref p._callbackRequested, 1);
    }

    [UnmanagedCallersOnly]
    private static uint InSize(ClapInputEvents* list) => Self(list->Ctx) is { } p ? p._eventCount : 0;

    [UnmanagedCallersOnly]
    private static ClapEventHeader* InGet(ClapInputEvents* list, uint index) =>
        Self(list->Ctx) is { } p && index < p._eventCount ? &p._events[index].Header : null;

    [UnmanagedCallersOnly]
    private static byte OutTryPush(ClapOutputEvents* list, ClapEventHeader* e)
    {
        if (Self(list->Ctx) is not { } p) return 0;
        if (e->SpaceId == 0 && e->Type == 5) p.PluginChangedParam(((ClapParamValueEvent*)e)->ParamId, ((ClapParamValueEvent*)e)->Value);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static long StreamWrite(ClapStream* stream, byte* buffer, ulong size)
    {
        if (GCHandle.FromIntPtr((nint)stream->Ctx).Target is not MemoryStream m) return -1;
        m.Write(new ReadOnlySpan<byte>(buffer, (int)Math.Min(size, int.MaxValue)));
        return (long)Math.Min(size, int.MaxValue);
    }

    [UnmanagedCallersOnly]
    private static long StreamRead(ClapStream* stream, byte* buffer, ulong size)
    {
        if (GCHandle.FromIntPtr((nint)stream->Ctx).Target is not MemoryStream m) return -1;
        return m.Read(new Span<byte>(buffer, (int)Math.Min(size, int.MaxValue)));
    }

    // Extension callbacks (see HostExtensions).
    internal static void Log(ClapHost* host, int severity, byte* message)
    {
        if (NativePlugins.IsAudioThread || severity < 2) return; // warnings and errors only, never from the audio thread
        if (Self(host) is { } p) NativeLog.Add($"{p.Name}: {Utf8.Read(message)}");
    }

    internal static void ParamsRescan(ClapHost* host, uint flags)
    {
        if (Self(host) is not { } p) return;
        if ((flags & (4 | 8)) != 0) Volatile.Write(ref p._rescanParams, 1);
        else if ((flags & 1) != 0) p.RefreshValues();
        p.MarkDirty();
    }

    internal static void ParamsRequestFlush(ClapHost* host)
    {
        if (Self(host) is { } p) p.FlushRequested = true;
    }

    internal static void LatencyChanged(ClapHost* host)
    {
        if (Self(host) is { } p) Volatile.Write(ref p._latencyChanged, 1);
    }

    internal static void StateMarkDirty(ClapHost* host) => Self(host)?.MarkDirty();

    internal static void AudioPortsRescan(ClapHost* host, uint flags)
    {
        if (Self(host) is { } p) Volatile.Write(ref p._restartRequested, 1);
    }

    internal static byte RegisterTimer(ClapHost* host, uint periodMs, uint* id)
    {
        if (Self(host) is not { } p) return 0;
        *id = MainLoop.AddTimer(p, periodMs, t => { if (p._timer != null && p._plugin != null) p._timer->OnTimer(p._plugin, t); });
        return 1;
    }

    internal static byte UnregisterTimer(ClapHost* host, uint id) => Self(host) is { } p && MainLoop.RemoveTimer(p, id) ? (byte)1 : (byte)0;

    internal static byte RegisterFd(ClapHost* host, int fd, uint flags)
    {
        if (Self(host) is not { } p) return 0;
        return MainLoop.AddFd(p, fd, (int)flags, (f, ev) => { if (p._fd != null && p._plugin != null) p._fd->OnFd(p._plugin, f, (uint)ev); }) ? (byte)1 : (byte)0;
    }

    internal static byte ModifyFd(ClapHost* host, int fd, uint flags) => Self(host) is { } p && MainLoop.ModifyFd(p, fd, (int)flags) ? (byte)1 : (byte)0;
    internal static byte UnregisterFd(ClapHost* host, int fd) => Self(host) is { } p && MainLoop.RemoveFd(p, fd) ? (byte)1 : (byte)0;

    internal static byte GuiRequestResize(ClapHost* host, uint width, uint height)
    {
        if (Self(host) is not { _window: { } window }) return 0;
        window.Resize((int)width, (int)height);
        return 1;
    }

    internal static void GuiClosed(ClapHost* host, byte wasDestroyed)
    {
        if (Self(host) is not { } p) return;
        p.GuiOpen = false; // a floating editor the user closed
        if (wasDestroyed == 0 && p._gui != null) p._gui->Destroy(p._plugin);
    }

    // Test hook: the raw plugin pointer.
    internal nint RawPlugin => (nint)_plugin;
}

/// <summary>The host extension tables plugins query (shared by all instances, allocated once).</summary>
internal static unsafe class HostExtensions
{
    private static readonly (nint Id, nint Table)[] Tables = Build();

    public static void* Get(byte* id)
    {
        if (id == null) return null;
        var name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(id);
        foreach (var (key, table) in Tables)
            if (name.SequenceEqual(MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)key))) return (void*)table;
        return null;
    }

    private static (nint, nint)[] Build()
    {
        static nint Table(params nint[] fns)
        {
            var t = (nint*)NativeMemory.AllocZeroed((nuint)fns.Length, (nuint)sizeof(nint));
            for (var i = 0; i < fns.Length; i++) t[i] = fns[i];
            return (nint)t;
        }
        return
        [
            ((nint)Utf8.Alloc("clap.log"), Table((nint)(delegate* unmanaged<ClapHost*, int, byte*, void>)&Log)),
            ((nint)Utf8.Alloc("clap.thread-check"), Table((nint)(delegate* unmanaged<ClapHost*, byte>)&IsMainThread, (nint)(delegate* unmanaged<ClapHost*, byte>)&IsAudioThread)),
            ((nint)Utf8.Alloc("clap.params"), Table((nint)(delegate* unmanaged<ClapHost*, uint, void>)&ParamsRescan, (nint)(delegate* unmanaged<ClapHost*, uint, uint, void>)&ParamsClear, (nint)(delegate* unmanaged<ClapHost*, void>)&ParamsRequestFlush)),
            ((nint)Utf8.Alloc("clap.latency"), Table((nint)(delegate* unmanaged<ClapHost*, void>)&LatencyChanged)),
            ((nint)Utf8.Alloc("clap.state"), Table((nint)(delegate* unmanaged<ClapHost*, void>)&StateMarkDirty)),
            ((nint)Utf8.Alloc("clap.audio-ports"), Table((nint)(delegate* unmanaged<ClapHost*, uint, byte>)&PortsFlagSupported, (nint)(delegate* unmanaged<ClapHost*, uint, void>)&PortsRescan)),
            ((nint)Utf8.Alloc("clap.timer-support"), Table((nint)(delegate* unmanaged<ClapHost*, uint, uint*, byte>)&RegisterTimer, (nint)(delegate* unmanaged<ClapHost*, uint, byte>)&UnregisterTimer)),
            ((nint)Utf8.Alloc("clap.posix-fd-support"), Table((nint)(delegate* unmanaged<ClapHost*, int, uint, byte>)&RegisterFd, (nint)(delegate* unmanaged<ClapHost*, int, uint, byte>)&ModifyFd, (nint)(delegate* unmanaged<ClapHost*, int, byte>)&UnregisterFd)),
            ((nint)Utf8.Alloc("clap.gui"), Table((nint)(delegate* unmanaged<ClapHost*, void>)&GuiHintsChanged, (nint)(delegate* unmanaged<ClapHost*, uint, uint, byte>)&GuiRequestResize, (nint)(delegate* unmanaged<ClapHost*, byte>)&GuiRequestShow, (nint)(delegate* unmanaged<ClapHost*, byte>)&GuiRequestHide, (nint)(delegate* unmanaged<ClapHost*, byte, void>)&GuiClosed)),
        ];
    }

    [UnmanagedCallersOnly] private static void Log(ClapHost* h, int severity, byte* msg) { try { ClapPlugin.Log(h, severity, msg); } catch { } }
    [UnmanagedCallersOnly] private static byte IsMainThread(ClapHost* h) => NativePlugins.IsMainThread ? (byte)1 : (byte)0;
    [UnmanagedCallersOnly] private static byte IsAudioThread(ClapHost* h) => NativePlugins.IsAudioThread ? (byte)1 : (byte)0;
    [UnmanagedCallersOnly] private static void ParamsRescan(ClapHost* h, uint flags) => ClapPlugin.ParamsRescan(h, flags);
    [UnmanagedCallersOnly] private static void ParamsClear(ClapHost* h, uint id, uint flags) { }
    [UnmanagedCallersOnly] private static void ParamsRequestFlush(ClapHost* h) => ClapPlugin.ParamsRequestFlush(h);
    [UnmanagedCallersOnly] private static void LatencyChanged(ClapHost* h) => ClapPlugin.LatencyChanged(h);
    [UnmanagedCallersOnly] private static void StateMarkDirty(ClapHost* h) => ClapPlugin.StateMarkDirty(h);
    [UnmanagedCallersOnly] private static byte PortsFlagSupported(ClapHost* h, uint flag) => 1;
    [UnmanagedCallersOnly] private static void PortsRescan(ClapHost* h, uint flags) => ClapPlugin.AudioPortsRescan(h, flags);
    [UnmanagedCallersOnly] private static byte RegisterTimer(ClapHost* h, uint period, uint* id) { try { return ClapPlugin.RegisterTimer(h, period, id); } catch { return 0; } }
    [UnmanagedCallersOnly] private static byte UnregisterTimer(ClapHost* h, uint id) { try { return ClapPlugin.UnregisterTimer(h, id); } catch { return 0; } }
    [UnmanagedCallersOnly] private static byte RegisterFd(ClapHost* h, int fd, uint flags) { try { return ClapPlugin.RegisterFd(h, fd, flags); } catch { return 0; } }
    [UnmanagedCallersOnly] private static byte ModifyFd(ClapHost* h, int fd, uint flags) { try { return ClapPlugin.ModifyFd(h, fd, flags); } catch { return 0; } }
    [UnmanagedCallersOnly] private static byte UnregisterFd(ClapHost* h, int fd) { try { return ClapPlugin.UnregisterFd(h, fd); } catch { return 0; } }
    [UnmanagedCallersOnly] private static void GuiHintsChanged(ClapHost* h) { }
    [UnmanagedCallersOnly] private static byte GuiRequestResize(ClapHost* h, uint w, uint hh) { try { return ClapPlugin.GuiRequestResize(h, w, hh); } catch { return 0; } }
    [UnmanagedCallersOnly] private static byte GuiRequestShow(ClapHost* h) => 1;
    [UnmanagedCallersOnly] private static byte GuiRequestHide(ClapHost* h) => 1;
    [UnmanagedCallersOnly] private static void GuiClosed(ClapHost* h, byte destroyed) { try { ClapPlugin.GuiClosed(h, destroyed); } catch { } }
}

internal static unsafe class HostStrings
{
    public static readonly byte* Name = Utf8.Alloc("Fretbuzz");
    public static readonly byte* Vendor = Utf8.Alloc("Fretbuzz");
    public static readonly byte* Url = Utf8.Alloc("https://codeberg.org/fretbuzz");
    public static readonly byte* Version = Utf8.Alloc("0.6");
}

/// <summary>Messages plugins logged (warnings and errors), for the UI. Control thread.</summary>
public static class NativeLog
{
    private static readonly Queue<string> Lines = new();
    public static void Add(string line)
    {
        lock (Lines)
        {
            Lines.Enqueue(line);
            while (Lines.Count > 50) Lines.Dequeue();
        }
    }
    public static string[] Take()
    {
        lock (Lines)
        {
            var all = Lines.ToArray();
            Lines.Clear();
            return all;
        }
    }
}

internal static unsafe class Utf8
{
    public static byte* Alloc(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        var p = (byte*)NativeMemory.Alloc((nuint)bytes.Length + 1);
        bytes.AsSpan().CopyTo(new Span<byte>(p, bytes.Length));
        p[bytes.Length] = 0;
        return p;
    }

    public static string Read(byte* p) => p == null ? "" : Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(p));

    public static string Read(byte* p, int capacity)
    {
        var span = new ReadOnlySpan<byte>(p, capacity);
        var end = span.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? span : span[..end]);
    }
}
