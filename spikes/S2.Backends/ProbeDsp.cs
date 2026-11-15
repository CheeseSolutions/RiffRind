using System.Diagnostics;
using Fretbuzz.Audio;

namespace S2.Backends;

/// <summary>
/// Backend-independent, allocation-free processing shared by all probes:
/// pass-through, or an acoustic loopback meter that plays a short tone burst and times when the
/// microphone hears it (speaker → air → mic → back into the same duplex callback). The delay in
/// frames between writing the burst and reading it back is the true round trip of this backend,
/// plus ~2.9 ms per metre of speaker–mic distance.
/// </summary>
internal static unsafe class ProbeDsp
{
    public static bool Loopback;
    public static float Gain = 1f;
    public static float ClickAmplitude = 0.3f;
    public static int SampleRate = 48000;

    // Timing statistics (audio thread writes, others read approximately).
    public static readonly TimingHistogram EndOffset = new(bucketMicros: 10, bucketCount: 5000);
    public static readonly TimingHistogram Duration = new(bucketMicros: 5, bucketCount: 4000);
    public static readonly TimingHistogram Interval = new(bucketMicros: 10, bucketCount: 5000);
    public static long Cycles, Xruns, Late, LastFrames;
    public static double LastPeriodUs;
    public static volatile bool Recording;

    // Loopback results: delay in frames for each detected burst.
    public static readonly long[] Delays = new long[100_000];
    public static int DelayCount;
    public static int Misses;

    private const int BurstLength = 96;       // 2 ms
    private const double BurstHz = 2000;
    private static readonly float[] Burst = MakeBurst();
    private const int ScratchFrames = 8192;
    private static readonly float* Scratch = (float*)System.Runtime.InteropServices.NativeMemory.AllocZeroed(ScratchFrames * sizeof(float));
    private static long _frame;
    private static long _emittedAt = -1;
    private static long _nextClick = 48000;
    private static double _noisePower = 1e-6;
    private static long _prevEntryTicks;
    private static readonly double TicksToUs = 1e6 / Stopwatch.Frequency;

    private static float[] MakeBurst()
    {
        var b = new float[BurstLength];
        for (var i = 0; i < b.Length; i++)
        {
            var w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (b.Length - 1)); // Hann
            b[i] = (float)(w * Math.Sin(2 * Math.PI * BurstHz * i / 48000));
        }
        return b;
    }

    /// <param name="cycleStartUs">Monotonic µs at which the graph cycle started, or 0 when the backend doesn't say.</param>
    public static void Process(float* input, float* outL, float* outR, int frames, long cycleStartUs, double periodUs)
    {
        var entry = Stopwatch.GetTimestamp();
        // Unlinked PipeWire ports have no buffer; process into scratch memory instead.
        if (outL == null) outL = Scratch;
        if (frames > ScratchFrames) frames = ScratchFrames;
        if (Loopback) RunLoopback(input, outL, frames);
        else
        {
            var g = Gain;
            for (var i = 0; i < frames; i++) outL[i] = input != null ? input[i] * g : 0f;
        }
        if (outR != null) new ReadOnlySpan<float>(outL, frames).CopyTo(new Span<float>(outR, frames));
        _frame += frames;

        var exit = Stopwatch.GetTimestamp();
        if (Recording)
        {
            Duration.Record((long)((exit - entry) * TicksToUs));
            if (cycleStartUs != 0)
            {
                var end = (long)(exit * TicksToUs) - cycleStartUs;
                EndOffset.Record(end);
                if (end > periodUs) Late++;
            }
            if (_prevEntryTicks != 0) Interval.Record((long)((entry - _prevEntryTicks) * TicksToUs));
            Volatile.Write(ref Cycles, Cycles + 1);
        }
        _prevEntryTicks = entry;
        LastFrames = frames;
        LastPeriodUs = periodUs;
    }

    private static void RunLoopback(float* input, float* output, int frames)
    {
        var timeout = SampleRate / 4; // 250 ms
        for (var i = 0; i < frames; i++)
        {
            var f = _frame + i;
            var x = input != null ? input[i] : 0f;

            // Output: the burst, starting at _nextClick.
            var k = f - _nextClick;
            output[i] = k >= 0 && k < BurstLength ? Burst[k] * ClickAmplitude : 0f;
            if (k == 0) _emittedAt = f;
            if (k == BurstLength) _nextClick = f + SampleRate / 2 + (f % 997); // ~0.5 s, de-correlated from the period

            if (_emittedAt >= 0)
            {
                var since = f - _emittedAt;
                var threshold = Math.Max(1e-4, 30 * _noisePower); // power threshold ≈ +15 dB over the noise floor
                if (x * x > threshold && since > 0)
                {
                    if (DelayCount < Delays.Length) Delays[DelayCount] = since;
                    Volatile.Write(ref DelayCount, DelayCount + 1);
                    _emittedAt = -1;
                }
                else if (since > timeout)
                {
                    Misses++;
                    _emittedAt = -1;
                }
            }
            else if (f - _nextClick < -SampleRate / 10)
            {
                // Quiet stretch before the next burst: track the noise floor.
                _noisePower = 0.9995 * _noisePower + 0.0005 * x * x;
            }
        }
    }
}
