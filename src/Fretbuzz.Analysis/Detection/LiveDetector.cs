using System.Collections.Concurrent;
using Fretbuzz.Engine;
using Fretbuzz.Formats.Wav;

namespace Fretbuzz.Analysis.Detection;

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
    private Thread? _thread;
    private volatile bool _stop, _clear;
    private long _base = -1;          // tap sample index of verifier sample 0
    private long _inputDelayNs;
    private volatile Strictness _strictness = Strictness.Lenient;

    public Strictness Strictness
    {
        get => _strictness;
        set => _strictness = value;
    }

    public bool Running => _thread is not null;

    private volatile string? _recordPath;
    private volatile bool _recordStop;
    private long _recordBase = -1;
    /// <summary>
    /// Starts writing what the detector hears to a mono float WAV at <paramref name="path"/> (on the detection
    /// thread, which may do I/O). <see cref="RecordingBase"/> becomes the verifier sample of the file's first sample.
    /// </summary>
    public void StartRecording(string path)
    {
        Interlocked.Exchange(ref _recordBase, -1);
        _recordStop = false;
        _recordPath = path;
    }

    public void StopRecording() => _recordStop = true;

    /// <summary>The verifier sample index of the recording's first sample; −1 until it started.</summary>
    public long RecordingBase => Interlocked.Read(ref _recordBase);
    public bool Recording => _recordPath is not null || RecordingBase >= 0;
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
        _stop = false;
        _base = -1;
        _thread = new Thread(Run) { IsBackground = true, Name = "Fretbuzz detection", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        if (_thread is null) return;
        _stop = true;
        _thread.Join();
        _thread = null;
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

    private void Run()
    {
        var verifier = _verifier!;
        var verdicts = new List<Verdict>();
        WavWriter? wav = null;
        _tap.SkipTo(0);
        Interlocked.Exchange(ref _base, _tap.ReadPosition);
        while (!_stop)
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
            var n = _tap.Read(_chunk);
            if (n == 0)
            {
                Thread.Sleep(2);
                continue;
            }
            if (_recordPath is { } path)
            {
                _recordPath = null;
                wav?.Dispose();
                try
                {
                    wav = new WavWriter(path, 1, verifier.SampleRate);
                    Interlocked.Exchange(ref _recordBase, verifier.Position);
                    RecordingError = null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { RecordingError = e.Message; wav = null; }
            }
            if (_recordStop && wav is not null)
            {
                wav.Dispose();
                wav = null;
                Interlocked.Exchange(ref _recordBase, -1);
            }
            if (wav is not null && !wav.IsFull) wav.Write(_chunk.AsSpan(0, n));
            verifier.Push(_chunk.AsSpan(0, n), verdicts);
            foreach (var v in verdicts) _verdicts.Enqueue(v);
            verdicts.Clear();
        }
        wav?.Dispose();
        Interlocked.Exchange(ref _recordBase, -1);
    }

    public void Dispose() => Stop();
}
