using System.Runtime.CompilerServices;

namespace Fretbuzz.Dsp;

/// <summary>
/// Topology-preserving-transform state-variable filter (Andrew Simper's formulation): stable and well behaved
/// under fast coefficient modulation. One coefficient set (<see cref="Svf"/>) can run several states (channels).
/// Output = m0·input + m1·band + m2·low, which covers every RBJ response.
/// </summary>
public struct Svf
{
    private float _a1, _a2, _a3, _k, _m0, _m1, _m2;

    public struct State { public float Ic1, Ic2; }

    private void Set(float g, float k, float m0, float m1, float m2)
    {
        _k = k;
        _a1 = 1f / (1f + g * (g + k));
        _a2 = g * _a1;
        _a3 = g * _a2;
        (_m0, _m1, _m2) = (m0, m1, m2);
    }

    private static float G(float hz, float rate) => MathF.Tan(MathF.PI * Math.Clamp(hz, 1f, rate * 0.49f) / rate);

    public void Lowpass(float hz, float q, float rate) => Set(G(hz, rate), 1 / q, 0, 0, 1);
    public void Highpass(float hz, float q, float rate) { var k = 1 / q; Set(G(hz, rate), k, 1, -k, -1); }
    /// <summary>Band-pass with unity gain at the centre.</summary>
    public void Bandpass(float hz, float q, float rate) { var k = 1 / q; Set(G(hz, rate), k, 0, k, 0); }
    public void Allpass(float hz, float q, float rate) { var k = 1 / q; Set(G(hz, rate), k, 1, -2 * k, 0); }

    public void Bell(float hz, float q, float gainDb, float rate)
    {
        var a = MathF.Pow(10, gainDb / 40);
        var k = 1 / (q * a);
        Set(G(hz, rate), k, 1, k * (a * a - 1), 0);
    }

    public void LowShelf(float hz, float q, float gainDb, float rate)
    {
        var a = MathF.Pow(10, gainDb / 40);
        var k = 1 / q;
        Set(G(hz, rate) / MathF.Sqrt(a), k, 1, k * (a - 1), a * a - 1);
    }

