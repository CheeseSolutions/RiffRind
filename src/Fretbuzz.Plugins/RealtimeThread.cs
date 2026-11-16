using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fretbuzz.Plugins;

/// <summary>Gives the calling thread real-time scheduling, like the audio backends' own threads have.</summary>
internal static partial class RealtimeThread
{
    [LibraryImport("libc", SetLastError = true)]
    private static partial int gettid();

    [LibraryImport("libc", SetLastError = true)]
    private static partial int sched_setscheduler(int pid, int policy, ref int priority);

    [StructLayout(LayoutKind.Sequential)]
    private struct RLimit { public ulong Current, Max; }

    [LibraryImport("libc", SetLastError = true)]
    private static partial int getrlimit(int resource, out RLimit limit);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int setrlimit(int resource, in RLimit limit);

    [LibraryImport("avrt.dll", EntryPoint = "AvSetMmThreadCharacteristicsW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint AvSetMmThreadCharacteristics(string task, ref uint taskIndex);

    private const int SchedFifo = 1, SchedResetOnFork = 0x40000000, RlimitRttime = 15;

    /// <summary>Returns null on success, or why it didn't work (the thread then keeps normal priority).</summary>
    public static string? TryPromote(int priority = 20)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                uint index = 0;
                return AvSetMmThreadCharacteristics("Pro Audio", ref index) != 0 ? null : "MMCSS \"Pro Audio\" refused";
            }
            if (!OperatingSystem.IsLinux()) return "real-time scheduling isn't implemented on this OS";

            var tid = gettid();
            var prio = priority;
            if (sched_setscheduler(tid, SchedFifo | SchedResetOnFork, ref prio) == 0) return null;

            // No RLIMIT_RTPRIO: ask rtkit, like PipeWire does. rtkit requires RLIMIT_RTTIME to be set (≤ its maximum).
            if (getrlimit(RlimitRttime, out var limit) == 0 && limit.Max > 200_000)
                setrlimit(RlimitRttime, new RLimit { Current = 200_000, Max = 200_000 });
            using var busctl = Process.Start(new ProcessStartInfo("busctl",
                ["call", "--system", "org.freedesktop.RealtimeKit1", "/org/freedesktop/RealtimeKit1", "org.freedesktop.RealtimeKit1",
                 "MakeThreadRealtimeWithPID", "ttu", Environment.ProcessId.ToString(), tid.ToString(), priority.ToString()])
            { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false });
            if (busctl is null) return "busctl not found";
            var error = busctl.StandardError.ReadToEnd();
            busctl.WaitForExit(3000);
            return busctl.ExitCode == 0 ? null : $"rtkit refused: {error.Trim()}";
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return e.Message;
        }
    }
}
