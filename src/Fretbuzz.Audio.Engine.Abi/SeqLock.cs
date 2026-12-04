using System.Runtime.CompilerServices;

namespace Fretbuzz.Audio.Engine;

/// <summary>
/// A sequence lock over a counter in shared memory: one writer (the audio thread, which never waits) publishes a
/// few fields that belong together, and readers get them consistent by reading again when the counter moved. The
/// counter is odd while the writer is in between.
/// </summary>
public static class SeqLock
{
    /// <summary>Writer: once before writing the fields and once after.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Turn(ref long sequence) => Volatile.Write(ref sequence, sequence + 1);

    /// <summary>Reader: waits out a write in progress; the stamp to hand to <see cref="Same"/> once the fields are read.</summary>
    public static long Begin(ref long sequence)
    {
        while (true)
        {
            var stamp = Volatile.Read(ref sequence);
            if ((stamp & 1) == 0) return stamp;
            Thread.SpinWait(4);
        }
    }

    /// <summary>Reader: nothing was written since <see cref="Begin"/> gave <paramref name="stamp"/> (else read again).</summary>
    public static bool Same(ref long sequence, long stamp) => Volatile.Read(ref sequence) == stamp;
}
