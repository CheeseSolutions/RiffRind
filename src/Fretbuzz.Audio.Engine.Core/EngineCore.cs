using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Fretbuzz.Audio.Devices;
using Fretbuzz.Dsp;
using Fretbuzz.Dsp.Instruments;
using Fretbuzz.Dsp.Effects;

namespace Fretbuzz.Audio.Engine.Core;

/// <summary>
/// The real-time kernel: N inputs, each with its gain and effect chain, mixed in stereo; master volume and mute,
/// meters, health counters and taps. <see cref="Process"/> runs on the backend's audio
/// thread and never allocates, locks, logs or does I/O. Everything else is called from control threads.
/// One engine per process (static state), which is what the C ABI exposes.
/// </summary>
public static unsafe class EngineCore
{
    /// <summary>Largest block <see cref="Process"/> handles.</summary>
    public const int MaxFrames = IAudioCallback.MaxFrames;

    /// <summary>What backends drive (see <see cref="IAudioBackend.Start"/>).</summary>
    public static readonly IAudioCallback Callback = new Kernel();

    private sealed class Kernel : IAudioCallback
    {
        public void OnStart(int inputCount) => EngineCore.OnStart(inputCount);


        public void Process(float** inputs, int inputCount, float* outL, float* outR, int frames, int sampleRate,
            long cycleStartNs, long periodNs, long position, bool backendXrun) =>
            EngineCore.Process(inputs, inputCount, outL, outR, frames, sampleRate, cycleStartNs, periodNs, position, backendXrun);
    }

    private const int MaxInputs = EngineAbi.MaxInputs;
    private const int MaxTaps = 16;

    // Parameters: written by control threads (single float stores are atomic), read once per callback.
    private static readonly float[] InputGains = [1f, 1f, 1f, 1f];
    private static float _outputGain = 1f;
    private static int _mute;

    // Audio-thread state.
    private static readonly float[] CurrentInGains = [1f, 1f, 1f, 1f];
    private static float _currentOutGain = 1f;
    private static long _lastPosition = -1, _lastDuration;
    private static readonly float[] InRmsSmoothed = new float[MaxInputs];
    private static float _outRmsSmoothed;
    private static int _resetRequested;
    private static long _warmupEndNs;
    // Audio-thread scratch: the chain being processed (L/R), the mix (L/R), the effects' dry copies (L/R).
    private static readonly float* ChainL = Alloc(), ChainR = Alloc(), MixL = Alloc(), MixR = Alloc(), DryL = Alloc(), DryR = Alloc();
    private static float* Alloc() => (float*)NativeMemory.AllocZeroed(MaxFrames * sizeof(float));

    /// <summary>One chain per input, published by reference (see <see cref="SetChain"/>).</summary>
    private static readonly Chain[] Chains = [Chain.Empty, Chain.Empty, Chain.Empty, Chain.Empty];
    private static readonly Lock ChainLock = new(); // control threads only
    /// <summary>
    /// A chain waiting to replace an input's (ADR 0014): the audio thread fades that input's chain output out, swaps
    /// at silence and fades back in, so a switch never clicks.
    /// </summary>
    private static readonly Chain?[] PendingChains = new Chain?[MaxInputs];
    private static readonly float[] SwitchGains = [1, 1, 1, 1];
    /// <summary>Seconds each side of a chain switch's dip takes.</summary>
    public const double SwitchFadeSeconds = 0.005;
    private static long _lastCallbackNs;
    private static readonly float* TapScratch = (float*)NativeMemory.AllocZeroed(MaxFrames * EngineAbi.MaxTapChannels * sizeof(float));

    /// <summary>Health counters ignore the first half second: the graph reconfigures (quantum, links) while we join it.</summary>
    public static long WarmupNs { get; set; } = 500_000_000;

