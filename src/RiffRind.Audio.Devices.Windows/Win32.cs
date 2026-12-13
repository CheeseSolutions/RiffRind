using System.Runtime.InteropServices;

namespace RiffRind.Audio.Devices.Windows;

/// <summary>The few Win32 functions the backends need. Blittable signatures only (no marshalling, AOT-safe).</summary>
internal static unsafe partial class Win32
{
#pragma warning disable IDE1006 // the Win32 names, as the Windows headers spell them
    public const int S_OK = 0, S_FALSE = 1;
#pragma warning restore IDE1006
    public const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);
    public const uint COINIT_MULTITHREADED = 0, COINIT_APARTMENTTHREADED = 2;
    public const uint CLSCTX_INPROC_SERVER = 1, CLSCTX_ALL = 0x17;
    public const uint WAIT_OBJECT_0 = 0, WAIT_TIMEOUT = 0x102, INFINITE = 0xFFFFFFFF;
    public const uint QS_ALLINPUT = 0x04FF, MWMO_INPUTAVAILABLE = 4, PM_REMOVE = 1;

    [LibraryImport("ole32")] public static partial int CoInitializeEx(nint reserved, uint coinit);
    [LibraryImport("ole32")] public static partial void CoUninitialize();
    [LibraryImport("ole32")] public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);
    [LibraryImport("ole32")] public static partial void CoTaskMemFree(nint p);
    [LibraryImport("ole32")] public static partial int PropVariantClear(void* pv);
    [LibraryImport("ole32")] public static partial int CLSIDFromString(char* text, Guid* clsid);

    [LibraryImport("kernel32")] public static partial nint CreateEventW(nint attributes, int manualReset, int initialState, char* name);
    [LibraryImport("kernel32")] public static partial int SetEvent(nint handle);
    [LibraryImport("kernel32")] public static partial uint WaitForSingleObject(nint handle, uint milliseconds);
    [LibraryImport("kernel32")] public static partial int CloseHandle(nint handle);

    [LibraryImport("avrt")] public static partial nint AvSetMmThreadCharacteristicsW(char* task, uint* taskIndex);
    [LibraryImport("avrt")] public static partial int AvRevertMmThreadCharacteristics(nint handle);

    [LibraryImport("user32")] public static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint milliseconds, uint wakeMask, uint flags);
    [LibraryImport("user32")] public static partial int PeekMessageW(void* msg, nint hwnd, uint min, uint max, uint remove);
    [LibraryImport("user32")] public static partial int TranslateMessage(void* msg);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(void* msg);

    public static uint Release(nint unknown) => unknown == 0 ? 0 : ((delegate* unmanaged<nint, uint>)Vt(unknown)[2])(unknown);

    /// <summary>The vtable of a COM object.</summary>
    public static void** Vt(nint unknown) => *(void***)unknown;

    public static nint CreateEvent() => CreateEventW(0, 0, 0, null);

    /// <summary>Registers the thread with MMCSS "Pro Audio" (falls back to a high thread priority).</summary>
    public static nint BoostThread()
    {
        uint index = 0;
        nint handle;
        fixed (char* task = "Pro Audio") handle = AvSetMmThreadCharacteristicsW(task, &index);
        if (handle == 0) Thread.CurrentThread.Priority = ThreadPriority.Highest;
        return handle;
    }

    public static void UnboostThread(nint handle)
    {
        if (handle != 0) _ = AvRevertMmThreadCharacteristics(handle);
    }

    public static string Hr(int hr) => $"0x{hr:X8}";
}
