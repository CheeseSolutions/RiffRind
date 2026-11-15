using System.Diagnostics;
using System.Runtime.InteropServices;
using Fretbuzz.Audio;
using Spikes.Jack;

namespace S1.Engine;

/// <summary>
/// The audio side of spike S1: a JACK pass-through with synthetic DSP load and timing statistics.
/// Everything the process callback touches is static and preallocated, so the callback never allocates.
/// The same code is compiled into the host (option A) or into an isolated NativeAOT library (option B).
/// </summary>
public static unsafe class Engine
{
    private static nint _client, _inPort, _outL, _outR;
    private static float _gain;
    private static int _work;
    private static float* _state; // biquad state (2 floats per section)
    private static double _ticksToMicros;
    private static long _clockSkewUs;

    // Statistics (written by the audio thread only).
    private static readonly TimingHistogram EntryDelay = new(bucketMicros: 10, bucketCount: 5000); // cycle start -> callback entered managed code
    private static readonly TimingHistogram Duration = new(bucketMicros: 5, bucketCount: 4000);    // time inside the callback
    private static readonly TimingHistogram EndOffset = new(bucketMicros: 10, bucketCount: 5000);  // cycle start -> callback returned
    private static readonly TimingHistogram Interval = new(bucketMicros: 10, bucketCount: 5000);   // entry -> next entry
    private static volatile bool _recording;
    private static long _cycles, _late50, _late, _lost, _xruns, _allocBytes, _prevEntryTicks;
    private static float _periodUs;
    private static uint _frames;

    public static string? LastError { get; private set; }

    public static bool Recording { get => _recording; set => _recording = value; }

    public static List<string> ListPorts()
    {
        var c = Jack.ClientOpen("fretbuzz-s1-list", Jack.NoStartServer, out _);
        if (c == 0) return [];
        var ports = Jack.GetPorts(c, null, null, 0);
        Jack.ClientClose(c);
        return ports;
    }

    public static bool Start(int frames, int work, float gain, string inPattern, string outPattern)
    {
        if (Environment.GetEnvironmentVariable("PIPEWIRE_QUANTUM") is null)
            Libc.SetEnv("PIPEWIRE_QUANTUM", $"{frames}/48000");

        _ticksToMicros = 1_000_000.0 / Stopwatch.Frequency;
        _work = work;
        _gain = gain;
        _state = (float*)NativeMemory.AllocZeroed((nuint)(Math.Max(1, work) * 2 * sizeof(float)));

        _client = Jack.ClientOpen("fretbuzz-s1", Jack.NoStartServer, out var status);
        if (_client == 0) { LastError = $"jack_client_open failed, status 0x{status:x}"; return false; }
        _inPort = Jack.PortRegister(_client, "in", Jack.DefaultAudioType, Jack.PortFlags.IsInput, 0);
        _outL = Jack.PortRegister(_client, "out_l", Jack.DefaultAudioType, Jack.PortFlags.IsOutput, 0);
        _outR = Jack.PortRegister(_client, "out_r", Jack.DefaultAudioType, Jack.PortFlags.IsOutput, 0);
        Jack.SetProcessCallback(_client, &Process, 0);
        Jack.SetXrunCallback(_client, &OnXrun, 0);
        Jack.SetBufferSize(_client, (uint)frames);
        if (Jack.Activate(_client) != 0) { LastError = "jack_activate failed"; return false; }

        var captures = Jack.GetPorts(_client, inPattern, Jack.DefaultAudioType, Jack.PortFlags.IsOutput);
        var playbacks = Jack.GetPorts(_client, outPattern, Jack.DefaultAudioType, Jack.PortFlags.IsInput);
        if (captures.Count > 0) Jack.Connect(_client, captures[0], Jack.PortName(_inPort));
        if (playbacks.Count > 0) Jack.Connect(_client, Jack.PortName(_outL), playbacks[0]);
        if (playbacks.Count > 1) Jack.Connect(_client, Jack.PortName(_outR), playbacks[1]);
        Connections = $"in <- {(captures.Count > 0 ? captures[0] : "(nothing)")}; out -> {string.Join(", ", playbacks.Take(2).DefaultIfEmpty("(nothing)"))}";

        Jack.GetTime(); // bind the P/Invoke first so the measurement isn't skewed by stub resolution
        _clockSkewUs = TicksToMicros(Stopwatch.GetTimestamp()) - (long)Jack.GetTime();
        return true;
    }