    // Shared counters (audio thread writes, control threads read).
    private static readonly float[] InPeaks = new float[MaxInputs];
    private static readonly long[] InClips = new long[MaxInputs];
    private static float _outPeak;
    private static long _cycles, _late, _skipped, _backendXruns, _allocated;
    private static int _frames, _sampleRate, _inputCount;
    private static readonly TimingHistogram CallbackUs = new(bucketMicros: 5, bucketCount: 4000);
    private static readonly TimingHistogram EndOffsetUs = new(bucketMicros: 10, bucketCount: 4000);

    // Taps: a slot is published by writing its ring pointer last; the audio thread reads pointer, then spec.
    private static readonly nint[] TapRings = new nint[MaxTaps];
    private static readonly TapSpec[] TapSpecs = new TapSpec[MaxTaps];
    private static readonly Lock TapLock = new(); // control threads only
    // The song's backing audio (M8): one stream, published by pointer like a tap.
    private static nint _song;
    private static readonly Lock SongLock = new(); // control threads only
    // Input feeds: mono rings added to an input before its chain, published by pointer like the song.
    private static readonly nint[] Feeds = new nint[MaxInputs];
    private static readonly float* FeedBuffer = Alloc();
    // Note sources (ADR 0023): a ring of note events per input, published by pointer like a feed, and the voice that
    // plays them (made up front; only the audio thread touches a voice).
    private static readonly nint[] NoteRings = new nint[MaxInputs];
    private static readonly KeysVoice[] NoteVoices = [new(), new(), new(), new()];
    /// <summary>
    /// Which of the backend's inputs each of the engine's is (−1: a generated input, nothing is captured), and how
    /// many inputs the engine has: set by <see cref="SetInputs"/> before a backend starts, read by <see cref="OnStart"/> every time it (re)starts, cleared when the engine stops.
    /// </summary>
    private static readonly int[] BackendInput = [0, 1, 2, 3];
    private static int[]? _pendingInputs;
    /// <summary>How many inputs the engine has when they are mapped; −1: they are the backend's, as it passes them.</summary>
    private static int _mappedInputs = -1;

    /// <summary>Odd while a callback is running; lets <see cref="DestroyTap"/> wait until no callback still uses a ring.</summary>
    private static long _callbackGeneration;

    public static void SetParam(ParamId id, int index, float value)
    {
        switch (id)
        {
            case ParamId.InputGainDb when index is >= 0 and < MaxInputs: Volatile.Write(ref InputGains[index], SampleMath.DbToGain(value)); break;
            case ParamId.OutputVolumeDb: Volatile.Write(ref _outputGain, SampleMath.DbToGain(value)); break;
            case ParamId.Mute: Volatile.Write(ref _mute, value != 0 ? 1 : 0); break;
        }
    }

    private static float TargetOutGain => Volatile.Read(ref _outputGain) * (Volatile.Read(ref _mute) != 0 ? 0f : 1f);

    /// <summary>
    /// The engine's inputs for the backend about to start: for each, which of the backend's inputs it is (−1: a
    /// generated input). Without this call the engine's inputs are the backend's. Control thread.
    /// </summary>
    public static void SetInputs(ReadOnlySpan<int> backendIndex) => _pendingInputs = backendIndex[..Math.Min(backendIndex.Length, MaxInputs)].ToArray();

    /// <summary>The engine was stopped: the next backend's inputs are its own again unless <see cref="SetInputs"/> says otherwise.</summary>
    public static void ClearInputs() => _pendingInputs = null;

    /// <summary>Which of the backend's inputs the engine's input <paramref name="input"/> is; −1: generated, or not an input.</summary>
    public static int BackendInputOf(int input) => input >= 0 && input < Volatile.Read(ref _inputCount) ? BackendInput[input] : -1;

    /// <summary>Called by a backend before it starts its audio thread.</summary>
    public static void OnStart(int inputCount)
    {
        _lastPosition = -1;
        _warmupEndNs = 0;
        // Kept until the engine is stopped: a backend that restarts itself (a driver reset) starts with the same inputs.
        var mapped = _pendingInputs;
        for (var k = 0; k < MaxInputs; k++) BackendInput[k] = mapped is null ? k : k < mapped.Length ? mapped[k] : -1;
        if (mapped is not null) inputCount = mapped.Length;
        Volatile.Write(ref _mappedInputs, mapped is null ? -1 : Math.Min(inputCount, MaxInputs));
        Volatile.Write(ref _inputCount, Math.Clamp(inputCount, 0, MaxInputs));
        for (var i = 0; i < MaxInputs; i++) CurrentInGains[i] = Volatile.Read(ref InputGains[i]);
        _currentOutGain = TargetOutGain;
        ResetCounters();
    }

