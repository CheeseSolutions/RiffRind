using System.Runtime.InteropServices;
using S1.Engine;

namespace S1.GcStress;

internal interface IEngineHost : IDisposable
{
    string Name { get; }
    bool Start(int frames, int work, float gain, string inPattern, string outPattern);
    bool Recording { set; }
    EngineStats Stats();
}

/// <summary>Option A: the engine runs in this process's CoreCLR runtime and shares its GC.</summary>
internal sealed class ManagedEngineHost : IEngineHost
{
    public string Name => "managed (option A)";
    public bool Start(int frames, int work, float gain, string inPattern, string outPattern)
    {
        var ok = Engine.Engine.Start(frames, work, gain, inPattern, outPattern);
        Console.WriteLine(ok ? Engine.Engine.Connections : Engine.Engine.LastError);
        return ok;
    }
    public bool Recording { set => Engine.Engine.Recording = value; }
    public EngineStats Stats() => Engine.Engine.Capture();
    public void Dispose() => Engine.Engine.Stop();
}

/// <summary>Option B: the engine lives in an isolated NativeAOT library with its own runtime and GC.</summary>
internal sealed unsafe class NativeEngineHost : IEngineHost
{
    private readonly nint _lib;
    private readonly delegate* unmanaged<int, int, float, byte*, byte*, int> _start;
    private readonly delegate* unmanaged<int, void> _setRecording;
    private readonly delegate* unmanaged<EngineStats*, void> _stats;
    private readonly delegate* unmanaged<void> _stop;

    public NativeEngineHost(string path)
    {
        _lib = NativeLibrary.Load(path);
        _start = (delegate* unmanaged<int, int, float, byte*, byte*, int>)NativeLibrary.GetExport(_lib, "fb_start");
        _setRecording = (delegate* unmanaged<int, void>)NativeLibrary.GetExport(_lib, "fb_set_recording");
        _stats = (delegate* unmanaged<EngineStats*, void>)NativeLibrary.GetExport(_lib, "fb_stats");
        _stop = (delegate* unmanaged<void>)NativeLibrary.GetExport(_lib, "fb_stop");
        Name = $"NativeAOT (option B): {path}";
    }

    public string Name { get; }

    public bool Start(int frames, int work, float gain, string inPattern, string outPattern)
    {
        var inp = Marshal.StringToCoTaskMemUTF8(inPattern);
        var outp = Marshal.StringToCoTaskMemUTF8(outPattern);
        try { return _start(frames, work, gain, (byte*)inp, (byte*)outp) == 0; }
        finally { Marshal.FreeCoTaskMem(inp); Marshal.FreeCoTaskMem(outp); }
    }

    public bool Recording { set => _setRecording(value ? 1 : 0); }

    public EngineStats Stats()
    {
        EngineStats s;
        _stats(&s);
        return s;
    }

    public void Dispose() => _stop();
}
