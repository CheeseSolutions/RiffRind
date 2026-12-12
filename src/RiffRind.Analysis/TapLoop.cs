using RiffRind.Audio.Engine;

namespace RiffRind.Analysis;

/// <summary>Samples read from a tap, handed to its consumer.</summary>
internal delegate void TapChunk(ReadOnlySpan<float> samples);

/// <summary>
/// The loop every tap consumer (tuner, detector, recorder) runs on a thread of its own, never the audio thread:
/// read what the tap holds, hand it on, sleep a little when there is nothing. One per consumer; one thread reads the tap.
/// </summary>
internal sealed class TapLoop
{
    private Thread? _thread;
    private volatile bool _stop;

    public bool Running => _thread is not null;

    /// <summary>What the loop does: everything but <see cref="OnChunk"/> is optional.</summary>
    public sealed class Work
    {
        public required string Name { get; init; }
        public ThreadPriority Priority { get; init; } = ThreadPriority.Normal;
        public required NativeFloatRing Tap { get; init; }
        /// <summary>Read into this; its length is the most read at once (a multiple of the tap's channels).</summary>
        public required float[] Chunk { get; init; }
        /// <summary>Only read once the tap holds this many samples.</summary>
        public int MinSamples { get; init; } = 1;
        public int IdleMs { get; init; } = 2;
        /// <summary>Read what the tap still holds after <see cref="Stop"/> was asked for (a recorder's last frames).</summary>
        public bool DrainOnStop { get; init; }
        public required TapChunk OnChunk { get; init; }
        /// <summary>Before every read, data or not (commands from other threads, skipping ahead).</summary>
        public Action? BeforeRead { get; init; }
        /// <summary>When there was nothing to read, before sleeping (a writer flushes now and then).</summary>
        public Action? OnIdle { get; init; }
        /// <summary>On the loop's thread once it ends.</summary>
        public Action? OnEnd { get; init; }
    }

    public void Start(Work work)
    {
        if (_thread is not null) throw new InvalidOperationException("the loop is running");
        _stop = false;
        _thread = new Thread(() => Run(work)) { IsBackground = true, Name = work.Name, Priority = work.Priority };
        _thread.Start();
    }

    /// <summary>Ends the loop and waits for it (after <see cref="Work.DrainOnStop"/>'s last read and <see cref="Work.OnEnd"/>).</summary>
    public void Stop()
    {
        if (_thread is null) return;
        _stop = true;
        _thread.Join();
        _thread = null;
    }

    private void Run(Work w)
    {
        try
        {
            while (true)
            {
                var stopping = _stop;
                if (stopping && !w.DrainOnStop) break;
                w.BeforeRead?.Invoke();
                var n = w.Tap.Count >= w.MinSamples ? w.Tap.Read(w.Chunk) : 0;
                if (n > 0)
                {
                    w.OnChunk(w.Chunk.AsSpan(0, n));
                    continue;
                }
                if (stopping) break;
                w.OnIdle?.Invoke();
                Thread.Sleep(w.IdleMs);
            }
        }
        finally { w.OnEnd?.Invoke(); }
    }
}