    /// <summary>Asks the audio thread to clear the counters at its next callback.</summary>
    public static void RequestReset() => Volatile.Write(ref _resetRequested, 1);

    private static void ResetCounters()
    {
        _cycles = _late = _skipped = _backendXruns = _allocated = 0;
        _outPeak = _outRmsSmoothed = 0;
        for (var i = 0; i < MaxInputs; i++) InPeaks[i] = InRmsSmoothed[i] = InClips[i] = 0;
        CallbackUs.Reset();
        EndOffsetUs.Reset();
    }

    // ---------------- taps ----------------

    /// <summary>
    /// Creates a tap: the listed signals, frame-interleaved, in a new ring that only the caller reads.
    /// Returns the ring, or a null ring if all slots are used. Control thread.
    /// </summary>
    public static NativeFloatRing CreateTap(in TapSpec spec)
    {
        if (spec.ChannelCount is < 1 or > EngineAbi.MaxTapChannels) throw new ArgumentOutOfRangeException(nameof(spec), "1..8 channels");
        for (var c = 0; c < spec.ChannelCount; c++)
        {
            var source = spec.Sources[c];
            if (source is not (TapSource.ChainOutput or TapSource.ChainOutputRight) && source is < 0 or >= MaxInputs) throw new ArgumentOutOfRangeException(nameof(spec), $"bad source {source}");
        }
        lock (TapLock)
        {
            for (var slot = 0; slot < MaxTaps; slot++)
            {
                if (TapRings[slot] != 0) continue;
                var ring = NativeFloatRing.Allocate(Math.Max(spec.CapacityFrames, MaxFrames) * spec.ChannelCount);
                TapSpecs[slot] = spec;
                Volatile.Write(ref TapRings[slot], ring.Pointer); // publish last
                return ring;
            }
        }
        return default;
    }

    /// <summary>Removes a tap and frees its ring once no callback can still be writing to it. Control thread.</summary>
    public static void DestroyTap(NativeFloatRing ring)
    {
        if (ring.IsNull) return;
        lock (TapLock)
        {
            var slot = Array.IndexOf(TapRings, ring.Pointer);
            if (slot < 0) return;
            Volatile.Write(ref TapRings[slot], 0);
            WaitForCallbackBoundary(); // a callback that started before the unpublish may still hold the pointer
            ring.Free();
        }
    }

    // ---------------- song stream ----------------

    /// <summary>
    /// Creates the song stream (at least <paramref name="frames"/> stereo frames of buffer) and starts mixing it
    /// into the output. Returns a null stream if one already exists. Control thread.
    /// </summary>
    public static SongStream CreateSongStream(int frames)
    {
        lock (SongLock)
        {
            if (_song != 0) return default;
            var stream = SongStream.Allocate(Math.Clamp(frames, 1024, 1 << 22));
            Volatile.Write(ref _song, stream.Pointer);
            return stream;
        }
    }

    /// <summary>Stops mixing the song stream and frees it once no callback can still be using it. Control thread.</summary>
    public static void DestroySongStream(SongStream stream)
    {
        if (stream.IsNull) return;
        lock (SongLock)
        {
            if (_song != stream.Pointer) return;
            Volatile.Write(ref _song, 0);
            WaitForCallbackBoundary();
            stream.Free();
        }
    }

    // ---------------- input feeds ----------------

