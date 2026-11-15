using System.Runtime;

namespace S1.GcStress;

/// <summary>Things a UI/game thread might do to the GC, turned up to eleven.</summary>
internal sealed class Stress(int allocThreads, int heapMb, bool forceGc, int gameAllocMbPerSec = 0)
{
    private volatile bool _stop;
    private readonly List<Thread> _threads = [];
    private Node? _bigHeap; // kept alive to make gen2 marking expensive
    public long Allocated;

    private sealed class Node
    {
        public Node? Next;
        public object? Payload;
        public readonly long[] Data = new long[8];
    }

    public void Start()
    {
        if (heapMb > 0)
        {
            // Roughly 100 bytes per node + payload; build a long linked graph with many references.
            var nodes = heapMb * 1024L * 1024 / 160;
            Node? head = null;
            for (long i = 0; i < nodes; i++)
                head = new Node { Next = head, Payload = (i % 4 == 0) ? new object() : null };
            _bigHeap = head;
        }

        for (var t = 0; t < allocThreads; t++)
            _threads.Add(Spawn($"alloc-{t}", AllocLoop));
        if (forceGc)
            _threads.Add(Spawn("force-gc", ForceGcLoop));
        if (gameAllocMbPerSec > 0)
            _threads.Add(Spawn("game-alloc", GameAllocLoop));
    }

    public void Stop()
    {
        _stop = true;
        foreach (var t in _threads) t.Join();
        GC.KeepAlive(_bigHeap);
    }

    private static Thread Spawn(string name, ThreadStart body)
    {
        var t = new Thread(body) { Name = name, IsBackground = true };
        t.Start();
        return t;
    }

    private void AllocLoop()
    {
        // A sliding window of live objects so that some survive gen0 and get promoted.
        var window = new object?[50_000];
        var rng = new Random(Environment.CurrentManagedThreadId);
        long i = 0;
        while (!_stop)
        {
            var r = rng.Next(1000);
            object o = r switch
            {
                < 700 => new byte[rng.Next(16, 256)],
                < 950 => new string('x', rng.Next(8, 128)),
                < 998 => new int[rng.Next(256, 4096)],
                _ => new byte[rng.Next(90_000, 400_000)], // LOH
            };
            window[i++ % window.Length] = o;
            if ((i & 0xFFF) == 0) Interlocked.Add(ref Allocated, 0x1000);
        }
    }

    /// <summary>
    /// A "sloppy game/UI thread": small objects only (no LOH), rate-limited, with a share kept alive for
    /// about a second (UI state, events, strings) so some of it survives gen0.
    /// </summary>
    private void GameAllocLoop()
    {
        var window = new object?[20_000];
        var rng = new Random(42);
        var bytesPerMs = gameAllocMbPerSec * 1024L * 1024 / 1000;
        long i = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long budget = 0, pacedMs = 0;
        while (!_stop)
        {
            budget += bytesPerMs;
            while (budget > 0)
            {
                var size = rng.Next(16, 512);
                object o = (i % 3) switch
                {
                    0 => new byte[size],
                    1 => new string('x', size / 2),
                    _ => new List<int>(size / 8) { 1, 2, 3 },
                };
                if (rng.Next(10) == 0) window[i % window.Length] = o;
                budget -= size + 32;
                i++;
            }
            Interlocked.Add(ref Allocated, bytesPerMs);
            // Advance in 1 ms steps; sleep if we're ahead of the wall clock.
            pacedMs++;
            var aheadMs = pacedMs - clock.ElapsedMilliseconds;
            if (aheadMs > 0) Thread.Sleep((int)aheadMs);
        }
    }

    private void ForceGcLoop()
    {
        var tick = 0;
        while (!_stop)
        {
            Thread.Sleep(50);
            tick++;
            if (tick % 100 == 0) GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            else if (tick % 10 == 0) GC.Collect(1, GCCollectionMode.Forced, blocking: true);
            else GC.Collect(0, GCCollectionMode.Forced, blocking: true);
        }
    }
}
