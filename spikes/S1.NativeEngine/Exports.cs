using System.Runtime.InteropServices;
using S1.Engine;

namespace S1.NativeEngine;

/// <summary>C ABI of the isolated engine. The host loads this .so and never shares a GC with it.</summary>
public static unsafe class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "fb_start")]
    public static int Start(int frames, int work, float gain, byte* inPattern, byte* outPattern) =>
        Engine.Engine.Start(frames, work, gain,
            Marshal.PtrToStringUTF8((nint)inPattern) ?? "", Marshal.PtrToStringUTF8((nint)outPattern) ?? "") ? 0 : -1;

    [UnmanagedCallersOnly(EntryPoint = "fb_set_recording")]
    public static void SetRecording(int on) => Engine.Engine.Recording = on != 0;

    [UnmanagedCallersOnly(EntryPoint = "fb_stats")]
    public static void Stats(EngineStats* stats) => *stats = Engine.Engine.Capture();

    [UnmanagedCallersOnly(EntryPoint = "fb_stop")]
    public static void Stop() => Engine.Engine.Stop();
}