    /// <summary>
    /// A feed for input <paramref name="input"/>: mono samples at the device rate (at least <paramref name="frames"/> of
    /// buffer) that the audio thread adds to the input after its gain and before its chain, as if the guitar played
    /// them. The taps (tuner, detection, recordings) don't hear them. Null if the input has one already. Control thread.
    /// </summary>
    public static NativeFloatRing CreateFeed(int input, int frames)
    {
        if (input is < 0 or >= MaxInputs) return default;
        lock (SongLock)
        {
            if (Feeds[input] != 0) return default;
            var ring = NativeFloatRing.Allocate(Math.Clamp(frames, 1024, 1 << 24));
            Volatile.Write(ref Feeds[input], ring.Pointer);
            return ring;
        }
    }

    /// <summary>Stops reading a feed and frees it once no callback can still be using it. Control thread.</summary>
    public static void DestroyFeed(NativeFloatRing feed)
    {
        if (feed.IsNull) return;
        lock (SongLock)
        {
            var input = Array.IndexOf(Feeds, feed.Pointer);
            if (input < 0) return;
            Volatile.Write(ref Feeds[input], 0);
            WaitForCallbackBoundary();
            feed.Free();
        }
    }

    // ---------------- note sources ----------------

    /// <summary>
    /// A note source for input <paramref name="input"/> (ADR 0023): the events written to the ring are played by a
    /// built-in voice into the input, after its gain and before its chain, from the block after they arrive. Null if
    /// the input has one already or the voice is unknown. Control thread.
    /// </summary>
    public static NativeNoteRing OpenNotes(int input, NoteVoice voice)
    {
        if (input is < 0 or >= MaxInputs || voice != NoteVoice.Keys) return default;
        lock (SongLock)
        {
            if (NoteRings[input] != 0) return default;
            var ring = NativeNoteRing.Allocate(NoteRingEvents);
            Volatile.Write(ref NoteRings[input], ring.Pointer);
            return ring;
        }
    }

    /// <summary>Events a note ring holds: far more than are played between two blocks.</summary>
    private const int NoteRingEvents = 1024;

    /// <summary>Stops reading a note source (its sounding notes are let go) and frees it once no callback can still be using it. Control thread.</summary>
    public static void CloseNotes(NativeNoteRing notes)
    {
        if (notes.IsNull) return;
        lock (SongLock)
        {
            var input = Array.IndexOf(NoteRings, notes.Pointer);
            if (input < 0) return;
            Volatile.Write(ref NoteRings[input], 0);
            WaitForCallbackBoundary();
            notes.Free();
        }
    }

    /// <summary>Returns once no callback that started before this call is still running (500 ms timeout).</summary>
    internal static void WaitForCallbackBoundary()
    {
        var generation = Volatile.Read(ref _callbackGeneration);
        var deadline = Environment.TickCount64 + 500;
        while ((generation & 1) == 1 && Volatile.Read(ref _callbackGeneration) == generation && Environment.TickCount64 < deadline)
            Thread.Sleep(0);
    }

    // ---------------- effect chains ----------------

    /// <summary>
    /// Installs a chain for one input, keeping the instances (and tails) of blocks whose id and type are unchanged.
    /// Returns null on success or an error (unknown types are skipped, the rest is installed). Control thread.
    /// </summary>
    public static string? SetChain(int input, ChainSpec spec)
    {
        if (input is < 0 or >= MaxInputs) return $"input {input} out of range";
        lock (ChainLock)
        {
            var current = Volatile.Read(ref Chains[input]);
            var chain = ChainBuilder.Build(spec, current, Volatile.Read(ref _sampleRate), out var dropped, out var errors);
            Publish(input, chain);
            if (dropped.Count > 0)
            {
                WaitForCallbackBoundary(); // the audio thread may still be running the old chain
                foreach (var effect in dropped) effect.Dispose();
            }
            return errors.Count == 0 ? null : string.Join("; ", errors);
        }
    }

