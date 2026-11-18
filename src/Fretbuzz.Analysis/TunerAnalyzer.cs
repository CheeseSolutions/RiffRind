using Fretbuzz.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.Analysis;

/// <summary>One tuner update. <see cref="Frequency"/> is 0 when nothing is pitched.</summary>
public sealed record TunerReading(double Frequency, double Clarity, double Rms, bool Refined, bool Held, long TimestampMs)
{
    public static readonly TunerReading None = new(0, 0, 0, false, false, 0);
    public bool HasPitch => Frequency > 0;
}

/// <summary>
/// The tuner's analysis loop. Pulls raw input from the engine's tap ring, runs a coarse MPM estimate
/// every hop and, once the note has been steady for the refine window, the precise fundamental
/// measurement. Runs on its own host thread (never the audio thread); <see cref="Latest"/> may be read
/// from any thread.
/// </summary>
public sealed class TunerAnalyzer : IDisposable
{
    public const int Hop = 512;                      // ≈ 94 updates/s at 48 kHz
    private const double SameNoteCents = 35;         // coarse estimates closer than this count as the same note
    private const long HoldMs = 600;                 // keep showing the last pitch briefly after the note dies

    private readonly PitchDetector _detector = new();
    private readonly float[] _history;
    private readonly float[] _chunk = new float[Hop];
    private int _filled;
    private TunerReading _latest = TunerReading.None;

    private Thread? _thread;
    private volatile bool _stop;

    public TunerAnalyzer() => _history = new float[_detector.RefineWindow];

    public TunerReading Latest => Volatile.Read(ref _latest);

    /// <summary>Starts analysing <paramref name="tap"/> (single consumer: nobody else may read it meanwhile).</summary>
    public void Start(NativeFloatRing tap, Func<int> sampleRate)
    {
        if (_thread is not null) return;
        _stop = false;
        _thread = new Thread(() => Run(tap, sampleRate)) { IsBackground = true, Name = "Fretbuzz tuner" };
        _thread.Start();
    }

    public void Stop()
    {
        if (_thread is null) return;
        _stop = true;
        _thread.Join();
        _thread = null;
        Volatile.Write(ref _latest, TunerReading.None);
    }

    private void Run(NativeFloatRing tap, Func<int> sampleRate)
    {
        tap.SkipTo(0); // start from "now", not from whatever piled up
        _filled = 0;
        var state = new State();
        while (!_stop)
        {
            if (tap.Count < Hop)
            {
                Thread.Sleep(3);
                continue;
            }
            // Stay current if we fell behind (UI stall, debugger): keep at most one window plus a hop.
            if (tap.Count > _history.Length + Hop) { tap.SkipTo(_history.Length); _filled = 0; }
            var n = tap.Read(_chunk);
            Push(_chunk.AsSpan(0, n));
            var reading = Analyze(_history.AsSpan(_history.Length - _filled), sampleRate(), Environment.TickCount64, ref state);
            Volatile.Write(ref _latest, reading);
        }
    }

    private void Push(ReadOnlySpan<float> samples)
    {
        // Shift left and append: _history ends with the newest sample; _filled counts valid samples at the end.
        var n = samples.Length;
        Array.Copy(_history, n, _history, 0, _history.Length - n);
        samples.CopyTo(_history.AsSpan(_history.Length - n));
        _filled = Math.Min(_history.Length, _filled + n);
    }

    internal struct State
    {
        public double LastCoarse;
        public int SteadySamples;
        public double Smoothed;
        public TunerReading LastPitched;
    }

    /// <summary>One analysis step on the newest samples (exposed for tests).</summary>
    internal TunerReading Analyze(ReadOnlySpan<float> recent, int sampleRate, long nowMs, ref State s)
    {
        if (recent.Length < _detector.Window) return TunerReading.None;
        var coarse = _detector.Detect(recent, sampleRate);
        if (!coarse.IsValid)
        {
            s.SteadySamples = 0;
            s.LastCoarse = 0;
            var last = s.LastPitched;
            return last is not null && nowMs - last.TimestampMs < HoldMs ? last with { Held = true } : TunerReading.None with { Rms = coarse.Rms };
        }

        var sameNote = s.LastCoarse > 0 && Math.Abs(Notes.Cents(coarse.Frequency, s.LastCoarse)) < SameNoteCents;
        s.SteadySamples = sameNote ? s.SteadySamples + Hop : _detector.Window;
        s.LastCoarse = coarse.Frequency;

        double frequency;
        var refined = s.SteadySamples >= _detector.RefineWindow && recent.Length >= _detector.RefineWindow;
        if (refined)
        {
            frequency = _detector.RefineFundamental(recent, sampleRate, coarse.Frequency);
            // Light smoothing on top of the 0.34 s refine window, in the log domain.
            s.Smoothed = s.Smoothed > 0 && Math.Abs(Notes.Cents(frequency, s.Smoothed)) < 3
                ? s.Smoothed * Math.Pow(frequency / s.Smoothed, 0.35)
                : frequency;
            frequency = s.Smoothed;
        }
        else
        {
            frequency = coarse.Frequency;
            s.Smoothed = 0;
        }

        var reading = new TunerReading(frequency, coarse.Clarity, coarse.Rms, refined, Held: false, nowMs);
        s.LastPitched = reading;
        return reading;
    }

    public void Dispose() => Stop();
}
