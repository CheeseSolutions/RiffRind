using System.Runtime.InteropServices;

namespace S2.Backends;

/// <summary>miniaudio duplex device through the C shim in spikes/native (PulseAudio, ALSA or JACK backend).</summary>
internal sealed unsafe class MiniaudioBackend(int backend) : IBackend
{
    private static readonly string[] Names = ["PulseAudio", "ALSA", "JACK"];
    private nint _lib;
    private delegate* unmanaged<byte*, int, int> _info;
    private delegate* unmanaged<void> _stop;

    public string Name => $"miniaudio 0.11.22, {Names[backend]} backend";

    public bool Start(BackendOptions o)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../native/build/libfbma.so"));
        _lib = NativeLibrary.Load(path);
        var start = (delegate* unmanaged<int, uint, uint, byte*, byte*, delegate* unmanaged<float*, float*, uint, void>, int>)
            NativeLibrary.GetExport(_lib, "fbma_start");
        _info = (delegate* unmanaged<byte*, int, int>)NativeLibrary.GetExport(_lib, "fbma_info");
        _stop = (delegate* unmanaged<void>)NativeLibrary.GetExport(_lib, "fbma_stop");

        var cap = Marshal.StringToCoTaskMemUTF8(o.MaCapture);
        var play = Marshal.StringToCoTaskMemUTF8(o.MaPlayback);
        try
        {
            var rc = start(backend, (uint)o.Frames, (uint)o.Periods, (byte*)cap, (byte*)play, &Process);
            if (rc != 0) Console.Error.WriteLine($"fbma_start: {rc}");
            return rc == 0;
        }
        finally { Marshal.FreeCoTaskMem(cap); Marshal.FreeCoTaskMem(play); }
    }

    public string LatencyReport()
    {
        var buf = stackalloc byte[1024];
        _info(buf, 1024);
        return Marshal.PtrToStringUTF8((nint)buf) ?? "";
    }

    public void Dispose()
    {
        if (_lib == 0) return;
        _stop();
        _lib = 0;
    }

    [UnmanagedCallersOnly]
    private static void Process(float* input, float* output, uint frames) =>
        ProbeDsp.Process(input, output, null, (int)frames, cycleStartUs: 0, periodUs: frames * 1e6 / 48000);
}