    /// <summary>
    /// Hands <paramref name="chain"/> to the audio thread, which swaps it in at the bottom of a short dip, and waits
    /// until it has (about two blocks plus the fade). Without a running stream the chain is installed directly.
    /// </summary>
    private static void Publish(int input, Chain chain)
    {
        var running = Monotonic.NowNs() - Volatile.Read(ref _lastCallbackNs) < 50_000_000;
        if (running)
        {
            Volatile.Write(ref PendingChains[input], chain);
            // Until it is taken, or no callback has run for 50 ms (the stream stopped).
            var deadline = Environment.TickCount64 + 250;
            while (Volatile.Read(ref PendingChains[input]) is not null && Environment.TickCount64 < deadline
                   && Monotonic.NowNs() - Volatile.Read(ref _lastCallbackNs) < 50_000_000) Thread.Sleep(1);
            // Taken by the audio thread: done. Still there: the stream stopped meanwhile; take it back.
            if (Interlocked.CompareExchange(ref PendingChains[input], null, chain) != chain) return;
        }
        Volatile.Write(ref Chains[input], chain);
    }

    /// <summary>Lock-free parameter change on a block of the current chain. Control thread.</summary>
    public static void SetBlockParam(int input, int block, int param, float value)
    {
        if (input is < 0 or >= MaxInputs) return;
        var blocks = Volatile.Read(ref Chains[input]).Blocks;
        if ((uint)block < (uint)blocks.Count) blocks[block].SetParam(param, value);
    }

    public static void SetBlockEnabled(int input, int block, bool enabled)
    {
        if (input is < 0 or >= MaxInputs) return;
        var blocks = Volatile.Read(ref Chains[input]).Blocks;
        if ((uint)block < (uint)blocks.Count) blocks[block].Enabled = enabled;
    }

    /// <summary>The current chain of an input (tests, diagnostics).</summary>
    public static Chain ChainOf(int input) => Volatile.Read(ref Chains[input]);

    // ---------------- audio thread ----------------

