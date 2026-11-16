namespace Fretbuzz.Audio;

/// <summary>
/// The real-time pass-through kernel: input gain, output volume, meters and health counters.
/// <see cref="Process"/> runs on the backend's audio thread and never allocates, locks, logs or does I/O.
/// Everything else is called from the control thread. One engine per process (static state), which is
/// what the C ABI exposes.
/// </summary>
public static unsafe class EngineCore
{
    // Parameters: written by the control thread (single float stores are atomic), read once per callback.
    private static float _inputGain = 1f, _outputGain = 1f;
    private static int _mute;

    // Audio-thread state.
    private static float _currentInGain = 1f, _currentOutGain = 1f;
    private static long _lastPosition = -1, _lastDuration;
    private static float _inRmsSmoothed, _outRmsSmoothed;
    private static int _resetRequested;
    private static long _warmupEndNs;

    /// <summary>Health counters ignore the first half second: the graph reconfigures (quantum, links) while we join it.</summary>
    public static long WarmupNs { get; set; } = 500_000_000;

    // Shared counters (audio thread writes, control thread reads).
    private static float _inPeak, _outPeak;
    private static long _cycles, _late, _skipped, _backendXruns, _clips, _allocated;
    private static int _frames, _sampleRate;
    /// <summary>
    /// Raw input (before gain) for analysis in the host: tuner, later note detection (ADR 0001 §4).
    /// About 1.4 s at 48 kHz. Allocated once and never freed: the host may hold the pointer for the
    /// lifetime of the process.
    /// </summary>
    public static readonly NativeFloatRing InputTap = NativeFloatRing.Allocate(65536);

    private static readonly TimingHistogram CallbackUs = new(bucketMicros: 5, bucketCount: 4000);
    private static readonly TimingHistogram EndOffsetUs = new(bucketMicros: 10, bucketCount: 4000);

    public static void SetParam(ParamId id, float value)
    {
        switch (id)
        {
            case ParamId.InputGainDb: Volatile.Write(ref _inputGain, DbToGain(value)); break;
            case ParamId.OutputVolumeDb: Volatile.Write(ref _outputGain, DbToGain(value)); break;
            case ParamId.Mute: Volatile.Write(ref _mute, value != 0 ? 1 : 0); break;
        }
    }

    public static float DbToGain(float db) => db <= -90f ? 0f : MathF.Pow(10f, db / 20f);

    /// <summary>Called by a backend before it starts its audio thread.</summary>
    public static void OnStart()
    {
        _lastPosition = -1;
        _warmupEndNs = 0;
        _currentInGain = Volatile.Read(ref _inputGain);
        _currentOutGain = Volatile.Read(ref _outputGain) * (Volatile.Read(ref _mute) != 0 ? 0f : 1f);
        ResetCounters();
    }

    /// <summary>Asks the audio thread to clear the counters at its next callback.</summary>
    public static void RequestReset() => Volatile.Write(ref _resetRequested, 1);

    private static void ResetCounters()
    {
        _cycles = _late = _skipped = _backendXruns = _clips = _allocated = 0;
        _inPeak = _outPeak = _inRmsSmoothed = _outRmsSmoothed = 0;
        CallbackUs.Reset();
        EndOffsetUs.Reset();
    }