    public static string Connections { get; private set; } = "";

    public static void Stop()
    {
        _recording = false;
        if (_client == 0) return;
        Jack.Deactivate(_client);
        Jack.ClientClose(_client);
        _client = 0;
    }

    public static EngineStats Capture() => new()
    {
        Cycles = Volatile.Read(ref _cycles),
        Xruns = Volatile.Read(ref _xruns),
        Late = Volatile.Read(ref _late),
        Late50 = Volatile.Read(ref _late50),
        Lost = Volatile.Read(ref _lost),
        BytesAllocatedInCallback = Volatile.Read(ref _allocBytes),
        EntryDelay = Dist(EntryDelay),
        Duration = Dist(Duration),
        EndOffset = Dist(EndOffset),
        Interval = Dist(Interval),
        PeriodUsecs = _periodUs,
        Frames = _frames,
        SampleRate = _client != 0 ? Jack.GetSampleRate(_client) : 0,
        ClockSkewUsecs = _clockSkewUs,
        EngineRuntimeGcCount = GC.CollectionCount(0),
    };

    private static Dist Dist(TimingHistogram h) => new()
    {
        P50 = h.Percentile(0.5), P99 = h.Percentile(0.99), P999 = h.Percentile(0.999),
        P9999 = h.Percentile(0.9999), Max = h.MaxMicros,
    };

    private static long TicksToMicros(long ticks) => (long)(ticks * _ticksToMicros);

    [UnmanagedCallersOnly]
    private static int Process(uint frames, nint arg)
    {
        var entry = Stopwatch.GetTimestamp();
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();
        Jack.GetCycleTimes(_client, out _, out var cycleStartUs, out _, out var periodUs);

        var input = Jack.PortGetBuffer(_inPort, frames);
        var outL = Jack.PortGetBuffer(_outL, frames);
        var outR = _outR != 0 ? Jack.PortGetBuffer(_outR, frames) : null;

        // Synthetic DSP load: a cascade of biquads per sample (transposed direct form II).
        const float b0 = 0.2f, b1 = 0.4f, b2 = 0.2f, a1 = -0.3f, a2 = 0.1f;
        var gain = _gain;
        var work = _work;
        var st = _state;
        for (var i = 0; i < frames; i++)
        {
            var x = input[i];
            var y = x;
            for (var s = 0; s < work; s++)
            {
                var z1 = st[2 * s];
                var z2 = st[2 * s + 1];
                var o = b0 * y + z1;
                st[2 * s] = b1 * y - a1 * o + z2;
                st[2 * s + 1] = b2 * y - a2 * o;
                y = o;
            }
            // Keep the work from being optimized away, but output the dry signal.
            var outSample = x * gain + y * 1e-30f;
            outL[i] = outSample;
            if (outR != null) outR[i] = outSample;
        }

        var exit = Stopwatch.GetTimestamp();
        if (_recording)
        {
            var endUs = TicksToMicros(exit) - (long)cycleStartUs;
            EntryDelay.Record(TicksToMicros(entry) - (long)cycleStartUs);
            Duration.Record(TicksToMicros(exit - entry));
            EndOffset.Record(endUs);
            if (_prevEntryTicks != 0)
            {
                var gap = TicksToMicros(entry - _prevEntryTicks);
                Interval.Record(gap);
                if (gap > periodUs * 1.5f) _lost++;
            }
            if (endUs > periodUs * 0.5f) _late50++;
            if (endUs > periodUs) _late++;
            _allocBytes += GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            Volatile.Write(ref _cycles, _cycles + 1);
        }
        _prevEntryTicks = entry;
        _periodUs = periodUs;
        _frames = frames;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int OnXrun(nint arg)
    {
        if (_recording) Interlocked.Increment(ref _xruns);
        return 0;
    }
}