    /// <summary>One audio cycle (see <see cref="IAudioCallback.Process"/>).</summary>
    public static void Process(float** inputs, int inputCount, float* outL, float* outR, int frames, int sampleRate,
        long cycleStartNs, long periodNs, long position, bool backendXrun)
    {
        Interlocked.Increment(ref _callbackGeneration); // odd: inside
        var entryNs = Monotonic.NowNs();
        Volatile.Write(ref _lastCallbackNs, entryNs);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        frames = Math.Min(frames, MaxFrames);
        // The engine's inputs from the backend's: a generated input has no buffer (it starts silent).
        var capturedCount = Math.Min(inputCount, MaxInputs);
        var engineInputs = Volatile.Read(ref _mappedInputs);
        if (engineInputs >= 0)
        {
            var captured = inputs;
            var mapped = stackalloc float*[MaxInputs];
            for (var k = 0; k < MaxInputs; k++)
            {
                var from = k < engineInputs ? BackendInput[k] : -1;
                mapped[k] = from >= 0 && from < capturedCount ? captured[from] : null;
            }
            inputs = mapped;
            inputCount = engineInputs;
        }
        else inputCount = capturedCount;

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
        var rate = sampleRate > 0 ? sampleRate : 48000;
        var cycleNs = cycleStartNs > 0 ? cycleStartNs : entryNs;
        var rmsCoefficient = MathF.Min(1f, frames / (0.3f * rate));

        // The cycle's scratch as spans (the backend's buffers stay pointers up to here).
        Span<float> chainL = new(ChainL, frames), chainR = new(ChainR, frames), dryL = new(DryL, frames), dryR = new(DryR, frames);
        Span<float> mixL = new(MixL, frames), mixR = new(MixR, frames);

        // Per input: × gain (ramped over the block against zipper noise) → its chain → the stereo mix.
        mixL.Clear();
        mixR.Clear();
        for (var k = 0; k < inputCount; k++)
        {
            var input = Channel(inputs[k], frames);
            var target = Volatile.Read(ref InputGains[k]);
            var gain = CurrentInGains[k];
            var step = (target - gain) / frames;
            float peak = 0, sumSq = 0;
            var clipped = false;
            if (!input.IsEmpty)
            {
                for (var i = 0; i < input.Length; i++)
                {
                    gain += step;
                    var x = input[i] * gain;
                    var ax = MathF.Abs(x);
                    if (ax > peak) peak = ax;
                    if (ax >= 1f) clipped = true;
                    sumSq += x * x;
                    chainL[i] = x;
                }
            }
            else chainL.Clear();
            // A feed plays into the input (after the meters: they show the guitar).
            var feed = Volatile.Read(ref Feeds[k]);
            if (feed != 0)
            {
                var fed = new Span<float>(FeedBuffer, frames);
                fed = fed[..new NativeFloatRing(feed).Read(fed)];
                TensorPrimitives.Add(chainL[..fed.Length], fed, chainL);
            }
            // A note source plays into the input: what was played since the last block starts or stops now. Its level
            // is the input's on the meters (there is no guitar on a generated input).
            var notes = Volatile.Read(ref NoteRings[k]);
            var voice = NoteVoices[k];
            if (notes != 0)
            {
                var ring = new NativeNoteRing(notes);
                while (ring.Read(out var note))
                {
                    if (note.Velocity > 0) voice.NoteOn(note.Pitch, note.Velocity);
                    else voice.NoteOff(note.Pitch);
                }
            }
            else if (voice.Active) voice.AllOff(); // the source is gone: nothing hangs
            if (voice.Active)
            {
                var played = new Span<float>(FeedBuffer, frames);
                played.Clear();
                voice.Render(played, rate);
                TensorPrimitives.Add(chainL, played, chainL);
                var loudest = TensorPrimitives.MaxMagnitude(played);
                if (MathF.Abs(loudest) > peak) peak = MathF.Abs(loudest);
                sumSq += TensorPrimitives.SumOfSquares(played);
            }
            CurrentInGains[k] = target;
            if (clipped) InClips[k]++;
            if (peak > Volatile.Read(ref InPeaks[k])) Volatile.Write(ref InPeaks[k], peak);
            InRmsSmoothed[k] += rmsCoefficient * (sumSq / frames - InRmsSmoothed[k]);

            // A chain switch: fade this input's chain out, swap at silence, fade back in (ADR 0014).
            var switchGain = SwitchGains[k];
            var pending = Volatile.Read(ref PendingChains[k]);
            if (pending is not null && switchGain <= 0)
            {
                Volatile.Write(ref Chains[k], pending);
                Volatile.Write(ref PendingChains[k], null);
                pending = null;
            }
            var chain = Volatile.Read(ref Chains[k]);
            var stereo = chain.Process(chainL, chainR, rate, dryL, dryR);
            var right = stereo ? chainR : chainL;
            if (pending is null && switchGain >= 1)
            {
                TensorPrimitives.Add(mixL, chainL, mixL);
                TensorPrimitives.Add(mixR, right, mixR);
            }
            else
            {
                var fade = (pending is null ? 1f : -1f) / (float)(SwitchFadeSeconds * rate);
                for (var i = 0; i < frames; i++)
                {
                    switchGain = Math.Clamp(switchGain + fade, 0f, 1f);
                    mixL[i] += chainL[i] * switchGain;
                    mixR[i] += right[i] * switchGain;
                }
                SwitchGains[k] = switchGain;
            }
        }

        WriteTaps(inputs, inputCount, frames, rate, cycleNs);

        // The song after the taps (recordings stay guitar-only), before the master volume.
        var song = Volatile.Read(ref _song);
        if (song != 0) new SongStream(song).Mix(mixL, mixR, rate, cycleNs);

        // Master volume and mute → outputs.
        var targetOut = TargetOutGain;
        var outGain = _currentOutGain;
        var outStep = (targetOut - outGain) / frames;
        float outPeak = 0, outSq = 0;
        Span<float> deviceL = Channel(outL, frames), deviceR = Channel(outR, frames);
        for (var i = 0; i < mixL.Length; i++)
        {
            outGain += outStep;
            var yl = mixL[i] * outGain;
            var yr = mixR[i] * outGain;
            var ay = MathF.Max(MathF.Abs(yl), MathF.Abs(yr));
            if (ay > outPeak) outPeak = ay;
            outSq += 0.5f * (yl * yl + yr * yr);
            if (!deviceL.IsEmpty) deviceL[i] = yl;
            if (!deviceR.IsEmpty) deviceR[i] = yr;
        }
        _currentOutGain = targetOut;
        if (outPeak > Volatile.Read(ref _outPeak)) Volatile.Write(ref _outPeak, outPeak);
        _outRmsSmoothed += rmsCoefficient * (outSq / frames - _outRmsSmoothed);

        _allocated += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var endNs = Monotonic.NowNs();
        if (counting)
        {
            CallbackUs.Record((endNs - entryNs) / 1000);
            if (cycleStartNs > 0)
            {
                var endOffset = endNs - cycleStartNs;
                EndOffsetUs.Record(endOffset / 1000);
                if (endOffset > periodNs) _late++;
            }
            Volatile.Write(ref _cycles, _cycles + 1);
        }
        Interlocked.Increment(ref _callbackGeneration); // even: outside
    }