    /// <summary>
    /// One audio cycle. Null buffers mean an unconnected port (silence in, nothing out).
    /// </summary>
    /// <param name="cycleStartNs">Start of this cycle on CLOCK_MONOTONIC, as reported by the backend.</param>
    /// <param name="periodNs">Length of the cycle; returning later than start + period counts as late.</param>
    /// <param name="position">Stream position in frames, used to detect skipped cycles; -1 if unknown.</param>
    public static void Process(float* input, float* outL, float* outR, int frames, int sampleRate,
        long cycleStartNs, long periodNs, long position, bool backendXrun)
    {
        var entryNs = Monotonic.NowNs();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        if (Volatile.Read(ref _resetRequested) != 0)
        {
            ResetCounters();
            Volatile.Write(ref _resetRequested, 0);
        }

        if (_warmupEndNs == 0) _warmupEndNs = entryNs + WarmupNs;
        var counting = entryNs >= _warmupEndNs;

        if (backendXrun && counting) _backendXruns++;
        if (position >= 0)
        {
            if (_lastPosition >= 0 && position != _lastPosition + _lastDuration && counting) _skipped++;
            _lastPosition = position;
            _lastDuration = frames;
        }
        _frames = frames;
        _sampleRate = sampleRate;

        if (input != null) InputTap.Write(new ReadOnlySpan<float>(input, frames));

        // Linear ramps over the block avoid zipper noise when a gain changes.
        var targetIn = Volatile.Read(ref _inputGain);
        var targetOut = Volatile.Read(ref _outputGain) * (Volatile.Read(ref _mute) != 0 ? 0f : 1f);
        var inGain = _currentInGain;
        var outGain = _currentOutGain;
        var inStep = (targetIn - inGain) / frames;
        var outStep = (targetOut - outGain) / frames;

        float inPeak = 0, outPeak = 0, inSq = 0, outSq = 0;
        var clipped = false;
        for (var i = 0; i < frames; i++)
        {
            inGain += inStep;
            outGain += outStep;
            var x = input == null ? 0f : input[i] * inGain;
            var ax = MathF.Abs(x);
            if (ax > inPeak) inPeak = ax;
            if (ax >= 1f) clipped = true;
            inSq += x * x;

            var y = x * outGain;
            var ay = MathF.Abs(y);
            if (ay > outPeak) outPeak = ay;
            outSq += y * y;
            if (outL != null) outL[i] = y;
            if (outR != null) outR[i] = y;
        }
        _currentInGain = targetIn;
        _currentOutGain = targetOut;
        if (clipped) _clips++;

        // Meters: peak held until the control thread reads it; RMS smoothed with a ~300 ms time constant.
        if (inPeak > Volatile.Read(ref _inPeak)) Volatile.Write(ref _inPeak, inPeak);
        if (outPeak > Volatile.Read(ref _outPeak)) Volatile.Write(ref _outPeak, outPeak);
        var a = MathF.Min(1f, frames / (0.3f * (sampleRate > 0 ? sampleRate : 48000)));
        _inRmsSmoothed += a * (inSq / frames - _inRmsSmoothed);
        _outRmsSmoothed += a * (outSq / frames - _outRmsSmoothed);

        _allocated += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var endNs = Monotonic.NowNs();
        if (!counting) return;
        CallbackUs.Record((endNs - entryNs) / 1000);
        if (cycleStartNs > 0)
        {
            var endOffset = endNs - cycleStartNs;
            EndOffsetUs.Record(endOffset / 1000);
            if (endOffset > periodNs) _late++;
        }
        Volatile.Write(ref _cycles, _cycles + 1);
    }

    /// <summary>Fills the core fields of a status snapshot and resets the peak meters.</summary>
    public static void FillStatus(ref EngineStatus s)
    {
        s.Frames = Volatile.Read(ref _frames);
        s.SampleRate = Volatile.Read(ref _sampleRate);
        s.InputPeak = Interlocked.Exchange(ref _inPeak, 0f);
        s.OutputPeak = Interlocked.Exchange(ref _outPeak, 0f);
        s.InputRms = MathF.Sqrt(Volatile.Read(ref _inRmsSmoothed));
        s.OutputRms = MathF.Sqrt(Volatile.Read(ref _outRmsSmoothed));
        s.Cycles = Volatile.Read(ref _cycles);
        s.LateCallbacks = Volatile.Read(ref _late);
        s.SkippedCycles = Volatile.Read(ref _skipped);
        s.BackendXruns = Volatile.Read(ref _backendXruns);
        s.InputClips = Volatile.Read(ref _clips);
        s.BytesAllocatedInCallback = Volatile.Read(ref _allocated);
        s.CallbackP99Us = (int)CallbackUs.Percentile(0.99);
        s.CallbackMaxUs = (int)CallbackUs.MaxMicros;
        s.EndOffsetP999Us = (int)EndOffsetUs.Percentile(0.999);
        s.EndOffsetMaxUs = (int)EndOffsetUs.MaxMicros;
        s.EngineGcCount = GC.CollectionCount(0);
    }
}