    public void HighShelf(float hz, float q, float gainDb, float rate)
    {
        var a = MathF.Pow(10, gainDb / 40);
        var k = 1 / q;
        Set(G(hz, rate) * MathF.Sqrt(a), k, a * a, k * (1 - a) * a, 1 - a * a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float Process(ref State s, float v0)
    {
        var v3 = v0 - s.Ic2;
        var v1 = _a1 * s.Ic1 + _a2 * v3;
        var v2 = s.Ic2 + _a2 * s.Ic1 + _a3 * v3;
        s.Ic1 = 2 * v1 - s.Ic1;
        s.Ic2 = 2 * v2 - s.Ic2;
        return _m0 * v0 + _m1 * v1 + _m2 * v2;
    }

    /// <summary>Low and band outputs at once (wah, auto-filters).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly (float Low, float Band) ProcessLowBand(ref State s, float v0)
    {
        var v3 = v0 - s.Ic2;
        var v1 = _a1 * s.Ic1 + _a2 * v3;
        var v2 = s.Ic2 + _a2 * s.Ic1 + _a3 * v3;
        s.Ic1 = 2 * v1 - s.Ic1;
        s.Ic2 = 2 * v2 - s.Ic2;
        return (v2, v1 * _k);
    }
}

/// <summary>
/// Polyphase IIR half-band filter coefficients (two allpass chains), designed for a given number of coefficients
/// and transition bandwidth, after the elliptic design used by Laurent de Soras' HIIR (WTFPL).
/// Very low latency (a few samples) compared to an FIR of the same attenuation.
/// </summary>
public static class HalfbandDesign
{
    /// <param name="transition">Transition width relative to the higher sample rate (0..0.5): passband ends at (0.25 − t)·Fs.</param>
    public static float[] Coefficients(int count, double transition)
    {
        var (k, q) = TransitionParam(transition);
        var order = count * 2 + 1;
        var result = new float[count];
        for (var i = 0; i < count; i++) result[i] = (float)Coefficient(i, k, q, order);
        return result;
    }

    private static (double K, double Q) TransitionParam(double transition)
    {
        var k = Math.Tan((1 - transition * 2) * Math.PI / 4);
        k *= k;
        var kksqrt = Math.Pow(1 - k * k, 0.25);
        var e = 0.5 * (1 - kksqrt) / (1 + kksqrt);
        var e2 = e * e;
        var e4 = e2 * e2;
        var q = e * (1 + e4 * (2 + e4 * (15 + 150 * e4)));
        return (k, q);
    }

    private static double Coefficient(int index, double k, double q, int order)
    {
        var c = index + 1;
        var num = AccNum(q, order, c) * Math.Pow(q, 0.25);
        var den = AccDen(q, order, c) + 0.5;
        var ww = num / den;
        var wwsq = ww * ww;
        var x = Math.Sqrt((1 - wwsq * k) * (1 - wwsq / k)) / (1 + wwsq);
        return (1 - x) / (1 + x);
    }

    private static double AccNum(double q, int order, int c)
    {
        double acc = 0, term;
        var i = 0;
        var j = 1;
        do
        {
            term = Math.Pow(q, i * (i + 1)) * Math.Sin((i * 2 + 1) * c * Math.PI / order) * j;
            acc += term;
            j = -j;
            i++;
        } while (Math.Abs(term) > 1e-100 && i < 100);
        return acc;
    }

    private static double AccDen(double q, int order, int c)
    {
        double acc = 0, term;
        var i = 1;
        var j = -1;
        do
        {
            term = Math.Pow(q, i * i) * Math.Cos(i * 2 * c * Math.PI / order) * j;
            acc += term;
            j = -j;
            i++;
        } while (Math.Abs(term) > 1e-100 && i < 100);
        return acc;
    }
}

/// <summary>2× up/down sampler state for one channel: two allpass chains with alternating coefficients.</summary>
public sealed class Halfband
{
    private readonly float[] _coefs;
    private readonly float[] _upX, _upY, _downX, _downY;

    public Halfband(float[] coefs)
    {
        _coefs = coefs;
        _upX = new float[coefs.Length];
        _upY = new float[coefs.Length];
        _downX = new float[coefs.Length];
        _downY = new float[coefs.Length];
    }

    public void Reset()
    {
        Array.Clear(_upX); Array.Clear(_upY); Array.Clear(_downX); Array.Clear(_downY);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Stages(ref float s0, ref float s1, float[] x, float[] y)
    {
        var c = _coefs;
        var n = c.Length;
        var i = 0;
        for (; i + 1 < n; i += 2)
        {
            var t0 = (s0 - y[i]) * c[i] + x[i];
            var t1 = (s1 - y[i + 1]) * c[i + 1] + x[i + 1];
            x[i] = s0; x[i + 1] = s1;
            y[i] = t0; y[i + 1] = t1;
            s0 = t0; s1 = t1;
        }
        if (i < n)
        {
            var t0 = (s0 - y[i]) * c[i] + x[i];
            x[i] = s0;
            y[i] = t0;
            s0 = t0;
        }
    }

    /// <summary>One input sample → two output samples at twice the rate.</summary>
    public void Up(float input, out float out0, out float out1)
    {
        float even = input, odd = input;
        Stages(ref even, ref odd, _upX, _upY);
        out0 = even;
        out1 = odd;
    }

    /// <summary>Two input samples → one output sample at half the rate.</summary>
    public float Down(float in0, float in1)
    {
        float s0 = in1, s1 = in0;
        Stages(ref s0, ref s1, _downX, _downY);
        return 0.5f * (s0 + s1);
    }
}

/// <summary>4× oversampling for one channel (two half-band stages). Latency ≈ 2–3 samples at the base rate.</summary>
public sealed unsafe class Oversampler4x
{
    // Stage 1 (base → 2×): passband to 0.21·2Fs (20 kHz at 48 kHz), ≈ 100 dB rejection.
    // Stage 2 (2× → 4×): only needs to pass the band below the base Nyquist, so a wide transition suffices.
    private static readonly float[] Stage1 = HalfbandDesign.Coefficients(10, 0.04);
    private static readonly float[] Stage2 = HalfbandDesign.Coefficients(6, 0.1);

    private readonly Halfband _a = new(Stage1), _b = new(Stage2);

    public void Reset() { _a.Reset(); _b.Reset(); }

    /// <summary><paramref name="output"/> receives 4·<paramref name="frames"/> samples.</summary>
    public void Up(float* input, float* output, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            _a.Up(input[i], out var m0, out var m1);
            _b.Up(m0, out output[4 * i], out output[4 * i + 1]);
            _b.Up(m1, out output[4 * i + 2], out output[4 * i + 3]);
        }
    }

    /// <summary>Reads 4·<paramref name="frames"/> samples from <paramref name="input"/>.</summary>
    public void Down(float* input, float* output, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            var m0 = _b.Down(input[4 * i], input[4 * i + 1]);
            var m1 = _b.Down(input[4 * i + 2], input[4 * i + 3]);
            output[i] = _a.Down(m0, m1);
        }
    }
}

/// <summary>
/// A circular delay line in native memory with fractional (cubic) reads. The buffer is allocated for the largest
/// sample rate; <see cref="Configure"/> picks the power-of-two length the current rate needs, so clearing it on the
/// audio thread stays cheap.
/// </summary>
public unsafe struct DelayLine
{
    private float* _buffer;
    private int _capacity, _mask, _write;

