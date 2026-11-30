using System.Runtime.InteropServices;

namespace Fretbuzz.Audio.Engine.Core;

/// <summary>
/// Engine side: the bridges of plugin blocks, the worker signal and the inline callback. Bridges are created and
/// destroyed by the host on control threads; the audio thread only reads the table.
/// </summary>
public static unsafe class PluginBridges
{
    public const int MaxBridges = EngineAbi.MaxBridges;
    private static readonly nint[] Table = new nint[MaxBridges];
    private static readonly Lock TableLock = new();

    /// <summary>The worker's wake word (one for all bridges).</summary>
    public static readonly BridgeSignal* Signal = (BridgeSignal*)NativeMemory.AllocZeroed((nuint)sizeof(BridgeSignal));

    /// <summary>Inline plugins: <c>int callback(bridge, left, right (null: mono), frames)</c>, 0 on success. Host-provided.</summary>
    private static nint _callback;

    public static void SetCallback(nint callback) => Volatile.Write(ref _callback, callback);
    internal static delegate* unmanaged<int, float*, float*, int, int> Callback =>
        (delegate* unmanaged<int, float*, float*, int, int>)Volatile.Read(ref _callback);

    /// <summary>Returns a new bridge's id, or -1 when all are in use.</summary>
    public static int Create()
    {
        lock (TableLock)
        {
            var id = Array.IndexOf(Table, (nint)0);
            if (id < 0) return -1;
            Volatile.Write(ref Table[id], PluginBridge.Allocate().Pointer);
            return id;
        }
    }

    public static PluginBridge Get(int id) => (uint)id < MaxBridges ? new PluginBridge(Volatile.Read(ref Table[id])) : default;

    /// <summary>Frees a bridge. Remove its block from every chain first; waits until no callback can still use it.</summary>
    public static void Destroy(int id)
    {
        if ((uint)id >= MaxBridges) return;
        lock (TableLock)
        {
            var p = Table[id];
            if (p == 0) return;
            Volatile.Write(ref Table[id], 0);
            EngineCore.WaitForCallbackBoundary();
            new PluginBridge(p).Free();
        }
    }

    internal static void Wake()
    {
        var s = Signal;
        Interlocked.Increment(ref s->Counter);
        if (Volatile.Read(ref s->Waiting) != 0) Futex.Wake(&s->Counter);
    }
}
