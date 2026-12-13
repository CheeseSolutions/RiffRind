using System.Collections.Concurrent;
using static RiffRind.Audio.Devices.Windows.Win32;

namespace RiffRind.Audio.Devices.Windows;

/// <summary>
/// A single-threaded COM apartment with a message pump. ASIO drivers are apartment-threaded and have no proxies,
/// so every call into a driver (except from its own callbacks) must come from the thread that created it, and
/// some drivers rely on window messages being dispatched there.
/// </summary>
internal sealed unsafe class StaThread : IDisposable
{
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly nint _wake = CreateEvent();
    private volatile bool _stop;

    public StaThread(string name)
    {
        _thread = new Thread(Main) { Name = name, IsBackground = true };
        if (OperatingSystem.IsWindows()) _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public T Invoke<T>(Func<T> work)
    {
        if (Thread.CurrentThread == _thread) return work();
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Enqueue(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception e) { done.SetException(e); }
        });
        _ = SetEvent(_wake);
        return done.Task.GetAwaiter().GetResult();
    }

    public void Invoke(Action work) => Invoke(() => { work(); return true; });

    private void Main()
    {
        var hr = CoInitializeEx(0, COINIT_APARTMENTTHREADED);
        var msg = stackalloc byte[64]; // MSG is 48 bytes on x64
        var wake = _wake;
        try
        {
            while (!_stop)
            {
                _ = MsgWaitForMultipleObjectsEx(1, &wake, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
                while (_queue.TryDequeue(out var work)) work();
                while (PeekMessageW(msg, 0, 0, 0, PM_REMOVE) != 0)
                {
                    _ = TranslateMessage(msg);
                    DispatchMessageW(msg);
                }
            }
        }
        finally
        {
            if (hr >= 0) CoUninitialize();
        }
    }

    public void Dispose()
    {
        _stop = true;
        _ = SetEvent(_wake);
        _thread.Join();
        _ = CloseHandle(_wake);
    }
}
