using Fretbuzz.Engine;

namespace Fretbuzz.Audio;

/// <summary>
/// Locks an input device's clock to the output (master) clock: the input thread pushes samples, the
/// master callback pulls exactly the frames it needs, and a variable-ratio resampler driven by a PI
/// controller on the buffer fill absorbs the drift (typically ±50–300 ppm between USB devices).
/// Needed on Windows/macOS when input and output are different devices; on Linux PipeWire does this.
/// </summary>
/// <remarks>
/// <see cref="Push"/> (producer) and <see cref="Pull"/> (consumer) may run on two real-time threads; neither
/// allocates, locks or blocks. Everything else is for the control thread.
/// The fill is measured with timestamps: samples buffered plus the input samples accrued since the last push.
/// Measured only at pull time, the fill would carry a sawtooth of one input block (push/pull phase), which
/// the controller would turn into needless pitch modulation.
/// Latency = <see cref="TargetFill"/> input frames (timestamped, so it includes the not yet delivered part
/// of the device's current block) + half the filter (8 samples).
/// </remarks>
public sealed unsafe class DriftCompensator : IDisposable
{
    private const int HalfTaps = 8;                 // 16-tap windowed sinc
    private const int Taps = 2 * HalfTaps;
    private const int Phases = 512;                 // table resolution; linear interpolation between phases
    private const double MaxCorrection = 1e-3;      // ±1000 ppm

    private readonly NativeFloatRing _ring;
    private readonly float[] _table;                // [Phases + 1][Taps]
    private readonly float[] _buffer;               // local window of input samples
    private int _bufferCount;
    private double _position;                       // read position in _buffer (fractional), ≥ HalfTaps - 1
    private readonly double _nominalRatio;          // input rate / output rate

    // Control loop (consumer thread).
    // Loop design. The fill error e (frames) moves at de/dt = -rate × correction, so with
    // correction = kp·e + ki·∫e dt this is a second-order loop with ω² = rate·ki and 2ζω = rate·kp.
    // It starts fast (ω = 2 rad/s) to acquire the drift before the buffer drains, then slows to
    // ω = 0.25 rad/s within ~10 s, where the jitter-driven pitch modulation is negligible. The fill
    // smoother scales with it (τ = 0.125 s / ω), so the damping ζ = 0.9 holds throughout.
    private const double OmegaFast = 2.0, OmegaSlow = 0.25, Zeta = 0.9, AcquireSeconds = 4;
    private readonly int _outputRate;
    private double _smoothedFill, _integral, _ratio, _lockedSeconds;
    private double _calmIntegral;                    // the integral when the fill was last near target
    private bool _primed;

    // Producer stamp, published with a seqlock: total samples accepted and when the last block arrived.
    private long _seq, _stampPushed, _stampNs, _pushed;
    private long _read;                             // consumer: total samples taken from the ring
    private readonly double _inputRate;

    // Counters (consumer thread writes, anyone reads).
    private long _underruns, _resyncs;

    /// <param name="inputRate">Input device sample rate.</param>
    /// <param name="outputRate">Master (output) sample rate.</param>
    /// <param name="targetFill">Input frames to keep buffered. Must cover the input's block size plus its jitter.</param>
    /// <param name="maxPullFrames">Largest <see cref="Pull"/> block.</param>
    public DriftCompensator(int inputRate, int outputRate, int targetFill, int maxPullFrames = 8192)
    {
        _nominalRatio = (double)inputRate / outputRate;
        _inputRate = inputRate;
        _ratio = _nominalRatio;
        TargetFill = targetFill;
        _ring = NativeFloatRing.Allocate(Math.Max(16 * targetFill, 4 * maxPullFrames) + 4096);
        _buffer = new float[(int)Math.Ceiling(maxPullFrames * _nominalRatio * (1 + MaxCorrection)) + Taps + 8];
        _table = BuildTable(Math.Min(1.0, 1.0 / _nominalRatio));

        _outputRate = outputRate;
    }

    public int TargetFill { get; }

    /// <summary>
    /// The smallest safe target: right before a push the buffer holds the target minus one input period
    /// (the accrued part is counted but not delivered yet), and a pull needs an output block plus the
    /// filter's look-ahead, plus <paramref name="jitterMs"/> of delivery jitter.
    /// </summary>
    public static int RecommendedTargetFill(int inputPeriod, int outputFrames, int inputRate, double jitterMs = 1.0) =>
        inputPeriod + outputFrames + HalfTaps + 2 + (int)Math.Ceiling(jitterMs * inputRate / 1000);

