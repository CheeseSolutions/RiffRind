using System.Collections.Concurrent;
using RiffRind.Audio.Engine;
using RiffRind.Audio.Files;

namespace RiffRind.Analysis.Detection;

/// <summary>
/// Runs a <see cref="NoteVerifier"/> on its own thread, fed by a mono input tap (M9). The UI thread queues expected
/// groups in input-stream samples (see <see cref="SampleAt"/>) and takes verdicts; neither side blocks the other.
/// </summary>
public sealed class LiveDetector : IDisposable
{
    private readonly ConcurrentQueue<ExpectedGroup> _expected = new();
    private readonly ConcurrentQueue<ExpectedHold> _expectedHolds = new();
    private readonly ConcurrentQueue<Verdict> _verdicts = new();
    private readonly ConcurrentQueue<(FollowNote[]? Notes, int From, int To, double Cents)> _follow = new();
    private readonly float[] _chunk = new float[512];
    private NoteVerifier? _verifier;
    private NativeFloatRing _tap;
    private readonly TapLoop _loop = new();
    private volatile bool _clear;
    private long _base = -1;          // tap sample index of verifier sample 0
    private long _inputDelayNs;
    private volatile Strictness _strictness = Strictness.Lenient;

    public Strictness Strictness
    {
        get => _strictness;
        set => _strictness = value;
    }

    public bool Running => _loop.Running;

    private volatile Func<int, IAudioSink>? _recordOpen;
    private volatile bool _recordStop;
    private long _recordBase = -1;
    /// <summary>
    /// Starts writing what the detector hears into the mono sink <paramref name="open"/> returns for the sample rate
    /// (called on the detection thread, which may do I/O). <see cref="RecordingBase"/> becomes the verifier sample of
    /// the sink's first sample.
    /// </summary>
    public void StartRecording(Func<int, IAudioSink> open)
    {
        Interlocked.Exchange(ref _recordBase, -1);
        _recordStop = false;
        _recordOpen = open;
    }

    public void StopRecording() => _recordStop = true;

    /// <summary>The verifier sample index of the recording's first sample; −1 until it started.</summary>
    public long RecordingBase => Interlocked.Read(ref _recordBase);
    public bool Recording => _recordOpen is not null || RecordingBase >= 0;
    private volatile string? _recordingError;
    /// <summary>Why the take couldn't be written (set on the detection thread), or null.</summary>
    public string? RecordingError { get => _recordingError; private set => _recordingError = value; }

    private long _noiseFloorBits;
    /// <summary>The input's measured noise floor (RMS; 0 estimates it from the stream). Any thread.</summary>
    public double NoiseFloor
    {
        get => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _noiseFloorBits));
        set => Interlocked.Exchange(ref _noiseFloorBits, BitConverter.DoubleToInt64Bits(value));
    }

    /// <summary>
    /// Starts on <paramref name="tap"/> (one channel, single consumer). <paramref name="inputDelayNs"/>: how long after
    /// it was played a sample reaches the engine (one block plus the capture latency; the calibration's convention).
    /// </summary>
    public void Start(NativeFloatRing tap, int sampleRate, long inputDelayNs)
    {
        Stop();
        _tap = tap;
        _inputDelayNs = inputDelayNs;
        _verifier = new NoteVerifier(sampleRate);
        _base = -1;
        Run(_verifier);
    }

    public void Stop()
    {
        if (!_loop.Running) return;
        _loop.Stop();
        _expected.Clear();
        _expectedHolds.Clear();
        _follow.Clear();
        _verdicts.Clear();
    }

    /// <summary>
    /// The verifier's sample index for something played at <paramref name="monotonicNs"/>, or null before the
    /// stream started. Any thread.
    /// </summary>
    public long? SampleAt(long monotonicNs)
    {
        var b = Interlocked.Read(ref _base);
        if (b < 0 || _verifier is null) return null;
        var time = _tap.ReadTime();
        if (time.Rate <= 0) return null;
        var tapIndex = time.SampleIndex + (long)Math.Round((monotonicNs + _inputDelayNs - time.CycleNs) / 1e9 * time.Rate);
        return tapIndex - b;
    }

    public int SampleRate => _verifier?.SampleRate ?? 0;

    public void Expect(ExpectedGroup group) => _expected.Enqueue(group);
    public void Expect(ExpectedHold hold) => _expectedHolds.Enqueue(hold);

    /// <summary>
    /// Judges every attack from now on against the next of <paramref name="notes"/> to play, in turn
    /// (<see cref="NoteVerifier.Follow"/>). Applied after a <see cref="Clear"/> asked for before it; Clear stops it.
    /// </summary>
    public void Follow(FollowNote[]? notes, int from, int to, double cents) => _follow.Enqueue((notes, from, to, cents));

    /// <summary>Drops every expectation not judged yet (seek, pause, track change).</summary>
    public void Clear() => _clear = true;

    public bool TryTake(out Verdict verdict) => _verdicts.TryDequeue(out verdict);

    private void Run(NoteVerifier verifier)
    {
        var verdicts = new List<Verdict>();
        IAudioSink? take = null;
        _tap.SkipTo(0);
        Interlocked.Exchange(ref _base, _tap.ReadPosition);
        _loop.Start(new TapLoop.Work
        {
            Name = "RiffRind detection",
            Priority = ThreadPriority.AboveNormal,
            Tap = _tap,
            Chunk = _chunk,
            BeforeRead = () =>
            {
                if (_clear)
                {
                    _clear = false;
                    verifier.Clear();
                    _expected.Clear();
                    _expectedHolds.Clear();
                }
                while (_follow.TryDequeue(out var f)) verifier.Follow(f.Notes, f.From, f.To, f.Cents);
                while (_expected.TryDequeue(out var g)) verifier.Expect(g);
                while (_expectedHolds.TryDequeue(out var h)) verifier.Expect(h);
                verifier.Preset = DetectionPreset.Of(_strictness);
                verifier.KnownNoiseFloor = NoiseFloor;
            },
            OnChunk = samples =>
            {
                if (_recordOpen is { } open)
                {
                    _recordOpen = null;
                    take?.Dispose();
                    try
                    {
                        take = open(verifier.SampleRate);
                        Interlocked.Exchange(ref _recordBase, verifier.Position);
                        RecordingError = null;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { RecordingError = e.Message; take = null; }
                }
                if (_recordStop && take is not null) EndTake(ref take);
                if (take is not null && take.Write(samples) < samples.Length)
                {
                    RecordingError = "the file reached its size limit";
                    take.Dispose(); // what it holds stays a take: the base stays for its sidecar
                    take = null;
                }
                verifier.Push(samples, verdicts);
                foreach (var v in verdicts) _verdicts.Enqueue(v);
                verdicts.Clear();
            },
            OnEnd = () => EndTake(ref take),
        });
    }

    private void EndTake(ref IAudioSink? take)
    {
        take?.Dispose();
        take = null;
        Interlocked.Exchange(ref _recordBase, -1);
    }

    public void Dispose() => Stop();
}