    public static int SizeFor(int maxDelaySamples) => (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(maxDelaySamples + 4));

    public void Init(float* buffer, int capacity)
    {
        _buffer = buffer;
        _capacity = capacity;
        _mask = capacity - 1;
        _write = 0;
    }

    /// <summary>Uses only as much of the buffer as <paramref name="maxDelaySamples"/> needs, and clears it.</summary>
    public void Configure(int maxDelaySamples)
    {
        _mask = Math.Min(SizeFor(maxDelaySamples), _capacity) - 1;
        _write = 0;
        Clear();
    }

    public readonly int MaxDelay => _mask - 3;

    public readonly void Clear() => new Span<float>(_buffer, _mask + 1).Clear();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(float x)
    {
        _buffer[_write] = x;
        _write = (_write + 1) & _mask;
    }

    /// <summary>The sample written <paramref name="delay"/> samples ago (integer, ≥ 1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float ReadInt(int delay) => _buffer[(_write - delay) & _mask];

    /// <summary>Fractional delay (≥ 1) with 4-point Hermite interpolation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float Read(float delay)
    {
        delay = Math.Clamp(delay, 1f, MaxDelay);
        var d = (int)delay;
        var f = delay - d;
        var i = _write - d;
        var xm1 = _buffer[(i + 1) & _mask];
        var x0 = _buffer[i & _mask];
        var x1 = _buffer[(i - 1) & _mask];
        var x2 = _buffer[(i - 2) & _mask];
        var c1 = 0.5f * (x1 - xm1);
        var c2 = xm1 - 2.5f * x0 + 2f * x1 - 0.5f * x2;
        var c3 = 0.5f * (x2 - xm1) + 1.5f * (x0 - x1);
        return ((c3 * f + c2) * f + c1) * f + x0;
    }
}

/// <summary>Sine LFO with a phase accumulator.</summary>
public struct Lfo
{
    public float Phase; // 0..1

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float NextSine(float hz, float rate, float phaseOffset = 0)
    {
        var p = Phase + phaseOffset;
        Phase += hz / rate;
        if (Phase >= 1) Phase -= 1;
        return MathF.Sin(2 * MathF.PI * p);
    }
}

/// <summary>Peak envelope follower with separate attack and release.</summary>
public struct Envelope
{
    public float Value;
    private float _attack, _release;

    public void Configure(float attackMs, float releaseMs, float rate)
    {
        _attack = Coefficient(attackMs, rate);
        _release = Coefficient(releaseMs, rate);
    }

    public static float Coefficient(float ms, float rate) => ms <= 0 ? 1 : 1 - MathF.Exp(-1000f / (ms * rate));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float level)
    {
        Value += (level > Value ? _attack : _release) * (level - Value);
        return Value;
    }
}

public static class Dsp
{
    /// <summary>Flushes values that would become denormal in recursive state (no FTZ control in .NET).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Flush(float x) => MathF.Abs(x) < 1e-20f ? 0f : x;

    /// <summary>Smooth saturator, tanh-like, exact limits ±1 (rational approximation).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SoftClip(float x)
    {
        if (x > 3) return 1;
        if (x < -3) return -1;
        var x2 = x * x;
        return x * (27 + x2) / (27 + 9 * x2);
    }
}