    /// <summary>Current ratio relative to nominal, in ppm (includes the proportional reaction to jitter).</summary>
    public double CorrectionPpm => (Volatile.Read(ref _ratio) / _nominalRatio - 1) * 1e6;
    /// <summary>Estimated clock drift of the input relative to the output, in ppm (the integral term).</summary>
    public double DriftPpm => Volatile.Read(ref _integral) * 1e6;
    public double SmoothedFill => Volatile.Read(ref _smoothedFill);
    /// <summary>Total input samples accepted (diagnostics).</summary>
    public long Pushed => Volatile.Read(ref _stampPushed);
    public long Underruns => Volatile.Read(ref _underruns);
    public long Resyncs => Volatile.Read(ref _resyncs);
    /// <summary>Input samples dropped because the buffer was full (consumer stalled).</summary>
    public long Overruns => _ring.Dropped;

    /// <summary>Producer (input device thread): a block that arrived at <paramref name="arrivalNs"/> (<see cref="Monotonic"/>).</summary>
    public void Push(ReadOnlySpan<float> samples, long arrivalNs)
    {
        _pushed += _ring.Write(samples);
        Volatile.Write(ref _seq, _seq + 1);          // odd: writing
        Volatile.Write(ref _stampPushed, _pushed);
        Volatile.Write(ref _stampNs, arrivalNs);
        Volatile.Write(ref _seq, _seq + 1);
    }

    public void Push(ReadOnlySpan<float> samples) => Push(samples, Monotonic.NowNs());

    /// <summary>Input frames buffered at <paramref name="nowNs"/>, counting those accrued since the last push.</summary>
    private double MeasureFill(long nowNs)
    {
        long seq, pushed, stampNs;
        do
        {
            seq = Volatile.Read(ref _seq);
            pushed = Volatile.Read(ref _stampPushed);
            stampNs = Volatile.Read(ref _stampNs);
        } while ((seq & 1) != 0 || seq != Volatile.Read(ref _seq));
        // Accrued part capped at a reasonable block: a stalled input must show up as an emptying buffer.
        var accrued = Math.Clamp((nowNs - stampNs) * 1e-9 * _inputRate, 0, 2 * TargetFill);
        return pushed - _read + accrued + (_bufferCount - _position - HalfTaps);
    }

    public void Pull(Span<float> output) => Pull(output, Monotonic.NowNs());