    /// <summary>A backend channel as a span (empty when the backend has none).</summary>
    private static Span<float> Channel(float* channel, int frames) => channel == null ? default : new(channel, frames);

    private static void WriteTaps(float** inputs, int inputCount, int frames, int rate, long cycleNs)
    {
        var scratch = new Span<float>(TapScratch, MaxFrames * EngineAbi.MaxTapChannels);
        for (var slot = 0; slot < MaxTaps; slot++)
        {
            var pointer = Volatile.Read(ref TapRings[slot]);
            if (pointer == 0) continue;
            ref readonly var spec = ref TapSpecs[slot];
            var channels = spec.ChannelCount;
            for (var c = 0; c < channels; c++)
            {
                var source = spec.Sources[c];
                ReadOnlySpan<float> src = Channel(source switch
                {
                    TapSource.ChainOutput => MixL,
                    TapSource.ChainOutputRight => MixR,
                    _ => source < inputCount ? inputs[source] : null,
                }, frames);
                if (src.IsEmpty)
                    for (var i = 0; i < frames; i++) scratch[i * channels + c] = 0f;
                else
                    for (var i = 0; i < src.Length; i++) scratch[i * channels + c] = src[i];
            }
            var ring = new NativeFloatRing(pointer);
            ring.PublishTime(cycleNs, rate);
            ring.TryWriteAll(scratch[..(frames * channels)]);
        }
    }

    /// <summary>Fills the core fields of a status snapshot and resets the peak meters.</summary>
    public static void FillStatus(ref EngineStatus s)
    {
        s.Frames = Volatile.Read(ref _frames);
        s.SampleRate = Volatile.Read(ref _sampleRate);
        s.InputCount = Volatile.Read(ref _inputCount);
        for (var k = 0; k < MaxInputs; k++)
        {
            s.Inputs[k].Peak = Interlocked.Exchange(ref InPeaks[k], 0f);
            s.Inputs[k].Rms = MathF.Sqrt(Volatile.Read(ref InRmsSmoothed[k]));
            s.Inputs[k].Clips = Volatile.Read(ref InClips[k]);
        }
        s.OutputPeak = Interlocked.Exchange(ref _outPeak, 0f);
        s.OutputRms = MathF.Sqrt(Volatile.Read(ref _outRmsSmoothed));
        s.Cycles = Volatile.Read(ref _cycles);
        s.LateCallbacks = Volatile.Read(ref _late);
        s.SkippedCycles = Volatile.Read(ref _skipped);
        s.BackendXruns = Volatile.Read(ref _backendXruns);
        s.BytesAllocatedInCallback = Volatile.Read(ref _allocated);
        s.CallbackP99Us = (int)CallbackUs.Percentile(0.99);
        s.CallbackMaxUs = (int)CallbackUs.MaxMicros;
        s.EndOffsetP999Us = (int)EndOffsetUs.Percentile(0.999);
        s.EndOffsetMaxUs = (int)EndOffsetUs.MaxMicros;
        s.EngineGcCount = GC.CollectionCount(0);
    }
}
