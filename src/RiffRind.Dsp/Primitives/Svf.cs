using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>
/// Topology-preserving-transform state-variable filter (Andrew Simper's formulation): stable and well behaved
/// under fast coefficient modulation. One coefficient set (<see cref="Svf"/>) can run several states (channels).
/// Output = m0·input + m1·band + m2·low, which covers every RBJ response.
/// </summary>
internal struct Svf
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