    /// <summary>Consumer (master callback) at <paramref name="nowNs"/>: fills <paramref name="output"/> completely.</summary>
    public void Pull(Span<float> output, long nowNs)
    {
        var n = output.Length;

        if (!_primed)
        {
            // Wait until the target fill is there, then drop the excess (oldest) samples.
            if (_ring.Count < TargetFill + Taps) { output.Clear(); return; }
            _bufferCount = 0;
            _position = HalfTaps - 1;
            for (int excess; (excess = _ring.Count - (TargetFill + Taps)) > 0;)
                _read += _ring.Read(_buffer.AsSpan(0, Math.Min(excess, _buffer.Length)));
            _primed = true;
            _smoothedFill = MeasureFill(nowNs);
            _lockedSeconds = 0;                      // re-acquire fast; the drift estimate (integral) is kept
        }
        var fill = MeasureFill(nowNs);

        // PI control on the smoothed fill: too full → consume faster (ratio up).
        var dt = (double)n / _outputRate;
        _lockedSeconds += dt;
        var omega = OmegaSlow + (OmegaFast - OmegaSlow) * Math.Exp(-_lockedSeconds / AcquireSeconds);
        _smoothedFill += Math.Min(1, dt * omega / 0.125) * (fill - _smoothedFill);
        var error = _smoothedFill - TargetFill;
        if (error > TargetFill / 4.0 + 32)
        {
            // Far too full (a burst or backlog, not drift): the slow loop's proportional term already saturates
            // at ~100 frames of error, and slewing at ≤1000 ppm drains only 48 frames/s while bending the pitch
            // by 1.7 cents. Drop the excess once instead. Counted as a resync: an audible discontinuity, if a rare one.
            // Detected on the smoothed fill (immune to spikes), sized by the raw one (the smoother lags a burst).
            var dropped = _ring.Discard((int)(fill - TargetFill));
            _read += dropped;
            _smoothedFill = fill - dropped;
            error = _smoothedFill - TargetFill;
            _integral = _calmIntegral;               // the burst wasn't drift: forget what it wound up
            Interlocked.Increment(ref _resyncs);
        }
        if (Math.Abs(error) < TargetFill / 4.0) _calmIntegral = _integral;
        // Anti-windup (conditional integration): while the output is saturated, don't integrate further in the
        // saturating direction. A large error (startup bursts) would otherwise wind the drift estimate to the
        // ±1000 ppm limit within milliseconds and take many seconds to unwind.
        var proportional = 2 * Zeta * omega / _outputRate * error;
        var integrated = _integral + omega * omega / _outputRate * error * dt;
        var unclamped = proportional + integrated;
        if (Math.Abs(unclamped) <= MaxCorrection || Math.Sign(unclamped) != Math.Sign(error)) _integral = Math.Clamp(integrated, -MaxCorrection, MaxCorrection);
        var correction = Math.Clamp(proportional + _integral, -MaxCorrection, MaxCorrection);
        var ratio = _nominalRatio * (1 + correction);
        Volatile.Write(ref _ratio, ratio);

        // Make sure the window holds every sample this block needs.
        var needed = (int)Math.Ceiling(_position + n * ratio) + HalfTaps + 1;
        if (needed > _bufferCount)
        {
            var got = _ring.Read(_buffer.AsSpan(_bufferCount, Math.Min(needed, _buffer.Length) - _bufferCount));
            _bufferCount += got;
            _read += got;
            if (_bufferCount < needed)
            {
                // Underrun: the input stalled or runs much slower. Output silence and start over.
                output.Clear();
                Interlocked.Increment(ref _underruns);
                Resync();
                return;
            }
        }

        fixed (float* buf = _buffer, table = _table)
        {
            var pos = _position;
            for (var i = 0; i < n; i++)
            {
                var index = (int)pos;
                var frac = pos - index;
                var phase = frac * Phases;
                var p0 = (int)phase;
                var t = (float)(phase - p0);
                var c0 = table + p0 * Taps;
                var c1 = c0 + Taps;
                var x = buf + index - HalfTaps + 1;
                float acc = 0;
                for (var k = 0; k < Taps; k++) acc += x[k] * (c0[k] + t * (c1[k] - c0[k]));
                output[i] = acc;
                pos += ratio;
            }
            _position = pos;
        }

        // Discard consumed samples, keeping the filter's history.
        var consumed = (int)_position - (HalfTaps - 1);
        if (consumed > 0)
        {
            Array.Copy(_buffer, consumed, _buffer, 0, _bufferCount - consumed);
            _bufferCount -= consumed;
            _position -= consumed;
        }

        // Way off target (e.g. after a device hiccup): jump back instead of slewing for minutes.
        if (Math.Abs(fill - TargetFill) > 4 * TargetFill + 2 * n) { Interlocked.Increment(ref _resyncs); Resync(); }
    }

    private void Resync()
    {
        _primed = false;
        _bufferCount = 0;
    }

    /// <summary>
    /// Kaiser-windowed sinc, <see cref="Taps"/> taps per phase, <see cref="Phases"/> + 1 phases (fraction 0..1).
    /// Tap k of phase p weights input sample (index - HalfTaps + 1 + k) for the fractional position p / Phases.
    /// </summary>
    private static float[] BuildTable(double cutoffScale)
    {
        const double beta = 7.0;
        var cutoff = 0.47 * cutoffScale;            // of the input rate; leaves a transition band below Nyquist
        var table = new float[(Phases + 1) * Taps];
        var i0Beta = BesselI0(beta);
        for (var p = 0; p <= Phases; p++)
        {
            var frac = (double)p / Phases;
            double sum = 0;
            for (var k = 0; k < Taps; k++)
            {
                var x = k - (HalfTaps - 1) - frac;  // distance from the sample to the read position
                var sinc = Math.Abs(x) < 1e-12 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * x) / (Math.PI * x);
                var w = x / HalfTaps;
                var window = Math.Abs(w) >= 1 ? 0 : BesselI0(beta * Math.Sqrt(1 - w * w)) / i0Beta;
                table[p * Taps + k] = (float)(sinc * window);
                sum += sinc * window;
            }
            for (var k = 0; k < Taps; k++) table[p * Taps + k] /= (float)sum; // unity DC gain at every phase
        }
        return table;
    }

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        for (var k = 1; k < 50; k++)
        {
            term *= x / (2 * k) * (x / (2 * k));
            sum += term;
            if (term < 1e-12 * sum) break;
        }
        return sum;
    }

    public void Dispose() => _ring.Free();
}
