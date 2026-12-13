using System.Runtime.InteropServices;

namespace RiffRind.Audio.Engine;

/// <summary>Futex-style wait/wake on an int in memory shared by the two runtimes of this process.</summary>
public static unsafe class Futex
{
    [DllImport("libc", EntryPoint = "syscall")]
    private static extern long Syscall(long number, int* address, int op, int value, Timespec* timeout, nint address2, int value3);

    [DllImport("api-ms-win-core-synch-l1-2-0.dll")]
    private static extern int WaitOnAddress(void* address, void* compare, nint size, uint milliseconds);

    [DllImport("api-ms-win-core-synch-l1-2-0.dll")]
    private static extern void WakeByAddressAll(void* address);

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec { public long Seconds, Nanoseconds; }

    private const int FutexWaitPrivate = 128, FutexWakePrivate = 129;
    private static readonly long SysFutex = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 98 : 202;

    /// <summary>Wakes every waiter on <paramref name="address"/>. Doesn't block (fine on the audio thread).</summary>
    public static void Wake(int* address)
    {
        if (OperatingSystem.IsLinux()) Syscall(SysFutex, address, FutexWakePrivate, int.MaxValue, null, 0, 0);
        else if (OperatingSystem.IsWindows()) WakeByAddressAll(address);
    }

    /// <summary>Sleeps while <c>*address == expected</c>, at most <paramref name="timeoutMs"/>. Spurious wakes happen.</summary>
    public static void Wait(int* address, int expected, int timeoutMs)
    {
        if (OperatingSystem.IsLinux())
        {
            var ts = new Timespec { Seconds = timeoutMs / 1000, Nanoseconds = timeoutMs % 1000 * 1_000_000L };
            Syscall(SysFutex, address, FutexWaitPrivate, expected, &ts, 0, 0);
        }
        else if (OperatingSystem.IsWindows())
        {
            _ = WaitOnAddress(address, &expected, sizeof(int), (uint)timeoutMs);
        }
        else
        {
            Thread.Sleep(1); // macOS: stub (polling)
        }
    }
}
